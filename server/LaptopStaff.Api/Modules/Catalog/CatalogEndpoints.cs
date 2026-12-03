using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Catalog;

// Staff-facing DTOs never carry CostVnd, margin or salary data.
public sealed record CategoryDto(Guid Id, string Name, string Slug);

public sealed record SkuDto(Guid Id, string Code, string? Barcode, string Name, long PriceVnd, int Available,
    int WarrantyMonths, string? WarrantyPolicy, bool SerialTracked, IReadOnlyDictionary<string, string> Specs);

public sealed record ProductDto(Guid Id, string Name, string? Brand, Guid CategoryId, string CategoryName, string CategorySlug,
    string? Description, long ListPriceVnd, long SalePriceVnd, long MaxPriceVnd, int Available, int WarrantyMonths,
    IReadOnlyList<SkuDto> Skus, string? ImageUrl, string? ImageAlt, string? ImageSourceUrl);

public sealed record AvailabilityDto(Guid SkuId, string Code, int OnHand, int Reserved, int Available, bool IsActive);

public sealed record SkuLookupDto(Guid ProductId, string ProductName, SkuDto Sku);

public static class CatalogEndpoints
{
    public static void MapCatalog(this IEndpointRouteBuilder app)
    {
        app.MapGet("/categories", async (StoreDbContext db, CancellationToken ct) =>
            new { items = await db.Categories.AsNoTracking().OrderBy(c => c.Name)
                .Select(c => new CategoryDto(c.Id, c.Name, c.Slug)).ToListAsync(ct) })
            .WithTags("Catalog");

        app.MapGet("/products", async (ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct,
                string? search, string? category, string? brand, long? minPrice, long? maxPrice, bool? inStock,
                int? page, int? pageSize) =>
            {
                var actor = Actor.From(principal);
                var (p, size) = Paging.Normalize(page, pageSize);
                var query = db.Products.AsNoTracking().Where(x => x.IsActive && x.Skus.Any(s => s.IsActive));

                if (!string.IsNullOrWhiteSpace(search))
                {
                    var pattern = Like.Contains(search);
                    query = query.Where(x => EF.Functions.ILike(x.Name, pattern) ||
                        (x.Brand != null && EF.Functions.ILike(x.Brand, pattern)) ||
                        x.Skus.Any(s => s.IsActive && (EF.Functions.ILike(s.Code, pattern) || EF.Functions.ILike(s.Name, pattern))));
                }
                if (!string.IsNullOrWhiteSpace(category))
                {
                    query = Guid.TryParse(category, out var categoryId)
                        ? query.Where(x => x.CategoryId == categoryId)
                        : query.Where(x => x.Category!.Slug == category.Trim().ToLower() || x.Category!.Name == category.Trim());
                }
                if (!string.IsNullOrWhiteSpace(brand))
                {
                    query = query.Where(x => x.Brand != null && EF.Functions.ILike(x.Brand, Like.Exact(brand)));
                }
                if (minPrice is { } min) query = query.Where(x => x.Skus.Any(s => s.IsActive && s.PriceVnd >= min));
                if (maxPrice is { } max) query = query.Where(x => x.Skus.Any(s => s.IsActive && s.PriceVnd <= max));
                if (inStock == true)
                {
                    query = query.Where(x => db.StockLevels.Any(l => l.StoreId == actor.StoreId &&
                        l.Sku!.ProductId == x.Id && l.Sku.IsActive && l.OnHand - l.Reserved > 0));
                }

                var total = await query.CountAsync(ct);
                var products = await query.OrderBy(x => x.Name).ThenBy(x => x.Id)
                    .Skip((p - 1) * size).Take(size)
                    .Include(x => x.Category).Include(x => x.Skus)
                    .AsSplitQuery()
                    .ToListAsync(ct);
                var stock = await StockFor(db, actor.StoreId, products.SelectMany(x => x.Skus).Select(s => s.Id), ct);
                return new PagedResult<ProductDto>(products.Select(x => ToDto(x, stock)).ToList(), p, size, total);
            })
            .WithTags("Catalog")
            .WithSummary("Tìm/lọc sản phẩm đang bán; tồn khả dụng theo cửa hàng của người đăng nhập.");

        app.MapGet("/products/{id:guid}", async (Guid id, ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var product = await db.Products.AsNoTracking().Include(x => x.Category).Include(x => x.Skus)
                .SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct) ?? throw ApiException.NotFound("Không tìm thấy sản phẩm.");
            var stock = await StockFor(db, actor.StoreId, product.Skus.Select(s => s.Id), ct);
            return ToDto(product, stock);
        }).WithTags("Catalog");

