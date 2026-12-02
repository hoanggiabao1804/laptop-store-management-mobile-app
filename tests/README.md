# Kiểm thử

Khởi tạo: lint, typecheck, Expo Doctor, Android JS export và build API.

## Integration test API (`LaptopStaff.Api.Tests`)

Chạy API thật (`WebApplicationFactory`) với PostgreSQL thật: mỗi lần chạy tạo database tạm `laptop_staff_test_*`,
áp migration, seed demo, chạy test rồi xóa database.

```powershell
docker compose --env-file infra/.env -f infra/compose.yaml up -d
dotnet test LaptopStaff.slnx
```

Kết nối lấy từ `infra/.env` (host 127.0.0.1) hoặc biến `LAPTOPSTAFF_TEST_DB` (connection string có quyền tạo database; CI dùng cách này).

Nhóm test bám theo ma trận nghiệm thu trong plan: AUTH, ACL, ORDER, STOCK (gồm tranh món cuối đồng thời), PAY
(gồm payment/cancel đồng thời), SERIAL, RETRY (idempotency), HISTORY, VERSION. Kết quả thực tế: [docs/test-results.md](../docs/test-results.md).

Mobile: chạy `npm.cmd run typecheck`, `npm.cmd run lint` và `npx.cmd expo export --platform web`
trong `mobile/`. Smoke test API demo đã kiểm tra login, danh sách/chi tiết đơn, phiếu và thông báo.
Chưa có actual result của màn hình trên điện thoại thật; CACHE-01/BUILD-01 vẫn cần nghiệm thu thiết bị.
