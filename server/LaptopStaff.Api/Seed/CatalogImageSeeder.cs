using System.Text.Json;
using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Seed;

/// <summary>Optional demo artwork. No remote requests, stock changes or replacement of existing images.</summary>
public static class CatalogImageSeeder
{
    public sealed record ImageSeed(string SkuCode, string ImageUrl, string SourceUrl);

    public static IReadOnlyList<ImageSeed> ReadManifest()
    {
        using var stream = typeof(CatalogImageSeeder).Assembly.GetManifestResourceStream("LaptopStaff.Api.Seed.product-images.json")
            ?? throw new InvalidOperationException("Demo product image manifest is missing.");
        var images = JsonSerializer.Deserialize<List<ImageSeed>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        foreach (var image in images)
        {
            if (!Https(image.ImageUrl) || !Https(image.SourceUrl))
                throw new InvalidOperationException($"Invalid HTTPS image metadata for {image.SkuCode}.");
        }
        return images;
    }

    public static async Task<int> ApplyAsync(StoreDbContext db, CancellationToken ct = default)
    {
        // Only the known demo catalog: never match unrelated products by display name.
        var manifest = ReadManifest();
        var codes = manifest.Select(x => x.SkuCode).ToList();
        var products = await db.Products.Where(p => p.ImageUrl == null && p.Skus.Any(s => codes.Contains(s.Code)))
            .Include(p => p.Skus).ToListAsync(ct);
        foreach (var product in products)
        {
            var image = manifest.First(x => product.Skus.Any(s => s.Code == x.SkuCode));
            product.ImageUrl = image.ImageUrl;
            product.ImageSourceUrl = image.SourceUrl;
            // Correct the original demo label: the seeded SODIMM is Impact, not desktop Beast.
            if (image.SkuCode == "LK-KIN-RAM16" && product.Name == "RAM Kingston Fury Beast DDR4")
            {
                product.Name = "RAM Kingston Fury Impact DDR4";
                product.Description = "RAM SODIMM nâng cấp cho laptop.";
            }
            product.ImageAlt = $"Ảnh minh họa dòng {product.Name}; cấu hình thực tế theo SKU.";
        }
        await db.SaveChangesAsync(ct);
        return products.Count;
    }

    private static bool Https(string? value) => value is { Length: <= 2048 } &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
