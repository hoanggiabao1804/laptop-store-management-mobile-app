using System.Net;
using System.Text.Json;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Seed;
using LaptopStaff.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class AccessControlTests(ApiFactory api)
{
    [Fact(DisplayName = "ACL-02 B không đọc/list/tìm/receipt đơn của A; summary không gộp đơn B")]
    public async Task Staff_cannot_reach_other_staff_orders()
    {
        var a = await api.LoginAsync("staff.a");
        var b = await api.LoginAsync("staff.b");
        var sku = await api.CreateSkuAsync(stock: 2, serialTracked: true);

        var order = await a.Draft(sku.Id);
        order = await a.Ok(a.Confirm(order));
        order = await a.Ok(a.Pay(order));
        order = await a.Ok(a.Fulfill(order, sku.Id, [sku.Serials[0]]));

        Assert.Equal(HttpStatusCode.NotFound, (await b.Get($"/orders/{order.Id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Get($"/orders/{order.Id}/receipt")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Post($"/orders/{order.Id}/cancel", new { version = 1, reason = "hack" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Get($"/warranties/lookup?serial={sku.Serials[0]}")).Status);

        var bList = await b.Get($"/orders?search={order.Str("code")}&pageSize=100");
        Assert.DoesNotContain(bList.Json.GetProperty("items").EnumerateArray(), o => o.GetProperty("id").GetGuid() == order.Id);
        var bAll = await b.Get("/orders?pageSize=100");
        Assert.All(bAll.Json.GetProperty("items").EnumerateArray(), o =>
            Assert.True(o.GetProperty("createdById").GetGuid() == DemoSeeder.StaffBId ||
                (o.GetProperty("assignedToId").ValueKind == JsonValueKind.String && o.GetProperty("assignedToId").GetGuid() == DemoSeeder.StaffBId)));
        Assert.Equal(bAll.Json.GetProperty("items").GetArrayLength(), bAll.Int("total"));

        // Summary counts only the caller's own completed sales.
        var aSummary = await a.Get("/me/sales-summary");
        var bSummary = await b.Get("/me/sales-summary");
        Assert.Equal(HttpStatusCode.OK, aSummary.Status);
        var from = aSummary.Json.GetProperty("from").GetDateTimeOffset().ToUniversalTime();
        var to = aSummary.Json.GetProperty("to").GetDateTimeOffset().ToUniversalTime();
        var aRevenue = await api.WithDb(db => db.Orders
            .Where(o => o.SalesStaffId == DemoSeeder.StaffAId && o.Status == OrderStatus.Completed && o.CompletedAt >= from && o.CompletedAt < to)
            .SumAsync(o => o.TotalVnd));
        Assert.Equal(aRevenue, aSummary.Long("revenueVnd"));
        Assert.NotEqual(aSummary.Long("revenueVnd"), bSummary.Long("revenueVnd"));
    }

    [Fact(DisplayName = "ACL-02 đơn được quản lý giao thì người được giao thấy, doanh số vẫn ghi cho người tạo")]
    public async Task Assigned_orders_are_visible_to_assignee()
    {
        var a = await api.LoginAsync("staff.a");
        var b = await api.LoginAsync("staff.b");
        var manager = await api.LoginAsync("manager");
        var sku = await api.CreateSkuAsync(stock: 1, serialTracked: false);
        var order = await a.Draft(sku.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Get($"/orders/{order.Id}")).Status);

        var assigned = await manager.Ok(manager.Post($"/admin/orders/{order.Id}/assign",
            new { staffId = DemoSeeder.StaffBId, version = order.Int("version") }));
        var seenByB = await b.Get($"/orders/{order.Id}");
        Assert.Equal(HttpStatusCode.OK, seenByB.Status);
        Assert.Equal(DemoSeeder.StaffAId, seenByB.Json.GetProperty("salesStaffId").GetGuid());
        Assert.Equal(DemoSeeder.StaffAId, seenByB.Json.GetProperty("createdById").GetGuid());
        Assert.Equal(assigned.Int("version"), seenByB.Int("version"));

        Assert.Equal(HttpStatusCode.Forbidden, (await a.Post($"/admin/orders/{order.Id}/assign", new { staffId = DemoSeeder.StaffAId, version = 2 })).Status);
    }

    [Fact(DisplayName = "ACL-03 gửi createdBy/role/storeId/giá trái phép không đổi được quyền hay tiền")]
    public async Task Client_supplied_identity_and_price_are_ignored()
    {
        var a = await api.LoginAsync("staff.a");
        var sku = await api.CreateSkuAsync(stock: 3, serialTracked: false, price: 2_000_000);
        var res = await a.Post("/orders", new
        {
            customerId = (Guid?)null,
            createdById = DemoSeeder.StaffBId,
            salesStaffId = DemoSeeder.StaffBId,
            storeId = Guid.NewGuid(),
            role = "ADMIN",
            totalVnd = 1,
            items = new[] { new { skuId = sku.Id, quantity = 2, unitPriceVnd = 1 } },
        });
        Assert.Equal(HttpStatusCode.Created, res.Status);
        Assert.Equal(DemoSeeder.StaffAId, res.Json.GetProperty("createdById").GetGuid());
        Assert.Equal(DemoSeeder.StaffAId, res.Json.GetProperty("salesStaffId").GetGuid());
        Assert.Equal(4_000_000, res.Long("totalVnd"));
        Assert.Equal(2_000_000, res.Json.GetProperty("items")[0].GetProperty("unitPriceVnd").GetInt64());

        var confirmed = await a.Ok(a.Confirm(res, acceptedTotalVnd: 4_000_000));
        var paidWrong = await a.Pay(confirmed, amountVnd: 1);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, paidWrong.Status);
        Assert.Equal("AMOUNT_MISMATCH", paidWrong.Code);
    }

    [Fact(DisplayName = "ACL-04 sản phẩm không trả giá nhập/lợi nhuận")]
    public async Task Product_responses_have_no_cost()
    {
        var a = await api.LoginAsync("staff.a");
        var list = await a.Get("/products?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.True(list.Int("total") >= 20);
        var detail = await a.Get($"/products/{list.Json.GetProperty("items")[0].GetProperty("id").GetGuid()}");
        foreach (var raw in new[] { list.Raw, detail.Raw })
        {
            Assert.DoesNotContain("cost", raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("margin", raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("profit", raw, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "F03 tìm/lọc sản phẩm theo từ khóa, danh mục, giá, còn hàng")]
    public async Task Product_search_and_filters()
    {
        var a = await api.LoginAsync("staff.a");
        var laptops = await a.Get("/products?category=laptop&pageSize=100");
        Assert.All(laptops.Json.GetProperty("items").EnumerateArray(), p => Assert.Equal("laptop", p.GetProperty("categorySlug").GetString()));

        var search = await a.Get("/products?search=thinkpad");
        Assert.Equal(1, search.Int("total"));

        var inStock = await a.Get("/products?inStock=true&pageSize=100");
        Assert.DoesNotContain(inStock.Json.GetProperty("items").EnumerateArray(), p => p.GetProperty("name").GetString() == "ASUS ROG Zephyrus G14");

        var cheap = await a.Get("/products?maxPrice=1000000&pageSize=100");
        Assert.All(cheap.Json.GetProperty("items").EnumerateArray(), p => Assert.True(p.GetProperty("salePriceVnd").GetInt64() <= 1_000_000));

        var lookup = await a.Get("/skus/lookup?code=lt-len-tp14-r7");
        Assert.Equal(HttpStatusCode.OK, lookup.Status);
        Assert.Equal("LT-LEN-TP14-R7", lookup.Json.GetProperty("sku").GetProperty("code").GetString());
    }

    [Fact(DisplayName = "F05 tra khách theo số điện thoại và tạo khách; chặn trùng số")]
    public async Task Customer_lookup_and_create()
    {
        var a = await api.LoginAsync("staff.a");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.Get("/customers/lookup?phone=09")).Status);
        var found = await a.Get("/customers/lookup?phone=+84912000003");
        Assert.Equal("Đặng Minh Khoa", found.Json.GetProperty("items")[0].GetProperty("fullName").GetString());

        var phone = $"098{Random.Shared.Next(1000000, 9999999)}";
        var created = await a.Post("/customers", new { fullName = "Khách Test", phone });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var dup = await a.Post("/customers", new { fullName = "Khách Khác", phone });
        Assert.Equal(HttpStatusCode.Conflict, dup.Status);
        Assert.Equal("CUSTOMER_EXISTS", dup.Code);
        var invalid = await a.Post("/customers", new { fullName = "", phone = "123" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.Status);
        Assert.Equal(JsonValueKind.Object, invalid.Json.GetProperty("fieldErrors").ValueKind);
    }
}
