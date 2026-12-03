# Kết quả kiểm thử — 03/12/2026

## Cập nhật UX/UI và ảnh demo

Môi trường đợt kiểm tra này: Windows, .NET SDK 10.0.401, PostgreSQL 18 độc lập của dự án, Expo SDK 58, Edge headless (Playwright).

| Hạng mục | Kết quả |
| --- | --- |
| Backend Release | `dotnet test LaptopStaff.slnx --configuration Release --no-restore`: **34/34 đạt**, gồm 2 test mới cho metadata ảnh và seed bổ sung ảnh |
| Schema | `dotnet ef migrations has-pending-model-changes --project server/LaptopStaff.Api --configuration Release --no-build`: không còn thay đổi model chưa có migration |
| Nâng cấp dữ liệu | Migration `20261203020000_ProductDemoImages` thêm 3 cột nullable; bổ sung ảnh cho 20 sản phẩm demo trong database hiện có |
| Tính lặp lại của seed | Test xác nhận không ghi đè ảnh đã có, không thay đổi đơn/khách/tồn kho; chạy lại seed trên database hiện tại không cần bổ sung ảnh |
| Mobile | Typecheck và ESLint đạt |
| Bundle | `npx.cmd expo export --platform web --platform android` thành công; đây là bundle JavaScript, **không phải APK** |
| Trình duyệt | Đăng nhập thật; trang chủ; danh sách/chi tiết sản phẩm; chọn SKU Vivobook i7 và giỏ hiển thị 19.490.000 đ; tra khách; danh sách/chi tiết đơn; so sánh 2 SKU; hồ sơ |
| Trạng thái và thao tác | Lọc danh mục/còn hàng; tìm kiếm rỗng và bỏ bộ lọc; khóa thêm SKU hết hàng; tra mã SKU thủ công; đóng hộp xác nhận và kiểm tra đơn vẫn là nháp; phiếu bán hàng; tra bảo hành; thông báo |
| Lỗi và responsive | Giả lập ảnh không tải được vẫn dùng được chi tiết sản phẩm; giả lập API 503 rồi thử lại thành công; danh sách không tràn ngang tài liệu ở 320/768/1280 px |
| Ảnh | 20 URL ảnh public tải được tại thời điểm kiểm tra; xem contact sheet để loại ảnh banner/placeholder |
| Accessibility | Tên nút không chứa ký tự font icon; kiểm tra contrast các cặp màu chữ sử dụng đạt ít nhất 5,18:1; viền input 3,33:1 |

Smoke test dùng bản web export với API thật. Các bước giả lập lỗi chỉ áp dụng trong trình duyệt kiểm thử. Không tạo/xác nhận/thanh toán đơn trong lần smoke UI này; các nghiệp vụ ghi dữ liệu được kiểm tra bằng integration test trên database tạm.

Chưa xác minh camera, bàn phím và screen reader trên thiết bị Android/iOS thật; chưa build/cài APK. Ảnh từ website bên ngoài có thể thay đổi hoặc chặn hotlink về sau; giao diện đã có trạng thái thay thế. Ảnh là minh họa dòng sản phẩm, có thể khác màu/cấu hình SKU.


Kiểm tra bổ sung sau khi khởi động lại Expo bằng `--clear`: các route `/home`, `/products`, `/orders` render trên Metro dev, không có lỗi JavaScript; API `/health/ready` trả `ready`, container database `laptop-staff-db-1` healthy.

## Kết quả backend trước đợt cải tiến UI (lưu lịch sử)

Phạm vi: integration test API (`tests/LaptopStaff.Api.Tests`) chạy với PostgreSQL 18 thật (mỗi lần chạy tạo database
tạm, migrate, seed demo rồi xóa). Chưa bao gồm kiểm thử UI mobile, build APK hay máy thật (phần của Thắng/Bảo).

