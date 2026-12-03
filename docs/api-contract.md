# API contract v0.1 — Laptop Staff API

Chi tiết schema: `GET /openapi/v1.json` (Development). Tài liệu này ghi quy ước và các quyết định đã chốt.
Request mẫu: `server/LaptopStaff.Api/LaptopStaff.Api.http`.

## Quy ước chung

- JSON camelCase; enum `UPPER_SNAKE` (`PENDING_VERIFICATION`, `BANK_TRANSFER`); tiền là số nguyên VND; thời gian ISO-8601.
- Mọi endpoint (trừ `/health*`, `/auth/login`, `/auth/refresh`, `/auth/logout`) cần `Authorization: Bearer <accessToken>`.
- Danh sách trả `{ items, page, pageSize, total }` (`page` từ 1, `pageSize` tối đa 100).
- Lỗi: `{ code, message, traceId, fieldErrors?, details? }`. `fieldErrors` được nhân bản thêm ở `errors` cho mobile hiện tại.
  Không bao giờ trả stack trace.

| HTTP | Khi nào                                               | `code` thường gặp                                                                    |
| ---- | ----------------------------------------------------- | ------------------------------------------------------------------------------------ |
| 400  | Thiếu header/JSON hỏng                                 | `IDEMPOTENCY_KEY_REQUIRED`, `BAD_REQUEST`                                            |
| 401  | Chưa đăng nhập, token hết hạn/bị thu hồi               | `UNAUTHORIZED`, `TOKEN_EXPIRED`, `INVALID_CREDENTIALS`, `REFRESH_TOKEN_REUSED`       |
| 403  | Đủ đăng nhập nhưng không đủ vai trò / tài khoản khóa   | `FORBIDDEN`, `ACCOUNT_LOCKED`, `ACCOUNT_DISABLED`                                    |
| 404  | Không có hoặc ngoài phạm vi quyền                      | `NOT_FOUND`                                                                          |
| 409  | Xung đột version/tồn/trạng thái                        | `VERSION_CONFLICT`, `PRICE_CHANGED`, `OUT_OF_STOCK`, `INVALID_STATE`, `ORDER_HAS_PAYMENT`, `PAYMENT_EXISTS`, `NOT_PAID`, `CUSTOMER_EXISTS` |
| 422  | Dữ liệu sai                                            | `VALIDATION_FAILED`, `EMPTY_ORDER`, `AMOUNT_MISMATCH`, `SERIAL_INVALID`, `IDEMPOTENCY_KEY_REUSED` |

## Endpoint

