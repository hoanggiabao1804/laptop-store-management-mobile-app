# Laptop Staff

Khung ứng dụng nhân viên cửa hàng laptop theo kế hoạch 14 ngày.

## Cấu trúc

- `mobile/`: Expo SDK 58, React Native 0.88, TypeScript, Expo Router.
- `mobile/src/app/`: routes; `src/features/`: auth, products, customers, orders, profile.
- `server/LaptopStaff.Api/`: ASP.NET Core 10, EF Core, PostgreSQL provider.
- `infra/`: PostgreSQL 18 Docker Compose; `docs/`: tài liệu; `tests/`: kiểm thử.
- Đã cài TanStack Query, Zustand, React Hook Form, Zod, SecureStore, Camera, development client.
- UI dùng component React Native, bộ màu/typography tại `mobile/src/theme/tokens.ts`, component dùng chung tại `src/components/`, Ionicons và `expo-image` cho ảnh từ URL public.

## Chạy backend

Từ thư mục gốc, dùng .NET SDK 10.0.401:

```powershell
dotnet restore LaptopStaff.slnx
dotnet run --project server/LaptopStaff.Api
```

API: http://localhost:5080/health. OpenAPI JSON: http://localhost:5080/openapi/v1.json trong Development.
`/health/ready` kiểm tra PostgreSQL, trả 503 nếu chưa cấu hình hoặc chưa kết nối được.

## PostgreSQL

Mở Docker Desktop, sau đó:

```powershell
Copy-Item infra/.env.example infra/.env
# Sửa POSTGRES_PASSWORD trong infra/.env trước khi chạy.
docker compose --env-file infra/.env -f infra/compose.yaml up -d
```

Database riêng ở cổng 5433, không dùng database đồ án desktop.
Đặt connection string trong terminal chạy API, thay mật khẩu bằng giá trị local:

```powershell
$env:ConnectionStrings__Store = 'Host=localhost;Port=5433;Database=laptop_staff;Username=laptop_staff;Password=YOUR_LOCAL_PASSWORD'
dotnet run --project server/LaptopStaff.Api
```

Không commit mật khẩu. Nếu `localhost` trên máy không trỏ về `127.0.0.1`, dùng `Host=127.0.0.1`.

Trên máy hiện tại, container đã được tạo và mật khẩu local đã được sinh trong `infra/.env`.
API tự đọc `server/LaptopStaff.Api/appsettings.Local.json` trong Development; hai file này được Git bỏ qua.
Không cần chép đè các file local đã có. Khi dựng máy mới, có thể sao chép `appsettings.Local.example.json`
thành `appsettings.Local.json`, đặt connection string khớp `infra/.env` và `Jwt:SigningKey` ngẫu nhiên ≥ 32 ký tự.
Thiếu `Jwt:SigningKey` thì Development tự sinh key tạm (token mất hiệu lực khi khởi động lại); môi trường khác bắt buộc cấu hình.

## Database: migration và dữ liệu demo

```powershell
dotnet tool restore
dotnet run --project server/LaptopStaff.Api -- db reset     # xóa, migrate, seed (chỉ Development hoặc Seed:AllowReset=true)
dotnet run --project server/LaptopStaff.Api -- db migrate   # chỉ áp migration
dotnet run --project server/LaptopStaff.Api -- db seed      # migrate + seed mới hoặc bổ sung ảnh còn thiếu
dotnet ef migrations add <Ten> --project server/LaptopStaff.Api --output-dir Data/Migrations
```

Seed chỉ dùng dữ liệu giả: 1 cửa hàng, 5 danh mục, 20 sản phẩm/21 SKU (laptop/màn hình có serial, phụ kiện không serial,
một SKU hết hàng, MacBook tồn 1 để demo tranh món cuối), 10 khách, 20 đơn đủ trạng thái được tạo qua chính
`OrderService` nên payment/reserved/tồn/serial luôn khớp, kèm một yêu cầu giảm giá đang chờ (đơn của A) và một
yêu cầu đã duyệt (đơn của B) để demo F16/F17. Tài khoản `staff.a`, `staff.b`, `manager`; mật khẩu mặc định
`Demo@12345` (đổi bằng `Seed:DemoPassword`).

