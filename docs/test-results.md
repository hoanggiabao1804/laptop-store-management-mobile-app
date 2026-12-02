# Kết quả kiểm thử backend — 03/12/2026

Phạm vi: integration test API (`tests/LaptopStaff.Api.Tests`) chạy với PostgreSQL 18 thật (mỗi lần chạy tạo database
tạm, migrate, seed demo rồi xóa). Chưa bao gồm kiểm thử UI mobile, build APK hay máy thật (phần của Thắng/Bảo).

Môi trường: .NET SDK 10.0.401, PostgreSQL 18 (Docker), Linux. Lệnh: `dotnet test LaptopStaff.slnx`.
Kết quả: **25/25 đạt**, chạy 3 lần liên tiếp không lỗi (gồm các test đồng thời), ~4 giây/lần. Build Release 0 warning.

| Test       | Kết quả bắt buộc (theo plan)                                                      | Actual result                                                                                     | Trạng thái |
| ---------- | --------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------- | ---------- |
| AUTH-01    | Chưa login bị 401; sai mật khẩu bị từ chối                                         | `/me`, `/orders`, `/products` không token → 401 `UNAUTHORIZED`; sai mật khẩu/không có user → cùng 401 `INVALID_CREDENTIALS`; token giả → 401 | Đạt |
| AUTH-02    | Refresh hợp lệ hoặc yêu cầu login; logout thu hồi refresh; tài khoản khóa bị chặn  | Refresh xoay vòng; dùng lại token cũ → 401 `REFRESH_TOKEN_REUSED` và thu hồi cả chuỗi; logout → access + refresh đều 401; sai 5 lần → 403 `ACCOUNT_LOCKED`; manager khóa → token đang dùng 401, đăng nhập 403 `ACCOUNT_DISABLED`, mở khóa đăng nhập lại được | Đạt |
| F02        | Đổi mật khẩu                                                                       | Sai mật khẩu cũ → 422 `fieldErrors.currentPassword`; mật khẩu yếu → 422; thành công → phiên cũ 401, token mới dùng được | Đạt |
| ACL-01     | A không đọc hồ sơ B bằng API trực tiếp                                             | `/me` của A/B trả đúng id riêng; không có endpoint hồ sơ đồng nghiệp; staff gọi `/admin/*` → 403 | Đạt |
| ACL-02     | A không đọc/list/tìm/receipt đơn ngoài quyền; summary không gộp đơn B              | B gọi chi tiết/receipt/cancel/tra bảo hành đơn của A → 404; tìm theo mã đơn không ra; list của B chỉ gồm đơn B tạo/được giao, `total` khớp; doanh thu summary A = tổng đơn A hoàn tất trong DB | Đạt |
| ACL-02b    | Đơn được giao                                                                      | Manager giao đơn A cho B → B xem được; `createdById`, `salesStaffId` vẫn là A; staff gọi assign → 403 | Đạt |
| ACL-03     | Gửi createdBy/role/price trái phép không sửa được quyền hay tiền                   | Gửi `createdById`, `salesStaffId`, `storeId`, `role`, `totalVnd`, `unitPriceVnd` giả → server bỏ qua, giá lấy từ SKU; thanh toán sai số tiền → 422 `AMOUNT_MISMATCH` | Đạt |
| ACL-04     | Sản phẩm không trả giá nhập; tra bảo hành không lộ đơn người khác                  | JSON list/detail không có `cost`/`margin`/`profit`; B tra serial của đơn A → 404                 | Đạt |
| F03/F05    | Tìm/lọc sản phẩm; tra/tạo khách                                                    | Lọc danh mục, từ khóa, giá, còn hàng, tra mã SKU; tra khách theo `+84…`; trùng số → 409 `CUSTOMER_EXISTS` | Đạt |
| ORDER-01   | Nháp → xác nhận → trả tiền → nhập serial → hoàn tất                                | Nháp không giữ hàng; sửa/mở lại nháp; xác nhận reserved 0→1 (laptop) và 0→2 (chuột); chưa trả tiền → 409 `NOT_PAID`; tiền mặt PAID ghi người xác nhận; bàn giao → onHand 3→2, reserved 1→0; phiếu có serial; bảo hành ACTIVE; audit đủ 5 bước | Đạt |
| ORDER-02   | Chặn đơn rỗng, số lượng sai, SKU hết/ngừng bán; đổi giá báo lại                    | Rỗng/qty 0/SKU lạ/SKU lặp → 422; đổi giá → 409 `PRICE_CHANGED` `newTotalVnd=2.400.000`, không giữ hàng, GET trả tổng mới, xác nhận lại với `acceptedTotalVnd` thành công; SKU ngừng bán → 409 `SKU_UNAVAILABLE` | Đạt |
| STOCK-01   | Hai request đồng thời chỉ giữ được món cuối một lần                                | 5 vòng A và B xác nhận song song SKU tồn 1: mỗi vòng đúng một 200 và một 409 `OUT_OF_STOCK`, reserved = 1; đơn nhiều dòng thiếu một dòng → rollback toàn bộ | Đạt |
| STOCK-02   | Hủy trả reserved đúng một lần; hoàn tất giảm onHand/reserved đúng                  | Hủy: reserved 3→0, hủy lại → 409, reserved vẫn 0, đơn vẫn còn trong DB; đơn đã PAID hủy → 409 `ORDER_HAS_PAYMENT` | Đạt |
| PAY-01     | QR không tự PAID; người có quyền xác nhận được ghi log; thiếu/vượt tiền bị chặn     | Chuyển khoản → `PENDING_VERIFICATION`, chưa bàn giao/hủy/thanh toán lại được; từ chối thiếu lý do → 422; từ chối → UNPAID + lý do; xác minh → PAID với `verifiedById` | Đạt |
| PAY-02     | Payment/cancel đồng thời không tạo đơn hủy nhưng có tiền                           | 8 vòng chạy song song: luôn đúng một thao tác thành công; đơn hủy thì không có payment; đối soát tồn khớp | Đạt |
| SERIAL-01  | Sai SKU, đã bán, trùng hoặc thiếu serial không được giao                           | Thiếu/trùng → 422; sai SKU `WRONG_SKU`, không tồn tại `NOT_FOUND`, đã bán `ALREADY_SOLD` (422 `SERIAL_INVALID`); tồn không đổi khi lỗi | Đạt |
| RETRY-01   | Lặp key, nhấn hai lần, timeout/retry không trùng đơn/payment/fulfillment           | Hai request cùng key đồng thời → cùng response; retry với version cũ → trả kết quả đã lưu; cùng key khác payload → 422; DB có đúng 1 payment; confirm lặp key không giữ hàng hai lần; thiếu key → 400 | Đạt |
| HISTORY-01 | Đổi tên/giá/chính sách danh mục không sửa đơn cũ                                   | Đổi giá, tên, bảo hành SKU sau khi bán → phiếu trước/sau giống hệt                                | Đạt |
| VERSION    | Version cũ trả xung đột để app tải lại                                             | PATCH với version cũ → 409 `VERSION_CONFLICT`; thiếu version → 422                               | Đạt |
| CONSISTENCY| Seed nhất quán payment/reservation/stock                                           | Sau seed và toàn bộ test: `/admin/stock/reconciliation` `consistent = true`; ≥ 20 đơn đủ 4 trạng thái | Đạt |

## Smoke test thủ công (API chạy thật, 03/12/2026)

`db reset` → seed 20 sản phẩm, 10 khách, 20 đơn. Chạy luồng bằng HTTP: login A/B, tìm sản phẩm, B xem đơn A → 404,
A giữ MacBook (tồn 1) → B xác nhận → 409 `OUT_OF_STOCK`, thanh toán tiền mặt, giao sai serial → 422 `WRONG_SKU`,
giao đúng → `COMPLETED`, phiếu, tra bảo hành A thấy/B 404, đối soát tồn khớp, logout → token 401.
Lỗi tìm thấy và đã sửa: `/me/sales-summary` trả 500 do truyền mốc thời gian UTC+7 vào PostgreSQL (`timestamptz` chỉ
nhận UTC) → đổi sang UTC.

## Chưa kiểm thử / giới hạn

- Chưa chạy trên điện thoại thật với APK; chưa có test UI (CACHE-01, BUILD-01 thuộc mobile).
- F16/F17 (duyệt giảm giá, thông báo) chưa làm theo điều kiện nhận phần mở rộng của plan.
- CI đã thêm job PostgreSQL + `dotnet test` nhưng chưa chạy trên GitHub.