| Nhóm        | Endpoint                                                                 | Ghi chú                                                                 |
| ----------- | ------------------------------------------------------------------------ | ----------------------------------------------------------------------- |
| Auth        | `POST /auth/login` `{username,password}`                                 | → `{accessToken, refreshToken, expiresIn, tokenType, user}`. Sai 5 lần → khóa 15 phút. |
|             | `POST /auth/refresh` `{refreshToken}`                                    | Xoay vòng: trả cặp token mới, token cũ hết hiệu lực.                    |
|             | `POST /auth/logout` `{refreshToken?}`                                    | Có token: thu hồi phiên đó. Không có: thu hồi mọi phiên của người đang đăng nhập (access token cũng hết hiệu lực). |
| Cá nhân     | `GET /me`, `POST /me/change-password` `{currentPassword,newPassword}`    | Đổi mật khẩu thu hồi mọi phiên cũ, trả cặp token mới.                   |
|             | `GET /me/sales-summary?from=YYYY-MM-DD&to=YYYY-MM-DD`                    | Mặc định tháng hiện tại (UTC+7). `ordersCompleted`, `revenueVnd`, `itemsSold`, `confirmedOpen`, `drafts`, `cancelled`. |
| Sản phẩm    | `GET /categories`                                                        |                                                                         |
|             | `GET /products?search&category&brand&minPrice&maxPrice&inStock&page&pageSize` | `salePriceVnd`/`listPriceVnd` = giá SKU thấp nhất; `available` = tổng khả dụng; `skus[]` có `priceVnd`, `available`, `specs`, `serialTracked`. |
|             | `GET /products/{id}`, `GET /skus/{id}/availability`, `GET /skus/lookup?code=` | `lookup` nhận mã SKU hoặc barcode (quét mã).                            |
| Khách       | `GET /customers/lookup?phone=`                                           | Đủ số hoặc ≥ 4 số đầu, tối đa 10 kết quả. Nhận cả `+84…`.               |
|             | `POST /customers` `{fullName,phone,email?}`, `GET /customers/{id}`, `GET /customers/{id}/orders` | Trùng số → 409 `CUSTOMER_EXISTS` kèm khách hiện có trong `details`.     |
| Đơn         | `GET /orders?status&paymentStatus&search&customerId&page&pageSize`, `GET /orders/{id}` |                                                                         |
|             | `POST /orders` `{customerId?, items:[{skuId,quantity}]}`                 | 201, `DRAFT`. 1–50 dòng, số lượng 1–99, không lặp SKU.                  |
|             | `PATCH /orders/{id}` `{customerId?, items, version}`                     | Chỉ khi `DRAFT`.                                                        |
| Nghiệp vụ   | `POST /orders/{id}/confirm` `{version, acceptedTotalVnd?}` + `Idempotency-Key` |                                                                         |
|             | `POST /orders/{id}/cancel` `{version, reason}`                           | Lý do 3–500 ký tự.                                                      |
|             | `POST /orders/{id}/payments` `{version, method, amountVnd?}` + key       | `amountVnd` nếu gửi phải đúng tổng đơn.                                 |
|             | `POST /orders/{id}/payments/verify` `{version, approved, reason?}` + key | Từ chối bắt buộc lý do.                                                 |
|             | `POST /orders/{id}/fulfill` `{version, lines:[{skuId, serials[]}]}` + key | Dòng không quản lý serial có thể bỏ qua. Serial không phân biệt hoa/thường. |
| Phiếu/BH    | `GET /orders/{id}/receipt`                                               | Chỉ khi `COMPLETED`; số điện thoại khách được che.                      |
|             | `GET /warranties/lookup?serial=`                                         | Chỉ serial trong đơn được phép xem; còn lại 404.                        |
| Quản trị    | `GET /admin/users`, `POST /admin/users/{id}/lock` `{reason}`, `/unlock`, `/reset-password` `{newPassword}` | MANAGER/ADMIN. Khóa/đặt lại mật khẩu thu hồi phiên ngay. |
|             | `GET /admin/orders/stale?olderThanHours=24`, `POST /admin/orders/{id}/assign` `{staffId, version}` | Giao đơn chỉ đổi `assignedToId`.                                        |
|             | `GET /admin/stock/reconciliation?onlyMismatches=true`, `GET /admin/audit` |                                                                         |
| Giảm giá (F16) | `GET /orders/{id}/approval-requests`, `POST /orders/{id}/approval-requests` `{version, discountVnd, reason}` | Chỉ đơn nháp; tối đa 30% tổng; yêu cầu mới thay yêu cầu cũ. |
|             | `POST /orders/{id}/approval-requests/{requestId}/cancel`                 | Rút yêu cầu chưa áp dụng.                                               |
|             | `GET /admin/approval-requests?status=PENDING`, `POST /admin/approval-requests/{id}/approve` `{orderVersion, discountVnd, note?}`, `/reject` `{note}` | MANAGER/ADMIN, không tự duyệt yêu cầu của mình. |
| Thông báo (F17) | `GET /me/notifications?unreadOnly&after&page&pageSize`, `POST /me/notifications/{id}/read`, `POST /me/notifications/read-all` | Polling, không push. Trả `unreadCount` và `serverTime`. |

