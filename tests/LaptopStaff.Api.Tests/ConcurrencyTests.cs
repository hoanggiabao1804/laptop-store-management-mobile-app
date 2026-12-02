using System.Net;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class ConcurrencyTests(ApiFactory api)
{
    [Fact(DisplayName = "STOCK-01 hai nhân viên xác nhận đồng thời: món cuối chỉ giữ được một lần")]
    public async Task Last_unit_can_only_be_reserved_once()
    {
        var a = await api.LoginAsync("staff.a");
        var b = await api.LoginAsync("staff.b");
        for (var round = 0; round < 5; round++)
        {
            var sku = await api.CreateSkuAsync(stock: 1, serialTracked: true);
            var orderA = await a.Draft(sku.Id);
            var orderB = await b.Draft(sku.Id);

            var results = await Task.WhenAll(a.Confirm(orderA), b.Confirm(orderB));

            Assert.Single(results, r => r.Status == HttpStatusCode.OK);
            var loser = Assert.Single(results, r => r.Status == HttpStatusCode.Conflict);
            Assert.Equal("OUT_OF_STOCK", loser.Code);
            var stock = await api.StockAsync(sku.Id);
            Assert.Equal(1, stock.OnHand);
            Assert.Equal(1, stock.Reserved);
        }
    }

    [Fact(DisplayName = "STOCK-01 giữ nhiều dòng: một dòng thiếu thì rollback toàn bộ")]
    public async Task Reservation_is_all_or_nothing()
    {
        var a = await api.LoginAsync("staff.a");
        var plenty = await api.CreateSkuAsync(stock: 10, serialTracked: false);
        var scarce = await api.CreateSkuAsync(stock: 1, serialTracked: false);
        var draft = await a.Post("/orders", new { items = new object[] {
            new { skuId = plenty.Id, quantity = 3 }, new { skuId = scarce.Id, quantity = 2 } } });
        var res = await a.Confirm(draft);
        Assert.Equal(HttpStatusCode.Conflict, res.Status);
        Assert.Equal(0, (await api.StockAsync(plenty.Id)).Reserved);
        Assert.Equal(0, (await api.StockAsync(scarce.Id)).Reserved);
        Assert.Equal("DRAFT", (await a.Get($"/orders/{draft.Id}")).Str("status"));
    }

    [Fact(DisplayName = "PAY-02 thanh toán và hủy chạy đồng thời không tạo đơn hủy nhưng có tiền")]
    public async Task Payment_and_cancel_race_is_consistent()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 20, serialTracked: false);
        for (var round = 0; round < 8; round++)
        {
            var confirmed = await a.Ok(a.Confirm(await a.Draft(sku.Id)));
            var results = await Task.WhenAll(a.Pay(confirmed, "CASH"), a.Cancel(confirmed));
            Assert.Single(results, r => r.Status == HttpStatusCode.OK);

            var order = await api.WithDb(db => db.Orders.Include(o => o.Payments).AsNoTracking().SingleAsync(o => o.Id == confirmed.Id));
            if (order.Status == OrderStatus.Cancelled)
            {
                Assert.Equal(PaymentStatus.Unpaid, order.PaymentStatus);
                Assert.Empty(order.Payments);
            }
            else
            {
                Assert.Equal(OrderStatus.Confirmed, order.Status);
                Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
            }
        }
        var manager = await api.LoginAsync("manager");
        Assert.True((await manager.Ok(manager.Get("/admin/stock/reconciliation?onlyMismatches=true"))).Json.GetProperty("consistent").GetBoolean());
    }

    [Fact(DisplayName = "RETRY-01 lặp key/nhấn hai lần/timeout-retry không tạo trùng payment")]
    public async Task Idempotency_key_replays_without_duplicates()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 3, serialTracked: false);
        var confirmed = await a.Ok(a.Confirm(await a.Draft(sku.Id)));

        // Double tap: the same key sent twice at the same time.
        var key = ApiClient.NewKey();
        var taps = await Task.WhenAll(a.Pay(confirmed, "CASH", key: key), a.Pay(confirmed, "CASH", key: key));
        Assert.All(taps, r => Assert.Equal(HttpStatusCode.OK, r.Status));
        Assert.Equal(taps[0].Int("version"), taps[1].Int("version"));

        // Retry after a lost response returns the stored result, even with the stale version.
        var retry = await a.Pay(confirmed, "CASH", key: key);
        Assert.Equal(HttpStatusCode.OK, retry.Status);
        Assert.Equal("PAID", retry.Str("paymentStatus"));

        // Same key, different payload is refused.
        var reused = await a.Pay(confirmed, "BANK_TRANSFER", key: key);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.Status);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", reused.Code);

        Assert.Equal(1, await api.WithDb(db => db.Payments.CountAsync(p => p.OrderId == confirmed.Id)));

        // Confirm replay does not reserve twice.
        var draft = await a.Draft(sku.Id);
        var confirmKey = ApiClient.NewKey();
        await a.Ok(a.Confirm(draft, key: confirmKey));
        await a.Ok(a.Confirm(draft, key: confirmKey));
        Assert.Equal(2, (await api.StockAsync(sku.Id)).Reserved);

        // Missing key is rejected for money and stock operations.
        var noKey = await a.Post($"/orders/{draft.Id}/payments", new { version = 2, method = "CASH" });
        Assert.Equal(HttpStatusCode.BadRequest, noKey.Status);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", noKey.Code);
    }
}
