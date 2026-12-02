# Hợp đồng API cho luồng bán hàng mobile tuần 1

Đây là contract cần chốt trước khi tích hợp. Mã mobile hiện gọi các endpoint này;
backend hiện chỉ có health checks nên chưa có luồng thật được nghiệm thu.

## Dữ liệu

- `GET /orders` trả `{ "items": [Order] }`, đã lọc quyền trước khi phân trang.
- `GET /orders/{id}` trả `Order`; ngoài phạm vi quyền trả 404.
- `Order`: `id`, `version`, `status` (`DRAFT|CONFIRMED|COMPLETED|CANCELLED`),
  `paymentStatus` (`UNPAID|PENDING_VERIFICATION|PAID`), `customerId`, `customerName`,
  `items`, `totalVnd`, `createdAt`.
- `items[]`: `skuId`, `skuCode`, `productName`, `quantity`, `unitPriceVnd`, `serialTracked`, `serials?`.
- Tiền VND là số nguyên an toàn. Server tự lấy giá, người tạo và cửa hàng từ danh tính.

## Ghi dữ liệu

| Thao tác                            | Request mobile                                         | Response                   |
| ----------------------------------- | ------------------------------------------------------ | -------------------------- | ------------------------------------- |
| `POST /orders`                      | `{customerId, items:[{skuId,quantity}]}`               | `Order` ở `DRAFT`          |
| `PATCH /orders/{id}`                | `{customerId, items, version}`                         | `Order` cập nhật           |
| `POST /orders/{id}/confirm`         | `Idempotency-Key`; `{version,acceptedTotalVnd?}`       | `Order` ở `CONFIRMED`      |
| `POST /orders/{id}/cancel`          | `{version,reason}`                                     | `Order` ở `CANCELLED`      |
| `POST /orders/{id}/payments`        | `Idempotency-Key`; `{version,method:CASH               | BANK_TRANSFER}`            | `Order` với trạng thái thanh toán mới |
| `POST /orders/{id}/payments/verify` | `Idempotency-Key`; `{version,approved,reason}`         | `Order` ở PAID hoặc UNPAID |
| `POST /orders/{id}/fulfill`         | `Idempotency-Key`; `{version,lines:[{skuId,serials}]}` | `Order` ở `COMPLETED`      |

`confirm` phải so lại giá và tồn; khi giá thay đổi trả 409 cùng tổng mới trong response đơn
hoặc cho phép `GET /orders/{id}` trả tổng mới để app yêu cầu xác nhận lại. Cần quyết định rõ
cách phản hồi này trước khi tích hợp. Trên mobile, lỗi 409 dẫn tới tải lại đơn và xác nhận lại.

Tiền mặt chỉ được chuyển PAID khi nhân viên xác nhận đã nhận đủ tiền. Chuyển khoản trả
PENDING_VERIFICATION; mobile dùng endpoint `payments/verify` để nhân viên có quyền xác minh thủ công.
Backend phải kiểm tra quyền, số tiền và ghi người xác minh, thời gian cùng lý do từ chối.
Không tự chuyển PAID dựa trên QR hoặc ảnh.

Mọi thao tác dùng `version`; xung đột trả 409. Idempotency key được lưu trên thiết bị theo
user, đơn và thao tác để retry cùng payload sau timeout. Trước retry, nhân viên tải lại đơn.
Server phải lưu key cùng transaction và từ chối key trùng với payload khác.

Nháp không giữ hàng; xác nhận giữ toàn bộ hoặc rollback. Hủy chỉ khi chưa thanh toán/chưa giao.
Bàn giao chỉ khi PAID và đủ serial đúng SKU; server bảo vệ transaction, stock và unique serial.

## Điểm cần tích hợp

- [x] Backend, migration, seed và integration test nghiệp vụ đã có trong repo (`server/`, `tests/`).
- [x] Schema 409 đổi giá: `code = PRICE_CHANGED`, `details.newTotalVnd`; server lưu giá mới vào nháp nên `GET /orders/{id}` trả tổng mới. Xem [api-contract.md](api-contract.md#quyết-định-đã-chốt-các-điểm-mở-trong-order-mobile-contractmd).
- [x] Xác minh chuyển khoản thủ công: `payments/verify`; từ chối cần `reason`, đơn về `UNPAID`.
- [ ] Chạy luồng trên điện thoại thật với API/PostgreSQL thật; lưu evidence và actual results.