20 sản phẩm demo có ảnh từ URL HTTPS public; không tải ảnh vào source hoặc database.
Manifest và nguồn ảnh nằm tại `server/LaptopStaff.Api/Seed/product-images.json`.
Chạy `db seed` trên database đang có dữ liệu sẽ chỉ bổ sung ảnh cho các SKU demo chưa có ảnh,
giữ nguyên đơn hàng, khách hàng, giá và tồn kho. Ảnh đã có không bị ghi đè.
Tên RAM demo cũ “Fury Beast” được sửa thành “Fury Impact” cho đúng loại SODIMM khi bổ sung ảnh lần đầu;
snapshot trong đơn hàng cũ vẫn được giữ.

Để cập nhật từ phiên bản trước, dừng API rồi chạy `dotnet run --project server/LaptopStaff.Api -- db seed`,
sau đó khởi động API lại. Migration `ProductDemoImages` chỉ thêm các cột nullable
`image_url`, `image_alt`, `image_source_url`. Không cần `db reset`.
Ảnh minh họa dòng sản phẩm; cấu hình/giá/bảo hành lấy theo SKU. Khi nguồn ngoài không tải được,
app hiển thị placeholder và vẫn cho phép tra cứu, chọn cấu hình.

Backend: [ERD và quyền dữ liệu](docs/erd.md), [API contract](docs/api-contract.md), [kết quả kiểm thử](docs/test-results.md).

## Chạy mobile

Node 24 và npm 11 đã được kiểm tra. Dùng lockfile để cài lại:

```powershell
cd mobile
npm.cmd ci
Copy-Item .env.example .env
npm.cmd start
```

Sửa `EXPO_PUBLIC_API_URL` trong `mobile/.env`:

- Android emulator: `http://10.0.2.2:5080`.
- Web local: `http://localhost:5080`, chạy `npm run web`.
- Điện thoại thật: dùng IP LAN của máy API; chạy API với `--urls http://0.0.0.0:5080` trong môi trường phát triển, cấu hình firewall nếu cần.
- Môi trường demo chia sẻ dùng HTTPS. `EXPO_PUBLIC_*` không được chứa secret.

SDK 58 dùng development build. Build Android local cần Android SDK và JDK tương thích:

```powershell
npm run android:build
```

Hoặc đăng nhập tài khoản Expo để build cloud:

```powershell
npx eas-cli@latest login
npx eas-cli@latest build --platform android --profile development
npx eas-cli@latest build --platform android --profile preview
```

Profile preview tạo APK độc lập. Cấu hình `EXPO_PUBLIC_API_URL` HTTPS trong môi trường build trước khi build.
Chưa liên kết tài khoản Expo hoặc build APK.

## Kiểm tra

```powershell
dotnet build LaptopStaff.slnx
dotnet test LaptopStaff.slnx   # cần PostgreSQL từ infra/compose.yaml hoặc biến LAPTOPSTAFF_TEST_DB
cd mobile
npm run typecheck
npm run lint
npx expo-doctor
npx expo export --platform android
```

## Trạng thái

Đã triển khai mobile shell, đăng nhập/phiên, hồ sơ, catalog có ảnh và bộ lọc danh mục/còn hàng,
tra khách, tra mã SKU/barcode, chọn hai SKU để so sánh, tra bảo hành, giỏ/đơn nháp,
thanh toán, bàn giao, phiếu bán hàng, duyệt giảm giá và thông báo.
Giao diện dùng nền sáng, màu teal, nhãn trạng thái tiếng Việt; các thao tác hủy/thanh toán/bàn giao
có bước xác nhận. Chọn cấu hình trong giỏ dùng đúng giá của SKU.
Backend đã có auth/phiên, phân quyền đối tượng, sản phẩm, khách, đơn nháp/xác nhận/hủy, thanh toán, bàn giao serial,
phiếu, tổng quan cá nhân, tra bảo hành, công cụ quản lý tối thiểu, duyệt giảm giá (F16), hộp thông báo polling (F17)
và 34 integration test PostgreSQL.
Xem [kết quả thiết lập](docs/setup.md).
