using System.Net;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class OrderFlowTests(ApiFactory api)
{
    [Fact(DisplayName = "ORDER-01 nháp → xác nhận → trả tiền → nhập serial → hoàn tất; tồn trước/sau đúng")]
    public async Task Full_sale_flow_updates_stock_and_status()
    {
        var a = await api.LoginAsync("staff.a");
        var laptop = await api.CreateSkuAsync(stock: 3, serialTracked: true, price: 15_000_000);
        var mouse = await api.CreateSkuAsync(stock: 10, serialTracked: false, price: 300_000);
        var customer = (await a.Get("/customers/lookup?phone=0912000004")).Json.GetProperty("items")[0].GetProperty("id").GetGuid();

        var draft = await a.Post("/orders", new { customerId = customer, items = new object[] {
            new { skuId = laptop.Id, quantity = 2 }, new { skuId = mouse.Id, quantity = 1 } } });
        Assert.Equal(HttpStatusCode.Created, draft.Status);
        Assert.Equal("DRAFT", draft.Str("status"));
        Assert.Equal(30_300_000, draft.Long("totalVnd"));
        Assert.Equal(0, (await api.StockAsync(laptop.Id)).Reserved); // a draft holds nothing

        // Save and reopen the draft.
        var updated = await a.Ok(a.Send(HttpMethod.Patch, $"/orders/{draft.Id}", new { customerId = customer, version = draft.Int("version"),
            items = new object[] { new { skuId = laptop.Id, quantity = 1 }, new { skuId = mouse.Id, quantity = 2 } } }));
        Assert.Equal(15_600_000, updated.Long("totalVnd"));
        var reopened = await a.Ok(a.Get($"/orders/{draft.Id}"));
        Assert.Equal(updated.Int("version"), reopened.Int("version"));

        var confirmed = await a.Ok(a.Confirm(reopened));
        Assert.Equal("CONFIRMED", confirmed.Str("status"));
        Assert.Equal((OnHand: 3, Reserved: 1), Tuple(await api.StockAsync(laptop.Id)));
        Assert.Equal((OnHand: 10, Reserved: 2), Tuple(await api.StockAsync(mouse.Id)));

        var notPaid = await a.Fulfill(confirmed, laptop.Id, [laptop.Serials[0]]);
        Assert.Equal(HttpStatusCode.Conflict, notPaid.Status);
        Assert.Equal("NOT_PAID", notPaid.Code);

        var paid = await a.Ok(a.Pay(confirmed, "CASH", amountVnd: 15_600_000));
        Assert.Equal("PAID", paid.Str("paymentStatus"));
        var payment = paid.Json.GetProperty("payments")[0];
        Assert.Equal(a.UserId, payment.GetProperty("verifiedById").GetGuid());
        Assert.True(payment.GetProperty("manualConfirmation").GetBoolean());

        var done = await a.Ok(a.Fulfill(paid, laptop.Id, [laptop.Serials[1].ToLowerInvariant()]));
        Assert.Equal("COMPLETED", done.Str("status"));
        Assert.Equal((OnHand: 2, Reserved: 0), Tuple(await api.StockAsync(laptop.Id)));
        Assert.Equal((OnHand: 8, Reserved: 0), Tuple(await api.StockAsync(mouse.Id)));

        var receipt = await a.Ok(a.Get($"/orders/{draft.Id}/receipt"));
        Assert.Contains(laptop.Serials[1], receipt.Raw);
        Assert.Equal(15_600_000, receipt.Long("totalVnd"));
        var warranty = await a.Ok(a.Get($"/warranties/lookup?serial={laptop.Serials[1]}"));
        Assert.Equal("ACTIVE", warranty.Str("status"));

        var audit = await api.WithDb(db => db.AuditLogs.Where(x => x.EntityId == draft.Id.ToString()).Select(x => x.Action).ToListAsync());
        Assert.Equal(["DRAFT_CREATED", "DRAFT_UPDATED", "CONFIRMED", "PAID_CASH", "COMPLETED"], audit);
    }

    [Fact(DisplayName = "ORDER-02 chặn đơn rỗng, số lượng sai, SKU ngừng bán; đổi giá phải xác nhận lại")]
    public async Task Invalid_orders_and_price_changes()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false, price: 1_000_000);

        var empty = await a.Post("/orders", new { customerId = (Guid?)null, items = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.Status);
        var zero = await a.Post("/orders", new { items = new[] { new { skuId = sku.Id, quantity = 0 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, zero.Status);
        var unknown = await a.Post("/orders", new { items = new[] { new { skuId = Guid.NewGuid(), quantity = 1 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.Status);
        var dup = await a.Post("/orders", new { items = new[] { new { skuId = sku.Id, quantity = 1 }, new { skuId = sku.Id, quantity = 2 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, dup.Status);

        // Price changes after the draft: confirm returns 409 with the new total and persists it.
        var draft = await a.Draft(sku.Id, 2);
        await api.WithDb(db => db.Skus.Where(s => s.Id == sku.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.PriceVnd, 1_200_000)));
        var changed = await a.Confirm(draft);
        Assert.Equal(HttpStatusCode.Conflict, changed.Status);
        Assert.Equal("PRICE_CHANGED", changed.Code);
        Assert.Equal(2_400_000, changed.Json.GetProperty("details").GetProperty("newTotalVnd").GetInt64());
        Assert.Equal(0, (await api.StockAsync(sku.Id)).Reserved);

        var reloaded = await a.Ok(a.Get($"/orders/{draft.Id}"));
        Assert.Equal(2_400_000, reloaded.Long("totalVnd"));
        var confirmed = await a.Ok(a.Confirm(reloaded, acceptedTotalVnd: 2_400_000));
        Assert.Equal(2_400_000, confirmed.Long("totalVnd"));

        // Discontinued SKU cannot be confirmed.
        var other = await api.CreateSkuAsync(stock: 5, serialTracked: false);
        var draft2 = await a.Draft(other.Id);
        await api.WithDb(db => db.Skus.Where(s => s.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false)));
        var gone = await a.Confirm(draft2);
        Assert.Equal(HttpStatusCode.Conflict, gone.Status);
        Assert.Equal("SKU_UNAVAILABLE", gone.Code);
    }

    [Fact(DisplayName = "VERSION version cũ bị 409 để app tải lại")]
    public async Task Stale_version_is_rejected()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false);
        var draft = await a.Draft(sku.Id);
        await a.Ok(a.Send(HttpMethod.Patch, $"/orders/{draft.Id}", new { version = draft.Int("version"), items = new[] { new { skuId = sku.Id, quantity = 2 } } }));
        var stale = await a.Send(HttpMethod.Patch, $"/orders/{draft.Id}", new { version = draft.Int("version"), items = new[] { new { skuId = sku.Id, quantity = 3 } } });
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Equal("VERSION_CONFLICT", stale.Code);
        var missing = await a.Post($"/orders/{draft.Id}/confirm", new { }, ApiClient.NewKey());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.Status);
    }

    [Fact(DisplayName = "STOCK-02 hủy trả reserved đúng một lần; không hủy đơn đã có tiền")]
    public async Task Cancel_releases_reservation_once()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 4, serialTracked: false);
        var confirmed = await a.Ok(a.Confirm(await a.Draft(sku.Id, 3)));
        Assert.Equal(3, (await api.StockAsync(sku.Id)).Reserved);

        var noReason = await a.Post($"/orders/{confirmed.Id}/cancel", new { version = confirmed.Int("version"), reason = "" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noReason.Status);

        var cancelled = await a.Ok(a.Cancel(confirmed));
        Assert.Equal("CANCELLED", cancelled.Str("status"));
        Assert.Equal((OnHand: 4, Reserved: 0), Tuple(await api.StockAsync(sku.Id)));
        var again = await a.Cancel(cancelled);
        Assert.Equal(HttpStatusCode.Conflict, again.Status);
        Assert.Equal(0, (await api.StockAsync(sku.Id)).Reserved);
        Assert.True(await api.WithDb(db => db.Orders.AnyAsync(o => o.Id == confirmed.Id))); // never hard-deleted

        var paid = await a.Ok(a.Pay(await a.Ok(a.Confirm(await a.Draft(sku.Id)))));
        var blocked = await a.Cancel(paid);
        Assert.Equal(HttpStatusCode.Conflict, blocked.Status);
        Assert.Equal("ORDER_HAS_PAYMENT", blocked.Code);
    }

    [Fact(DisplayName = "PAY-01 chuyển khoản chờ xác minh thủ công; từ chối cần lý do và về UNPAID")]
    public async Task Bank_transfer_needs_manual_verification()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 2, serialTracked: false);
        var confirmed = await a.Ok(a.Confirm(await a.Draft(sku.Id)));

        var pending = await a.Ok(a.Pay(confirmed, "BANK_TRANSFER"));
        Assert.Equal("PENDING_VERIFICATION", pending.Str("paymentStatus"));
        Assert.Equal(HttpStatusCode.Conflict, (await a.Fulfill(pending, sku.Id, [])).Status);
        Assert.Equal("PAYMENT_EXISTS", (await a.Pay(pending, "CASH")).Code);
        Assert.Equal("ORDER_HAS_PAYMENT", (await a.Cancel(pending)).Code);

        var noReason = await a.Post($"/orders/{pending.Id}/payments/verify", new { version = pending.Int("version"), approved = false }, ApiClient.NewKey());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noReason.Status);

        var rejected = await a.Ok(a.Post($"/orders/{pending.Id}/payments/verify",
            new { version = pending.Int("version"), approved = false, reason = "Chưa thấy tiền về" }, ApiClient.NewKey()));
        Assert.Equal("UNPAID", rejected.Str("paymentStatus"));
        Assert.Equal("Chưa thấy tiền về", rejected.Json.GetProperty("payments")[0].GetProperty("rejectReason").GetString());

        var pending2 = await a.Ok(a.Pay(rejected, "BANK_TRANSFER"));
        var verified = await a.Ok(a.Post($"/orders/{pending2.Id}/payments/verify",
            new { version = pending2.Int("version"), approved = true }, ApiClient.NewKey()));
        Assert.Equal("PAID", verified.Str("paymentStatus"));
        var succeeded = verified.Json.GetProperty("payments").EnumerateArray().Single(p => p.GetProperty("status").GetString() == "SUCCEEDED");
        Assert.Equal(a.UserId, succeeded.GetProperty("verifiedById").GetGuid());
        Assert.Equal("BANK_TRANSFER", succeeded.GetProperty("method").GetString());

        var done = await a.Ok(a.Fulfill(verified, sku.Id, []));
        Assert.Equal("COMPLETED", done.Str("status"));
    }

    [Fact(DisplayName = "SERIAL-01 sai SKU, đã bán, trùng hoặc thiếu serial không được giao")]
    public async Task Invalid_serials_are_rejected()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 3, serialTracked: true);
        var otherSku = await api.CreateSkuAsync(stock: 1, serialTracked: true);
        var paid = await a.Ok(a.Pay(await a.Ok(a.Confirm(await a.Draft(sku.Id, 2)))));

        var missing = await a.Fulfill(paid, sku.Id, [sku.Serials[0]]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.Status);
        var duplicate = await a.Fulfill(paid, sku.Id, [sku.Serials[0], sku.Serials[0]]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.Status);
        var wrongSku = await a.Fulfill(paid, sku.Id, [sku.Serials[0], otherSku.Serials[0]]);
        Assert.Equal("SERIAL_INVALID", wrongSku.Code);
        Assert.Contains("WRONG_SKU", wrongSku.Raw);
        var unknown = await a.Fulfill(paid, sku.Id, [sku.Serials[0], "NO-SUCH-SERIAL"]);
        Assert.Contains("NOT_FOUND", unknown.Raw);

        // Sell serial[2] on another order, then try to deliver it again.
        var other = await a.Ok(a.Pay(await a.Ok(a.Confirm(await a.Draft(sku.Id, 1)))));
        await a.Ok(a.Fulfill(other, sku.Id, [sku.Serials[2]]));
        var sold = await a.Fulfill(paid, sku.Id, [sku.Serials[0], sku.Serials[2]]);
        Assert.Equal("SERIAL_INVALID", sold.Code);
        Assert.Contains("ALREADY_SOLD", sold.Raw);

        Assert.Equal((OnHand: 2, Reserved: 2), Tuple(await api.StockAsync(sku.Id)));
        await a.Ok(a.Fulfill(paid, sku.Id, [sku.Serials[0], sku.Serials[1]]));
        Assert.Equal((OnHand: 0, Reserved: 0), Tuple(await api.StockAsync(sku.Id)));
    }

    [Fact(DisplayName = "HISTORY-01 đổi tên/giá/chính sách danh mục không sửa đơn cũ")]
    public async Task Catalog_changes_do_not_rewrite_history()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 2, serialTracked: false, price: 500_000);
        var done = await a.Ok(a.Fulfill(await a.Ok(a.Pay(await a.Ok(a.Confirm(await a.Draft(sku.Id))))), sku.Id, []));
        var before = await a.Ok(a.Get($"/orders/{done.Id}/receipt"));

        await api.WithDb(db => db.Skus.Where(s => s.Id == sku.Id).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.PriceVnd, 999_000).SetProperty(x => x.Name, "Renamed").SetProperty(x => x.WarrantyMonths, 1)
            .SetProperty(x => x.WarrantyPolicy, "Changed policy")));

        var after = await a.Ok(a.Get($"/orders/{done.Id}/receipt"));
        Assert.Equal(before.Raw, after.Raw);
        Assert.Equal(500_000, after.Long("totalVnd"));
    }

    [Fact(DisplayName = "CONSISTENCY dữ liệu seed và sau kiểm thử: reserved/onHand khớp đơn và serial")]
    public async Task Stock_reconciliation_is_consistent()
    {
        var manager = await api.LoginAsync("manager");
        var recon = await manager.Ok(manager.Get("/admin/stock/reconciliation?onlyMismatches=true"));
        Assert.True(recon.Json.GetProperty("consistent").GetBoolean(), recon.Raw);

        var counts = await api.WithDb(async db => new
        {
            Orders = await db.Orders.CountAsync(),
            Statuses = await db.Orders.Select(o => o.Status).Distinct().CountAsync(),
        });
        Assert.True(counts.Orders >= 20);
        Assert.Equal(4, counts.Statuses);
    }

    private static (int OnHand, int Reserved) Tuple(StockLevel level) => (level.OnHand, level.Reserved);
}