## Ảnh và cấu hình sản phẩm (response)

`GET /products` và `GET /products/{id}` trả thêm `imageUrl`, `imageAlt`, `imageSourceUrl`
(có thể null). URL ảnh và trang nguồn độc lập; client không dùng URL trang nguồn làm ảnh.
Ảnh minh họa dòng sản phẩm, không đại diện chính xác cho mọi cấu hình/màu của SKU.
Client dùng `expo-image`, placeholder khi URL thiếu hoặc tải thất bại; không chặn nghiệp vụ vì lỗi ảnh.

`skus[]` gồm `priceVnd`, `available`, `warrantyMonths`, `warrantyPolicy`, `serialTracked`, `specs`.
Giá hiển thị sau khi chọn cấu hình phải lấy từ `sku.priceVnd`; `salePriceVnd` của sản phẩm là giá thấp nhất.
Danh sách mobile dùng bộ lọc server `search`, `category`, `inStock`, phân trang 20 mục và nút tải thêm.

## Đơn hàng (response)

`Order`: `id`, `code`, `version`, `status`, `paymentStatus`, `customerId` (null = khách lẻ), `customerName`, `customerPhone`,
`subtotalVnd` (tổng theo giá), `discountVnd` (giảm đã áp dụng), `totalVnd` (= subtotal − discount, số phải trả),
`approval` (yêu cầu giảm giá gần nhất: `id`, `status`, `orderVersion`, `discountVnd`, `proposedTotalVnd`, `reviewNote`, `closeReason`, hoặc null),
`items[]` (`id`, `skuId`, `skuCode`, `skuName`, `productName`, `quantity`, `unitPriceVnd`, `lineTotalVnd`, `serialTracked`,
`warrantyMonths`, `serials[]`), `totalVnd`, `createdById`, `salesStaffId`, `assignedToId`, `createdAt`, `updatedAt`,
`confirmedAt`, `completedAt`, `cancelledAt`, `cancelReason`, `payments[]` (`method`, `status`, `amountVnd`, `verifiedById`,
`verifiedAt`, `rejectReason`, `manualConfirmation: true`).

## Quyết định đã chốt (các điểm mở trong `order-mobile-contract.md`)

1. **Đổi giá khi xác nhận.** Server lấy lại giá. Nếu giá khác giá đã lưu trong nháp và `acceptedTotalVnd` khác tổng mới,
   server **lưu giá mới vào nháp** (tăng `version`) rồi trả `409 PRICE_CHANGED` với
   `details: { previousTotalVnd, newTotalVnd, version }`. App tải lại `GET /orders/{id}` (tổng mới), người dùng xem lại rồi
   gọi confirm với `acceptedTotalVnd = totalVnd` mới và key mới. Gửi `acceptedTotalVnd` sai với tổng hiện tại cũng nhận 409.
2. **Chuyển khoản.** `BANK_TRANSFER` tạo payment `PENDING`; nhân viên có quyền xem đơn xác minh thủ công qua
   `payments/verify`. Lưu người xác minh, thời gian; từ chối lưu lý do và đơn về `UNPAID` để chọn lại phương thức.
   QR/ảnh không tự chuyển `PAID`.
3. **Idempotency.** Bắt buộc `Idempotency-Key` (8–200 ký tự) cho confirm, payments, payments/verify, fulfill.
   Key gắn với (người dùng, thao tác, đơn). Gửi lại cùng key + cùng nội dung → trả lại đúng response đã lưu (kể cả khi
   `version` trong request đã cũ). Cùng key, nội dung khác → `422 IDEMPOTENCY_KEY_REUSED`. Lỗi nghiệp vụ không được lưu,
   nên sau khi sửa dữ liệu có thể thử lại. Nhấn hai lần đồng thời cùng key chỉ tạo một kết quả.
