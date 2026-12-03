using System.Text.Json;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Auth;
using LaptopStaff.Api.Modules.Orders;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Seed;

/// <summary>
/// Fake demo data only. Orders are created through <see cref="OrderService"/> so payment, reservation,
/// stock and serial state are always consistent with each other.
/// </summary>
public sealed class DemoSeeder(StoreDbContext db, IPasswordHasher<StaffUser> hasher, IConfiguration config, ILogger<DemoSeeder> logger)
{
    public static readonly Guid StoreId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid StaffAId = Guid.Parse("20000000-0000-0000-0000-00000000000a");
    public static readonly Guid StaffBId = Guid.Parse("20000000-0000-0000-0000-00000000000b");
    public static readonly Guid ManagerId = Guid.Parse("20000000-0000-0000-0000-0000000000ff");
    /// <summary>Demo-only default; override with Seed:DemoPassword. Never a real credential.</summary>
    public const string DefaultDemoPassword = "Demo@12345";

    private sealed class SeedClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private sealed record SkuSeed(string Code, string Name, long Price, long Cost, int Warranty, bool Serial, int Stock,
        Dictionary<string, string> Specs);

    private sealed record ProductSeed(string Category, string Name, string Brand, string Description, params SkuSeed[] Skus);

    public async Task<bool> SeedAsync(CancellationToken ct = default)
    {
        if (await db.Stores.AnyAsync(ct))
        {
            var updated = await CatalogImageSeeder.ApplyAsync(db, ct);
            logger.LogInformation("Existing demo data preserved; added missing images to {Count} products.", updated);
            return false;
        }

        var realNow = DateTimeOffset.UtcNow;
        var clock = new SeedClock(realNow.AddDays(-45));
        var password = config["Seed:DemoPassword"] is { Length: > 0 } configured ? configured : DefaultDemoPassword;

        db.Stores.Add(new Store { Id = StoreId, Code = "CH01", Name = "Laptop Staff — Cửa hàng Demo Quận 1", Address = "123 Đường Demo, Quận 1, TP.HCM" });
        db.Users.AddRange(
            User(StaffAId, "staff.a", "Nguyễn Văn An", StaffRole.Staff, "an.staff@demo.local", "0901000001"),
            User(StaffBId, "staff.b", "Trần Thị Bình", StaffRole.Staff, "binh.staff@demo.local", "0901000002"),
            User(ManagerId, "manager", "Lê Minh Quân", StaffRole.Manager, "quan.manager@demo.local", "0901000003"));

        var categories = new Dictionary<string, Category>
        {
            ["laptop"] = new() { Id = Guid.NewGuid(), Name = "Laptop", Slug = "laptop" },
            ["man-hinh"] = new() { Id = Guid.NewGuid(), Name = "Màn hình", Slug = "man-hinh" },
            ["linh-kien"] = new() { Id = Guid.NewGuid(), Name = "Linh kiện", Slug = "linh-kien" },
            ["phu-kien"] = new() { Id = Guid.NewGuid(), Name = "Phụ kiện", Slug = "phu-kien" },
            ["am-thanh"] = new() { Id = Guid.NewGuid(), Name = "Âm thanh", Slug = "am-thanh" },
        };
        db.Categories.AddRange(categories.Values);

        var skus = new Dictionary<string, Sku>();
        var barcode = 8930000000001L;
        foreach (var p in Catalog())
        {
            var product = new Product
            {
                Id = Guid.NewGuid(), CategoryId = categories[p.Category].Id, Name = p.Name, Brand = p.Brand, Description = p.Description,
            };
            db.Products.Add(product);
            foreach (var s in p.Skus)
            {
                var sku = new Sku
                {
                    Id = Guid.NewGuid(), ProductId = product.Id, Product = product, Code = s.Code, Barcode = (barcode++).ToString(),
                    Name = s.Name, PriceVnd = s.Price, CostVnd = s.Cost, WarrantyMonths = s.Warranty, SerialTracked = s.Serial,
                    Specs = s.Specs, WarrantyPolicy = s.Warranty == 0 ? "Không bảo hành, đổi mới trong 7 ngày nếu lỗi nhà sản xuất."
                        : $"Bảo hành chính hãng {s.Warranty} tháng tính từ ngày bàn giao; giữ phiếu bán hàng và serial.",
                };
                db.Skus.Add(sku);
                skus[s.Code] = sku;
                db.StockLevels.Add(new StockLevel { StoreId = StoreId, SkuId = sku.Id, OnHand = s.Stock, Reserved = 0 });
                if (s.Serial)
                {
                    for (var i = 1; i <= s.Stock; i++)
                    {
                        db.SerialUnits.Add(new SerialUnit
                        {
                            Id = Guid.NewGuid(), SkuId = sku.Id, StoreId = StoreId, Serial = $"{s.Code.Replace("-", "")}{i:D4}",
                            Status = SerialStatus.InStock,
                        });
                    }
                }
            }
        }

        var customers = new[]
        {
            ("Phạm Quốc Huy", "0912000001"), ("Võ Thị Mai", "0912000002"), ("Đặng Minh Khoa", "0912000003"),
            ("Bùi Thu Trang", "0912000004"), ("Hoàng Gia Bảo", "0912000005"), ("Ngô Thanh Tùng", "0912000006"),
            ("Lý Ngọc Hân", "0912000007"), ("Trịnh Văn Long", "0912000008"), ("Đỗ Phương Linh", "0912000009"),
            ("Mai Anh Tuấn", "0912000010"),
        }.Select((c, i) => new Customer
        {
            Id = Guid.NewGuid(), FullName = c.Item1, Phone = c.Item2, Email = $"khach{i + 1}@demo.local",
            CreatedAt = clock.Now, CreatedById = i % 2 == 0 ? StaffAId : StaffBId,
        }).ToList();
        db.Customers.AddRange(customers);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        await CatalogImageSeeder.ApplyAsync(db, ct);

        await SeedOrdersAsync(clock, realNow, skus.ToDictionary(k => k.Key, v => v.Value.Id), customers.Select(c => c.Id).ToList(), ct);
        logger.LogInformation("Demo data seeded: {Products} products, {Customers} customers, 20 orders.", Catalog().Count(), customers.Count);
        return true;

        StaffUser User(Guid id, string username, string name, StaffRole role, string email, string phone)
        {
            var user = new StaffUser
            {
                Id = id, Username = username, DisplayName = name, Role = role, StoreId = StoreId, Email = email, Phone = phone,
                PasswordHash = "", SecurityStamp = AuthService.NewSecurityStamp(), CreatedAt = clock.Now,
            };
            user.PasswordHash = hasher.HashPassword(user, password);
            return user;
        }
    }