        app.MapGet("/skus/{id:guid}/availability", async (Guid id, ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var sku = await db.Skus.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct)
                ?? throw ApiException.NotFound("Không tìm thấy SKU.");
            var level = await db.StockLevels.AsNoTracking()
                .SingleOrDefaultAsync(l => l.StoreId == actor.StoreId && l.SkuId == id, ct);
            var onHand = level?.OnHand ?? 0;
            var reserved = level?.Reserved ?? 0;
            return new AvailabilityDto(sku.Id, sku.Code, onHand, reserved, sku.IsActive ? onHand - reserved : 0, sku.IsActive);
        }).WithTags("Catalog");

        app.MapGet("/skus/lookup", async (string? code, ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var value = code?.Trim();
            if (string.IsNullOrEmpty(value)) throw ApiException.Field("code", "Nhập hoặc quét mã SKU/barcode.");
            var sku = await db.Skus.AsNoTracking().Include(s => s.Product)
                .SingleOrDefaultAsync(s => (s.Code == value.ToUpper() || s.Barcode == value) && s.IsActive && s.Product!.IsActive, ct)
                ?? throw ApiException.NotFound("Không tìm thấy SKU với mã này.");
            var stock = await StockFor(db, actor.StoreId, [sku.Id], ct);
            return new SkuLookupDto(sku.ProductId, sku.Product!.Name, ToDto(sku, stock));
        }).WithTags("Catalog").WithSummary("Tra SKU theo mã SKU hoặc barcode (dùng cho quét mã).");
    }

    public static async Task<Dictionary<Guid, int>> StockFor(StoreDbContext db, Guid storeId, IEnumerable<Guid> skuIds, CancellationToken ct)
    {
        var ids = skuIds.Distinct().ToList();
        return await db.StockLevels.AsNoTracking()
            .Where(l => l.StoreId == storeId && ids.Contains(l.SkuId))
            .ToDictionaryAsync(l => l.SkuId, l => l.OnHand - l.Reserved, ct);
    }

    private static ProductDto ToDto(Product product, IReadOnlyDictionary<Guid, int> stock)
    {
        var skus = product.Skus.Where(s => s.IsActive).OrderBy(s => s.PriceVnd).ThenBy(s => s.Code)
            .Select(s => ToDto(s, stock)).ToList();
        var minPrice = skus.Count > 0 ? skus.Min(s => s.PriceVnd) : 0;
        return new ProductDto(product.Id, product.Name, product.Brand, product.CategoryId, product.Category!.Name,
            product.Category.Slug, product.Description, minPrice, minPrice, skus.Count > 0 ? skus.Max(s => s.PriceVnd) : 0,
            skus.Sum(s => s.Available), skus.Count > 0 ? skus.Max(s => s.WarrantyMonths) : 0, skus,
            product.ImageUrl, product.ImageAlt, product.ImageSourceUrl);
    }

    private static SkuDto ToDto(Sku sku, IReadOnlyDictionary<Guid, int> stock) =>
        new(sku.Id, sku.Code, sku.Barcode, sku.Name, sku.PriceVnd, stock.GetValueOrDefault(sku.Id), sku.WarrantyMonths,
            sku.WarrantyPolicy, sku.SerialTracked, sku.Specs);
}

public static class Like
{
    public static string Escape(string value) =>
        value.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

    public static string Contains(string value) => $"%{Escape(value)}%";
    public static string Exact(string value) => Escape(value);
    public static string Prefix(string value) => $"{Escape(value)}%";
}
