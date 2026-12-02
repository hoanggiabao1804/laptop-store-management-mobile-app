using System.Net;
using System.Text.Json;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Seed;
using LaptopStaff.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class ApprovalAndNotificationTests(ApiFactory api)
{
    private static Task<ApiResponse> RequestDiscount(ApiClient c, ApiResponse order, long discount, string reason = "Khách quen") =>
        c.Post($"/orders/{order.Id}/approval-requests", new { version = order.Int("version"), discountVnd = discount, reason });

    private static Task<ApiResponse> Approve(ApiClient m, ApiResponse request, int? orderVersion = null, long? discount = null) =>
        m.Post($"/admin/approval-requests/{request.Id}/approve", new
        {
            orderVersion = orderVersion ?? request.Int("orderVersion"),
            discountVnd = discount ?? request.Long("discountVnd"),
            note = "OK",
        });

    [Fact(DisplayName = "F16-01 xin giảm giá → quản lý duyệt đúng mức → áp dụng một lần khi xác nhận")]
    public async Task Approved_discount_is_applied_once_at_confirmation()
    {
        var a = await api.LoginAsync("staff.a");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 3, serialTracked: false, price: 10_000_000);
        var draft = await a.Draft(sku.Id, 2);

        var request = await RequestDiscount(a, draft, 1_000_000);
        Assert.Equal(HttpStatusCode.Created, request.Status);
        Assert.Equal("PENDING", request.Str("status"));
        Assert.Equal(19_000_000, request.Long("proposedTotalVnd"));
        Assert.Equal(draft.Int("version"), request.Int("orderVersion"));

        var pending = await manager.Ok(manager.Get("/admin/approval-requests?status=PENDING&pageSize=100"));
        Assert.Contains(pending.Json.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == request.Id);

        var approved = await manager.Ok(Approve(manager, request));
        Assert.Equal("APPROVED", approved.Str("status"));
        Assert.Equal(manager.UserId, approved.Json.GetProperty("reviewedById").GetGuid());

        // The draft still shows the catalog total until confirmation, with the approval attached.
        var reloaded = await a.Ok(a.Get($"/orders/{draft.Id}"));
        Assert.Equal(draft.Int("version"), reloaded.Int("version"));
        Assert.Equal("APPROVED", reloaded.Json.GetProperty("approval").GetProperty("status").GetString());

        var confirmed = await a.Ok(a.Confirm(reloaded));
        Assert.Equal(20_000_000, confirmed.Long("subtotalVnd"));
        Assert.Equal(1_000_000, confirmed.Long("discountVnd"));
        Assert.Equal(19_000_000, confirmed.Long("totalVnd"));
        Assert.Equal("APPLIED", confirmed.Json.GetProperty("approval").GetProperty("status").GetString());

        // Payment must match the discounted total.
        Assert.Equal("AMOUNT_MISMATCH", (await a.Pay(confirmed, amountVnd: 20_000_000)).Code);
        var paid = await a.Ok(a.Pay(confirmed, amountVnd: 19_000_000));
        var done = await a.Ok(a.Fulfill(paid, sku.Id, []));
        var receipt = await a.Ok(a.Get($"/orders/{done.Id}/receipt"));
        Assert.Equal(1_000_000, receipt.Long("discountVnd"));
        Assert.Equal(19_000_000, receipt.Long("totalVnd"));

        // Applied requests cannot be reviewed or reused.
        Assert.Equal("APPROVAL_NOT_PENDING", (await Approve(manager, request)).Code);
    }

    [Fact(DisplayName = "F16-02 sửa đơn sau khi duyệt làm mất hiệu lực; xác nhận theo giá đầy đủ")]
    public async Task Editing_the_draft_invalidates_the_approval()
    {
        var a = await api.LoginAsync("staff.a");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false, price: 2_000_000);
        var draft = await a.Draft(sku.Id, 1);
        var request = await RequestDiscount(a, draft, 300_000);
        await manager.Ok(Approve(manager, request));

        var edited = await a.Ok(a.Send(HttpMethod.Patch, $"/orders/{draft.Id}",
            new { version = draft.Int("version"), items = new[] { new { skuId = sku.Id, quantity = 2 } } }));
        Assert.Equal("INVALIDATED", edited.Json.GetProperty("approval").GetProperty("status").GetString());

        var confirmed = await a.Ok(a.Confirm(edited));
        Assert.Equal(0, confirmed.Long("discountVnd"));
        Assert.Equal(4_000_000, confirmed.Long("totalVnd"));
    }

    [Fact(DisplayName = "F16-03 duyệt sai mức/version → 409; đơn đổi khi đang chờ → APPROVAL_STALE")]
    public async Task Manager_must_approve_exactly_what_was_requested()
    {
        var a = await api.LoginAsync("staff.a");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false, price: 1_000_000);
        var draft = await a.Draft(sku.Id, 2);
        var request = await RequestDiscount(a, draft, 200_000);

        Assert.Equal("APPROVAL_MISMATCH", (await Approve(manager, request, discount: 250_000)).Code);
        Assert.Equal("APPROVAL_MISMATCH", (await Approve(manager, request, orderVersion: request.Int("orderVersion") + 1)).Code);

        // Staff changes the draft while the request is pending: the pending request is closed.
        await a.Ok(a.Send(HttpMethod.Patch, $"/orders/{draft.Id}",
            new { version = draft.Int("version"), items = new[] { new { skuId = sku.Id, quantity = 3 } } }));
        var stale = await Approve(manager, request);
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Equal("APPROVAL_NOT_PENDING", stale.Code);
        var history = await a.Ok(a.Get($"/orders/{draft.Id}/approval-requests"));
        Assert.Equal("INVALIDATED", history.Json.GetProperty("items")[0].GetProperty("status").GetString());

        // A change that bypasses the normal flow (e.g. direct data fix) is still caught at review time.
        var draft2 = await a.Draft(sku.Id, 1);
        var request2 = await RequestDiscount(a, draft2, 100_000);
        await api.WithDb(db => db.Orders.Where(o => o.Id == draft2.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Version, o => o.Version + 1)));
        var stale2 = await Approve(manager, request2);
        Assert.Equal("APPROVAL_STALE", stale2.Code);
        Assert.Equal(ApprovalStatus.Invalidated, await api.WithDb(db => db.ApprovalRequests.Where(r => r.Id == request2.Id).Select(r => r.Status).SingleAsync()));
    }

    [Fact(DisplayName = "F16-04 giới hạn 30%, lý do bắt buộc, staff không duyệt, không tự duyệt, B không xin cho đơn A")]
    public async Task Approval_rules_and_permissions()
    {
        var a = await api.LoginAsync("staff.a");
        var b = await api.LoginAsync("staff.b");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false, price: 1_000_000);
        var draft = await a.Draft(sku.Id, 1);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await RequestDiscount(a, draft, 300_001)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await RequestDiscount(a, draft, 100_000, reason: "")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await RequestDiscount(b, draft, 100_000)).Status);
        Assert.Equal("VERSION_CONFLICT", (await a.Post($"/orders/{draft.Id}/approval-requests",
            new { version = draft.Int("version") + 5, discountVnd = 100_000, reason = "Khách quen" })).Code);

        var request = await RequestDiscount(a, draft, 300_000);
        Assert.Equal(HttpStatusCode.Created, request.Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(a, request)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(b, request)).Status);

        // Rejection needs a note and goes back to the requester.
        var noNote = await manager.Post($"/admin/approval-requests/{request.Id}/reject", new { note = "" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noNote.Status);
        var rejected = await manager.Ok(manager.Post($"/admin/approval-requests/{request.Id}/reject", new { note = "Vượt chính sách" }));
        Assert.Equal("REJECTED", rejected.Str("status"));

        // Self-approval is forbidden even for managers.
        var managerSku = await api.CreateSkuAsync(stock: 1, serialTracked: false, price: 1_000_000);
        var managerDraft = await manager.Draft(managerSku.Id);
        var own = await RequestDiscount(manager, managerDraft, 50_000);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(manager, own)).Status);

        // Not available after confirmation.
        var confirmed = await a.Ok(a.Confirm(await a.Draft(sku.Id)));
        Assert.Equal("INVALID_STATE", (await RequestDiscount(a, confirmed, 10_000)).Code);
    }

    [Fact(DisplayName = "F16-05 yêu cầu mới thay yêu cầu cũ; xác nhận khi còn chờ duyệt thì không giảm; đổi giá làm mất hiệu lực")]
    public async Task Supersede_pending_and_price_change()
    {
        var a = await api.LoginAsync("staff.a");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false, price: 1_000_000);

        var draft = await a.Draft(sku.Id, 1);
        var first = await RequestDiscount(a, draft, 100_000);
        var second = await RequestDiscount(a, draft, 150_000);
        var history = await a.Ok(a.Get($"/orders/{draft.Id}/approval-requests"));
        Assert.Equal(["PENDING", "CANCELLED"], history.Json.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("status").GetString()));
        Assert.Equal(second.Id, history.Json.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal("APPROVAL_NOT_PENDING", (await Approve(manager, first)).Code);

        // Confirming without waiting: no discount, pending request closed.
        var confirmed = await a.Ok(a.Confirm(draft));
        Assert.Equal(0, confirmed.Long("discountVnd"));
        Assert.Equal("INVALIDATED", confirmed.Json.GetProperty("approval").GetProperty("status").GetString());

        // Price changes after approval: confirm returns PRICE_CHANGED and the approval no longer applies.
        var draft2 = await a.Draft(sku.Id, 1);
        await manager.Ok(Approve(manager, await RequestDiscount(a, draft2, 100_000)));
        await api.WithDb(db => db.Skus.Where(s => s.Id == sku.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.PriceVnd, 1_100_000)));
        Assert.Equal("PRICE_CHANGED", (await a.Confirm(draft2)).Code);
        var reloaded = await a.Ok(a.Get($"/orders/{draft2.Id}"));
        Assert.Equal("INVALIDATED", reloaded.Json.GetProperty("approval").GetProperty("status").GetString());
        var confirmed2 = await a.Ok(a.Confirm(reloaded, acceptedTotalVnd: 1_100_000));
        Assert.Equal(1_100_000, confirmed2.Long("totalVnd"));
    }

    [Fact(DisplayName = "F16-06 duyệt và sửa đơn đồng thời không để lọt giảm giá cho nội dung khác")]
    public async Task Concurrent_review_and_edit_are_consistent()
    {
        var a = await api.LoginAsync("staff.a");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 50, serialTracked: false, price: 1_000_000);
        for (var round = 0; round < 6; round++)
        {
            var draft = await a.Draft(sku.Id, 1);
            var request = await RequestDiscount(a, draft, 100_000);
            await Task.WhenAll(
                Approve(manager, request),
                a.Send(HttpMethod.Patch, $"/orders/{draft.Id}", new { version = draft.Int("version"), items = new[] { new { skuId = sku.Id, quantity = 2 } } }));

            var confirmed = await a.Ok(a.Confirm(await a.Ok(a.Get($"/orders/{draft.Id}"))));
            // The quantity changed in every round, so the approval made for quantity 1 must never apply.
            Assert.Equal(0, confirmed.Long("discountVnd"));
            Assert.Equal(2_000_000, confirmed.Long("totalVnd"));
        }
    }

    [Fact(DisplayName = "F17-01 thông báo yêu cầu/duyệt/giao đơn; chỉ người nhận đọc được; đánh dấu đã đọc")]
    public async Task Notifications_flow()
    {
        var a = await api.LoginAsync("staff.a");
        var b = await api.LoginAsync("staff.b");
        var manager = await api.LoginAsync("manager");
        var since = (await manager.Ok(manager.Get("/me/notifications?pageSize=1"))).Json.GetProperty("serverTime").GetDateTimeOffset();
        var sinceA = (await a.Ok(a.Get("/me/notifications?pageSize=1"))).Json.GetProperty("serverTime").GetDateTimeOffset();
        var sinceB = (await b.Ok(b.Get("/me/notifications?pageSize=1"))).Json.GetProperty("serverTime").GetDateTimeOffset();

        var sku = await api.CreateSkuAsync(stock: 5, serialTracked: false, price: 1_000_000);
        var draft = await a.Draft(sku.Id, 1);
        var request = await RequestDiscount(a, draft, 100_000);

        var forManager = await manager.Ok(manager.Get($"/me/notifications?after={Uri.EscapeDataString(since.ToString("O"))}"));
        var requested = Assert.Single(forManager.Json.GetProperty("items").EnumerateArray(),
            n => n.GetProperty("approvalRequestId").ValueKind == JsonValueKind.String && n.GetProperty("approvalRequestId").GetGuid() == request.Id);
        Assert.Equal("APPROVAL_REQUESTED", requested.GetProperty("type").GetString());

        await manager.Ok(Approve(manager, request));
        var forA = await a.Ok(a.Get($"/me/notifications?unreadOnly=true&after={Uri.EscapeDataString(sinceA.ToString("O"))}"));
        var approvedNote = Assert.Single(forA.Json.GetProperty("items").EnumerateArray());
        Assert.Equal("APPROVAL_APPROVED", approvedNote.GetProperty("type").GetString());
        Assert.Equal(draft.Id, approvedNote.GetProperty("orderId").GetGuid());
        Assert.True(forA.Int("unreadCount") >= 1);

        // Only the owner can mark it read.
        var noteId = approvedNote.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await b.Post($"/me/notifications/{noteId}/read")).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await a.Post($"/me/notifications/{noteId}/read")).Status);
        var afterRead = await a.Ok(a.Get($"/me/notifications?unreadOnly=true&after={Uri.EscapeDataString(sinceA.ToString("O"))}"));
        Assert.Empty(afterRead.Json.GetProperty("items").EnumerateArray());

        // Assignment notifies the new handler, who can then open the order.
        var reloaded = await a.Ok(a.Get($"/orders/{draft.Id}"));
        await manager.Ok(manager.Post($"/admin/orders/{draft.Id}/assign", new { staffId = DemoSeeder.StaffBId, version = reloaded.Int("version") }));
        var forB = await b.Ok(b.Get($"/me/notifications?after={Uri.EscapeDataString(sinceB.ToString("O"))}"));
        var assigned = Assert.Single(forB.Json.GetProperty("items").EnumerateArray());
        Assert.Equal("ORDER_ASSIGNED", assigned.GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.OK, (await b.Get($"/orders/{assigned.GetProperty("orderId").GetGuid()}")).Status);

        // Reassigning the order away from B tells B.
        var current = await manager.Ok(manager.Get($"/orders/{draft.Id}"));
        await manager.Ok(manager.Post($"/admin/orders/{draft.Id}/assign", new { staffId = (Guid?)null, version = current.Int("version") }));
        var forB2 = await b.Ok(b.Get($"/me/notifications?after={Uri.EscapeDataString(sinceB.ToString("O"))}"));
        Assert.Contains(forB2.Json.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "ORDER_UNASSIGNED");

        var all = await b.Ok(b.Post("/me/notifications/read-all"));
        Assert.True(all.Int("marked") >= 2);
        Assert.Equal(0, (await b.Ok(b.Get("/me/notifications"))).Int("unreadCount"));
    }
}