    private async Task SeedOrdersAsync(SeedClock clock, DateTimeOffset realNow, Dictionary<string, Guid> sku, List<Guid> customers, CancellationToken ct)
    {
        var audit = new AuditWriter(db, clock);
        var service = new OrderService(db, audit, new NotificationWriter(db, clock), clock);
        var a = new Actor(StaffAId, StoreId, StaffRole.Staff);
        var b = new Actor(StaffBId, StoreId, StaffRole.Staff);
        var manager = new Actor(ManagerId, StoreId, StaffRole.Manager);
        var step = 0;

        async Task<OrderDto> Draft(Actor actor, Guid? customer, DateTimeOffset at, params (string Code, int Qty)[] items)
        {
            clock.Now = at;
            db.ChangeTracker.Clear();
            return await service.CreateDraftAsync(actor, new CreateDraftRequest(customer,
                items.Select(i => new OrderItemInput(sku[i.Code], i.Qty)).ToList()), ct);
        }

        async Task<OrderDto> Run(Func<Task<string>> action)
        {
            clock.Now = clock.Now.AddMinutes(7);
            db.ChangeTracker.Clear();
            var json = await action();
            return JsonSerializer.Deserialize<OrderDto>(json, Json.Options)!;
        }

        string Key() => $"seed-{++step:D4}-key";

        async Task<OrderDto> Confirm(Actor actor, OrderDto o) =>
            await Run(() => service.ConfirmAsync(actor, o.Id, new ConfirmRequest(o.Version, null), Key(), ct));

        async Task<OrderDto> Pay(Actor actor, OrderDto o, string method) =>
            await Run(() => service.PayAsync(actor, o.Id, new PaymentRequest(o.Version, method, null), Key(), ct));

        async Task<OrderDto> Verify(Actor actor, OrderDto o, bool approved, string? reason = null) =>
            await Run(() => service.VerifyPaymentAsync(actor, o.Id, new VerifyPaymentRequest(o.Version, approved, reason), Key(), ct));

        async Task<OrderDto> Fulfill(Actor actor, OrderDto o)
        {
            var lines = new List<FulfillLineInput>();
            foreach (var line in o.Items.Where(i => i.SerialTracked))
            {
                var serials = await db.SerialUnits.AsNoTracking()
                    .Where(s => s.SkuId == line.SkuId && s.Status == SerialStatus.InStock)
                    .OrderBy(s => s.Serial).Take(line.Quantity).Select(s => s.Serial).ToListAsync(ct);
                lines.Add(new FulfillLineInput(line.SkuId, serials));
            }
            return await Run(() => service.FulfillAsync(actor, o.Id, new FulfillRequest(o.Version, lines), Key(), ct));
        }

        async Task Complete(Actor actor, OrderDto o, string method)
        {
            o = await Confirm(actor, o);
            o = await Pay(actor, o, method);
            if (method == "BANK_TRANSFER") o = await Verify(actor, o, true);
            await Fulfill(actor, o);
        }

        var h = (double hours) => realNow.AddHours(-hours);

        // Previous-month sale (outside the default "this month" summary).
        var monthStart = new DateTimeOffset(realNow.ToOffset(TimeSpan.FromHours(7)).Year, realNow.ToOffset(TimeSpan.FromHours(7)).Month, 1, 0, 0, 0, TimeSpan.FromHours(7));
        await Complete(a, await Draft(a, customers[9], monthStart.AddDays(-5), ("LT-DELL-INS15-I5", 1)), "CASH");

        // Completed sales for staff A and B.
        await Complete(a, await Draft(a, customers[0], h(30), ("LT-ASUS-VB15-I5", 1), ("PK-LOGI-M331", 1)), "CASH");
        await Complete(a, await Draft(a, customers[1], h(28), ("LT-LEN-TP14-R7", 1)), "BANK_TRANSFER");
        await Complete(a, await Draft(a, customers[2], h(26), ("MH-DELL-P2425", 2)), "CASH");
        await Complete(a, await Draft(a, null, h(24), ("PK-SAN-USB64", 3), ("PK-UGR-HUB7", 1)), "CASH");
        await Complete(a, await Draft(a, customers[3], h(20), ("LT-HP-PAV14-I7", 1), ("LK-KIN-RAM16", 2)), "BANK_TRANSFER");
        await Complete(b, await Draft(b, customers[4], h(22), ("LT-ACER-NIT5-R5", 1), ("AT-SONY-WH1000", 1)), "CASH");
        await Complete(b, await Draft(b, customers[5], h(18), ("LT-MSI-MOD14-I5", 1)), "BANK_TRANSFER");
        await Complete(b, await Draft(b, null, h(16), ("PK-LOGI-K380", 2)), "CASH");

        // Confirmed and paid, waiting for delivery (A).
        var o = await Confirm(a, await Draft(a, customers[6], h(10), ("LT-ASUS-VB15-I7", 1)));
        await Pay(a, o, "CASH");

        // Transfer waiting for manual verification (A).
        o = await Confirm(a, await Draft(a, customers[7], h(8), ("LT-LEN-IDP5-I5", 1), ("PK-LOGI-M331", 1)));
        await Pay(a, o, "BANK_TRANSFER");

        // Transfer rejected → back to UNPAID (B).
        o = await Confirm(b, await Draft(b, customers[8], h(7), ("MH-LG-27UL", 1)));
        o = await Pay(b, o, "BANK_TRANSFER");
        await Verify(b, o, false, "Chưa thấy tiền vào tài khoản cửa hàng");

        // Confirmed, unpaid (holding stock) for A and B; one of A's orders assigned to B by the manager.
        await Confirm(a, await Draft(a, customers[0], h(6), ("LK-SAM-SSD1T", 1)));
        await Confirm(b, await Draft(b, customers[1], h(5.5), ("LT-DELL-INS15-I5", 1)));
        o = await Confirm(a, await Draft(a, customers[2], h(5), ("AT-JBL-GO3", 2)));
        clock.Now = clock.Now.AddMinutes(10);
        db.ChangeTracker.Clear();
        await service.AssignAsync(manager, o.Id, StaffBId, o.Version, ct);

        // Drafts (no stock held).
        // F16 demo: A's draft has a pending discount request; B's draft has an approved one ready to confirm.
        o = await Draft(a, customers[3], h(3), ("LT-HP-PAV14-I7", 1));
        clock.Now = clock.Now.AddMinutes(5);
        db.ChangeTracker.Clear();
        await service.RequestDiscountAsync(a, o.Id, new DiscountRequestInput(o.Version, 500_000, "Khách thân thiết, mua kèm phụ kiện"), ct);
        await Draft(a, null, h(2.5), ("PK-UGR-HUB7", 2), ("PK-SAN-USB64", 1));
        o = await Draft(b, customers[4], h(2), ("MH-DELL-P2425", 1));
        clock.Now = clock.Now.AddMinutes(5);
        db.ChangeTracker.Clear();
        var approval = await service.RequestDiscountAsync(b, o.Id, new DiscountRequestInput(o.Version, 200_000, "Màn hình trưng bày, hộp đã mở"), ct);
        clock.Now = clock.Now.AddMinutes(10);
        db.ChangeTracker.Clear();
        await service.ReviewDiscountAsync(manager, approval.Id, true,
            new ReviewApprovalInput(approval.OrderVersion, approval.DiscountVnd, "Đồng ý, ghi rõ hàng trưng bày"), ct);

        // Cancelled: a draft (A) and a confirmed order whose reservation was released (B).
        o = await Draft(a, customers[5], h(12), ("LT-ACER-NIT5-R5", 1));
        await Run(() => service.CancelAsync(a, o.Id, new CancelRequest(o.Version, "Khách đổi ý, chưa mua"), ct));
        o = await Confirm(b, await Draft(b, customers[6], h(11), ("LK-KIN-RAM16", 1)));
        await Run(() => service.CancelAsync(b, o.Id, new CancelRequest(o.Version, "Khách không quay lại thanh toán"), ct));
        db.ChangeTracker.Clear();
    }

