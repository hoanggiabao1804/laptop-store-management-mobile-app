using System.Net;
using LaptopStaff.Api.Seed;
using LaptopStaff.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class CatalogImageTests(ApiFactory api)
{
    [Fact]
    public async Task Catalog_returns_remote_image_metadata_on_list_and_detail()
    {
        var staff = await api.LoginAsync("staff.a");
        var page = await staff.Get("/products?search=LT-ASUS-VB15-I5");
        Assert.Equal(HttpStatusCode.OK, page.Status);
        var product = Assert.Single(page.Json.GetProperty("items").EnumerateArray());
        Assert.StartsWith("https://", product.GetProperty("imageUrl").GetString());
        Assert.StartsWith("https://", product.GetProperty("imageSourceUrl").GetString());
        Assert.False(string.IsNullOrWhiteSpace(product.GetProperty("imageAlt").GetString()));
        var detail = await staff.Get($"/products/{product.GetProperty("id").GetGuid()}");
        Assert.Equal(product.GetProperty("imageUrl").GetString(), detail.Str("imageUrl"));
        Assert.DoesNotContain("costVnd", detail.Raw, StringComparison.OrdinalIgnoreCase);

        var sku = await api.CreateSkuAsync(1, false);
        var noImage = await staff.Get($"/products?search={sku.Code}");
        Assert.Equal(System.Text.Json.JsonValueKind.Null,
            Assert.Single(noImage.Json.GetProperty("items").EnumerateArray()).GetProperty("imageUrl").ValueKind);
    }

    [Fact]
    public async Task Image_backfill_is_repeatable_and_preserves_stock_orders_and_custom_images()
    {
        await api.WithDb(async db =>
        {
            var product = await db.Products.SingleAsync(p => p.Skus.Any(s => s.Code == "LT-ASUS-VB15-I5"));
            var original = (product.ImageUrl, product.ImageAlt, product.ImageSourceUrl);
            var ordersBefore = await db.Orders.CountAsync();
            var customersBefore = await db.Customers.CountAsync();
            var stockBefore = await db.StockLevels.SumAsync(x => x.OnHand + x.Reserved);
            try
            {
                product.ImageUrl = null;
                await db.SaveChangesAsync();
                Assert.Equal(1, await CatalogImageSeeder.ApplyAsync(db));
                Assert.Equal(0, await CatalogImageSeeder.ApplyAsync(db));
                product.ImageUrl = "https://example.com/custom-image.png";
                await db.SaveChangesAsync();
                Assert.Equal(0, await CatalogImageSeeder.ApplyAsync(db));
                Assert.Equal("https://example.com/custom-image.png", product.ImageUrl);
                Assert.Equal(ordersBefore, await db.Orders.CountAsync());
                Assert.Equal(customersBefore, await db.Customers.CountAsync());
                Assert.Equal(stockBefore, await db.StockLevels.SumAsync(x => x.OnHand + x.Reserved));
            }
            finally
            {
                (product.ImageUrl, product.ImageAlt, product.ImageSourceUrl) = original;
                await db.SaveChangesAsync();
            }
        });
    }
}