Môi trường: .NET SDK 10.0.401, PostgreSQL 18 (Docker), Linux. Lệnh: `dotnet test LaptopStaff.slnx`.
Kết quả: **32/32 đạt** (25 P0 + 7 F16/F17), chạy 3 lần liên tiếp không lỗi (gồm các test đồng thời), ~6 giây/lần.
Build Release 0 warning. Migration nâng cấp `DiscountApprovalsAndNotifications` đã chạy trên database có dữ liệu cũ:
20/20 đơn được điền `subtotal_vnd = total_vnd`.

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
| F16-01     | Duyệt đúng mức, áp dụng một lần khi xác nhận                                       | Xin giảm 1.000.000/20.000.000 → PENDING; quản lý thấy trong danh sách chờ, duyệt → APPROVED; nháp chưa đổi tổng; confirm → subtotal 20tr, discount 1tr, total 19tr, APPLIED; trả 20tr → 422, trả 19tr → PAID; phiếu ghi giảm giá; duyệt lại → 409 | Đạt |
| F16-02     | Sửa nội dung làm hết hiệu lực duyệt                                                | Sửa số lượng sau khi duyệt → INVALIDATED; confirm theo giá đầy đủ 4.000.000                       | Đạt |
| F16-03     | Duyệt phải ràng buộc đơn/mức giảm/version                                         | Sai mức giảm hoặc version → 409 `APPROVAL_MISMATCH`; sửa nháp khi đang chờ → yêu cầu INVALIDATED; version đơn đổi ngoài luồng → 409 `APPROVAL_STALE` và lưu INVALIDATED | Đạt |
| F16-04     | Quy tắc và quyền                                                                   | >30% hoặc thiếu lý do → 422; B xin cho đơn A → 404; version cũ → 409; staff duyệt → 403; quản lý tự duyệt → 403; từ chối thiếu ghi chú → 422; đơn đã xác nhận → 409 | Đạt |
| F16-05     | Thay yêu cầu, confirm sớm, đổi giá                                                 | Yêu cầu mới → yêu cầu cũ CANCELLED; confirm khi còn chờ → không giảm, INVALIDATED; đổi giá sau duyệt → 409 `PRICE_CHANGED`, bản duyệt INVALIDATED | Đạt |
| F16-06     | Duyệt và sửa đơn đồng thời                                                         | 6 vòng chạy song song: không vòng nào áp giảm giá cho nội dung đã đổi                              | Đạt |
| F17-01     | Thông báo giao đơn/kết quả duyệt                                                   | Quản lý nhận `APPROVAL_REQUESTED`; người xin nhận `APPROVAL_APPROVED` kèm `orderId`; B không đánh dấu được thông báo của A (404); đã đọc biến khỏi `unreadOnly`; giao đơn → B nhận `ORDER_ASSIGNED` và mở được đơn; gỡ giao → `ORDER_UNASSIGNED`; `read-all` → `unreadCount = 0` | Đạt |
| CONSISTENCY| Seed nhất quán payment/reservation/stock                                           | Sau seed và toàn bộ test: `/admin/stock/reconciliation` `consistent = true`; ≥ 20 đơn đủ 4 trạng thái | Đạt |

## Smoke test thủ công (API chạy thật, 03/12/2026)

`db reset` → seed 20 sản phẩm, 10 khách, 20 đơn. Chạy luồng bằng HTTP: login A/B, tìm sản phẩm, B xem đơn A → 404,
A giữ MacBook (tồn 1) → B xác nhận → 409 `OUT_OF_STOCK`, thanh toán tiền mặt, giao sai serial → 422 `WRONG_SKU`,
giao đúng → `COMPLETED`, phiếu, tra bảo hành A thấy/B 404, đối soát tồn khớp, logout → token 401.
Lỗi tìm thấy và đã sửa: `/me/sales-summary` trả 500 do truyền mốc thời gian UTC+7 vào PostgreSQL (`timestamptz` chỉ
nhận UTC) → đổi sang UTC.

## Giới hạn hiện tại

Xem phạm vi và giới hạn của đợt kiểm tra UX/UI ở đầu tài liệu. F16/F17 đã có màn hình mobile; F17 vẫn dùng polling. CI chưa được xác minh trên GitHub.