    private static IEnumerable<ProductSeed> Catalog()
    {
        static Dictionary<string, string> S(params string[] kv) =>
            Enumerable.Range(0, kv.Length / 2).ToDictionary(i => kv[i * 2], i => kv[i * 2 + 1]);

        yield return new("laptop", "ASUS Vivobook 15", "ASUS", "Laptop văn phòng 15.6 inch mỏng nhẹ.",
            new SkuSeed("LT-ASUS-VB15-I5", "i5-1335U / 16GB / 512GB", 15_990_000, 13_200_000, 24, true, 6, S("CPU", "Intel Core i5-1335U", "RAM", "16GB DDR4", "SSD", "512GB NVMe", "Màn hình", "15.6\" FHD")),
            new SkuSeed("LT-ASUS-VB15-I7", "i7-1355U / 16GB / 1TB", 19_490_000, 16_300_000, 24, true, 4, S("CPU", "Intel Core i7-1355U", "RAM", "16GB DDR4", "SSD", "1TB NVMe", "Màn hình", "15.6\" FHD")));
        yield return new("laptop", "Lenovo ThinkPad E14 Gen 5", "Lenovo", "Laptop doanh nghiệp bền bỉ, bàn phím tốt.",
            new SkuSeed("LT-LEN-TP14-R7", "Ryzen 7 7730U / 16GB / 512GB", 21_990_000, 18_700_000, 24, true, 4, S("CPU", "AMD Ryzen 7 7730U", "RAM", "16GB", "SSD", "512GB", "Màn hình", "14\" WUXGA")));
        yield return new("laptop", "Lenovo IdeaPad Slim 5", "Lenovo", "Laptop mỏng nhẹ, pin lâu.",
            new SkuSeed("LT-LEN-IDP5-I5", "i5-13420H / 16GB / 512GB", 17_490_000, 14_800_000, 24, true, 3, S("CPU", "Intel Core i5-13420H", "RAM", "16GB", "SSD", "512GB", "Màn hình", "14\" OLED")));
        yield return new("laptop", "Dell Inspiron 15 3530", "Dell", "Laptop phổ thông cho học tập và văn phòng.",
            new SkuSeed("LT-DELL-INS15-I5", "i5-1334U / 8GB / 512GB", 14_490_000, 12_100_000, 12, true, 5, S("CPU", "Intel Core i5-1334U", "RAM", "8GB", "SSD", "512GB", "Màn hình", "15.6\" FHD 120Hz")));
        yield return new("laptop", "HP Pavilion 14", "HP", "Laptop thời trang vỏ kim loại.",
            new SkuSeed("LT-HP-PAV14-I7", "i7-1355U / 16GB / 512GB", 20_990_000, 17_600_000, 12, true, 3, S("CPU", "Intel Core i7-1355U", "RAM", "16GB", "SSD", "512GB", "Màn hình", "14\" FHD")));
        yield return new("laptop", "Acer Nitro 5", "Acer", "Laptop gaming RTX cho game và đồ họa.",
            new SkuSeed("LT-ACER-NIT5-R5", "Ryzen 5 7535HS / RTX 3050 / 16GB", 22_490_000, 19_000_000, 24, true, 3, S("CPU", "AMD Ryzen 5 7535HS", "GPU", "RTX 3050 6GB", "RAM", "16GB", "Màn hình", "15.6\" 144Hz")));
        yield return new("laptop", "MSI Modern 14", "MSI", "Laptop gọn nhẹ giá tốt.",
            new SkuSeed("LT-MSI-MOD14-I5", "i5-1235U / 8GB / 512GB", 12_990_000, 10_900_000, 12, true, 3, S("CPU", "Intel Core i5-1235U", "RAM", "8GB", "SSD", "512GB", "Màn hình", "14\" FHD")));
        // Stock = 1: for the "two staff race for the last unit" demo.
        yield return new("laptop", "Apple MacBook Air M3 13", "Apple", "MacBook Air chip M3, màn Liquid Retina.",
            new SkuSeed("LT-APL-MBA13-M3", "M3 / 16GB / 512GB", 32_990_000, 29_500_000, 12, true, 1, S("Chip", "Apple M3 8-core", "RAM", "16GB", "SSD", "512GB", "Màn hình", "13.6\" Liquid Retina")));
        // Out of stock.
        yield return new("laptop", "ASUS ROG Zephyrus G14", "ASUS", "Laptop gaming cao cấp 14 inch.",
            new SkuSeed("LT-ASUS-ROG14-R9", "Ryzen 9 8945HS / RTX 4060 / 32GB", 45_990_000, 41_000_000, 24, true, 0, S("CPU", "AMD Ryzen 9 8945HS", "GPU", "RTX 4060 8GB", "RAM", "32GB", "Màn hình", "14\" OLED 120Hz")));
        yield return new("man-hinh", "Dell P2425H 24 inch", "Dell", "Màn hình IPS 24 inch cho văn phòng.",
            new SkuSeed("MH-DELL-P2425", "24\" FHD IPS 100Hz", 4_290_000, 3_400_000, 36, true, 6, S("Kích thước", "23.8\"", "Độ phân giải", "1920x1080", "Tấm nền", "IPS", "Tần số", "100Hz")));
        yield return new("man-hinh", "LG 27UL500 27 inch 4K", "LG", "Màn hình 4K HDR10 cho đồ họa.",
            new SkuSeed("MH-LG-27UL", "27\" 4K IPS", 7_490_000, 6_100_000, 24, true, 3, S("Kích thước", "27\"", "Độ phân giải", "3840x2160", "Tấm nền", "IPS", "HDR", "HDR10")));
        yield return new("linh-kien", "RAM Kingston Fury Impact DDR4", "Kingston", "RAM SODIMM nâng cấp cho laptop.",
            new SkuSeed("LK-KIN-RAM16", "16GB DDR4 3200 SODIMM", 1_090_000, 820_000, 36, false, 15, S("Dung lượng", "16GB", "Chuẩn", "DDR4 3200MHz", "Dạng", "SODIMM")));
        yield return new("linh-kien", "SSD Samsung 990 EVO", "Samsung", "SSD NVMe PCIe 4.0 tốc độ cao.",
            new SkuSeed("LK-SAM-SSD1T", "1TB NVMe PCIe 4.0", 2_390_000, 1_900_000, 60, false, 8, S("Dung lượng", "1TB", "Chuẩn", "M.2 2280 NVMe PCIe 4.0", "Đọc", "5000MB/s")));
        yield return new("phu-kien", "Chuột không dây Logitech M331", "Logitech", "Chuột silent không dây.",
            new SkuSeed("PK-LOGI-M331", "Đen, Silent Plus", 349_000, 240_000, 12, false, 25, S("Kết nối", "USB receiver 2.4GHz", "DPI", "1000")));
        yield return new("phu-kien", "Bàn phím Logitech K380", "Logitech", "Bàn phím Bluetooth đa thiết bị.",
            new SkuSeed("PK-LOGI-K380", "Bluetooth, xám", 690_000, 500_000, 12, false, 12, S("Kết nối", "Bluetooth", "Pin", "2 x AAA")));
        yield return new("phu-kien", "USB SanDisk Ultra Flair", "SanDisk", "USB 3.0 vỏ kim loại.",
            new SkuSeed("PK-SAN-USB64", "64GB USB 3.0", 159_000, 100_000, 0, false, 40, S("Dung lượng", "64GB", "Chuẩn", "USB 3.0")));
        yield return new("phu-kien", "Hub UGREEN USB-C 7 in 1", "UGREEN", "Hub mở rộng HDMI 4K, USB, đầu đọc thẻ.",
            new SkuSeed("PK-UGR-HUB7", "USB-C 7 cổng", 790_000, 560_000, 18, false, 10, S("Cổng", "HDMI 4K, 3xUSB-A, SD, microSD, PD 100W")));
        yield return new("phu-kien", "Đế tản nhiệt Cooler Master NotePal X3", "Cooler Master", "Đế tản nhiệt quạt 200mm cho laptop 17 inch.",
            new SkuSeed("PK-CM-NPX3", "Quạt 200mm, LED xanh", 590_000, 410_000, 6, false, 7, S("Quạt", "200mm", "Hỗ trợ", "Laptop đến 17\"")));
        yield return new("am-thanh", "Tai nghe Sony WH-1000XM5", "Sony", "Tai nghe chống ồn chủ động.",
            new SkuSeed("AT-SONY-WH1000", "Đen", 7_990_000, 6_500_000, 12, true, 3, S("Kết nối", "Bluetooth 5.2", "Pin", "30 giờ", "ANC", "Có")));
        yield return new("am-thanh", "Loa JBL Go 3", "JBL", "Loa bluetooth nhỏ gọn chống nước.",
            new SkuSeed("AT-JBL-GO3", "Xanh dương", 890_000, 650_000, 6, false, 9, S("Kết nối", "Bluetooth 5.1", "Chống nước", "IP67")));
    }
}