4. **Version.** Mọi thao tác ghi trên đơn cần `version` hiện tại; lệch → `409 VERSION_CONFLICT` với `details.currentVersion`.
5. **Hủy.** Không hủy đơn `PENDING_VERIFICATION`/`PAID`/`COMPLETED`. Không xóa cứng đơn.

## F16 — Duyệt giảm giá (bản giản lược theo plan)

1. Nhân viên lưu nháp, gửi `POST /orders/{id}/approval-requests` với `version` đơn đang xem, `discountVnd` (1 đến 30% tổng)
   và lý do. Yêu cầu ghi lại `orderVersion` và `subtotalVnd` lúc gửi. Mỗi đơn chỉ có một yêu cầu mở (PENDING/APPROVED);
   gửi yêu cầu mới thì yêu cầu cũ chuyển `CANCELLED`. Quản lý trong cửa hàng nhận thông báo.
2. Quản lý duyệt bằng cách gửi lại đúng `orderVersion` và `discountVnd` đã xem (sai → `409 APPROVAL_MISMATCH`).
   Nếu đơn đã đổi (version/tổng) → yêu cầu `INVALIDATED`, trả `409 APPROVAL_STALE`. Không ai tự duyệt yêu cầu của mình.
   Từ chối bắt buộc ghi chú. Người gửi nhận thông báo kết quả.
3. Giảm giá chỉ áp dụng **một lần khi confirm**, nếu bản duyệt khớp đúng version và tổng của đơn lúc đó:
   `discountVnd` được ghi vào đơn, `totalVnd` giảm tương ứng, yêu cầu chuyển `APPLIED`. Thanh toán phải bằng `totalVnd` mới.
4. Sửa nháp, hủy, giao lại đơn, giá thay đổi lúc confirm, hoặc confirm khi còn chờ duyệt → yêu cầu mở chuyển
   `INVALIDATED` và đơn được xác nhận theo giá đầy đủ.
5. `acceptedTotalVnd` khi confirm có thể là tổng theo giá hoặc tổng sau giảm mà nhân viên đã thấy.

Trạng thái: `PENDING → APPROVED → APPLIED`; `PENDING → REJECTED`; `PENDING/APPROVED → CANCELLED | INVALIDATED`.
Mọi bước có audit (`entityType = approval`).

## F17 — Hộp thông báo nội bộ

Loại: `APPROVAL_REQUESTED` (gửi quản lý), `APPROVAL_APPROVED`/`APPROVAL_REJECTED` (gửi người xin),
`ORDER_ASSIGNED` (người được giao), `ORDER_UNASSIGNED` (người bị gỡ). Thông báo được ghi cùng transaction với thay đổi
nghiệp vụ và chỉ gửi cho người đã có quyền xem đơn. App polling `GET /me/notifications?after=<serverTime lần trước>`
(ví dụ 30–60 giây khi mở app); mở `orderId` vẫn đi qua kiểm tra quyền thường. Chưa có push notification.

## Phiên đăng nhập

Access token JWT HS256 15 phút (`sub`, `store`, `role`, `sstamp`); refresh token ngẫu nhiên 7 ngày, lưu hash.
Mỗi request kiểm tra tài khoản còn hoạt động và `security_stamp`, nên khóa tài khoản/đổi mật khẩu/đăng xuất toàn bộ có
hiệu lực ngay. Refresh token đã xoay mà bị dùng lại sau 30 giây ân hạn → thu hồi cả chuỗi phiên (`REFRESH_TOKEN_REUSED`).

**Lưu ý cho mobile:** sau mỗi lần refresh phải dùng `refreshToken` mới cho lần refresh tiếp theo.

## Tài khoản demo

Do `db reset`/`db seed` tạo, chỉ dữ liệu giả: `staff.a`, `staff.b` (STAFF), `manager` (MANAGER).
Mật khẩu mặc định `Demo@12345`, đổi bằng cấu hình `Seed:DemoPassword` trước khi seed.
