# ERD, quyền dữ liệu và trạng thái — backend v0.1

Nguồn sự thật là `server/LaptopStaff.Api/Data/` (entity + `StoreDbContext`) và các migration trong `Data/Migrations`.
Tên bảng/cột dạng `snake_case`; enum lưu chuỗi `UPPER_SNAKE` giống JSON.

## Sơ đồ quan hệ

```mermaid
erDiagram
    stores ||--o{ staff_users : "có"
    stores ||--o{ stock_levels : "tồn theo cửa hàng"
    stores ||--o{ serial_units : "thiết bị trong kho"
    stores ||--o{ orders : "bán tại"
    staff_users ||--o{ refresh_tokens : "phiên"
    categories ||--o{ products : "nhóm"
    products ||--|{ skus : "biến thể"
    skus ||--o{ stock_levels : ""
    skus ||--o{ serial_units : ""
    customers ||--o{ orders : "mua (null = khách lẻ)"
    staff_users ||--o{ orders : "created_by / sales_staff / assigned_to"
    orders ||--|{ order_lines : "dòng hàng (snapshot)"
    order_lines ||--o{ order_line_serials : "serial đã giao"
    serial_units ||--o| order_line_serials : "tối đa 1 dòng giao"
    orders ||--o{ payments : "thanh toán"
    staff_users ||--o{ idempotency_records : "key theo user/thao tác"
    orders ||--o{ discount_approval_requests : "xin giảm giá (F16)"
    staff_users ||--o{ notifications : "hộp thông báo (F17)"
```

| Bảng                  | Ghi chú chính                                                                                                   |
| --------------------- | --------------------------------------------------------------------------------------------------------------- |
| `stores`              | Một cửa hàng trong đợt này; mọi truy vấn vẫn lọc theo `store_id` lấy từ token.                                  |
| `staff_users`         | `role` STAFF/MANAGER/ADMIN, `is_active`, `failed_login_count`, `lockout_end`, `security_stamp`, hash mật khẩu.  |
| `refresh_tokens`      | Chỉ lưu SHA-256 của token; `family_id` để thu hồi cả chuỗi khi phát hiện dùng lại.                              |
| `products` / `skus`   | SKU quyết định giá (`price_vnd`), cấu hình (`specs` jsonb), bảo hành, `serial_tracked`. `cost_vnd` chỉ nội bộ.   |
| `stock_levels`        | Khóa (store, sku). `CHECK on_hand >= 0`, `CHECK 0 <= reserved <= on_hand`. Khả dụng = `on_hand - reserved`.    |
| `serial_units`        | `serial` duy nhất toàn hệ thống; `status` IN_STOCK/SOLD.                                                       |
| `customers`           | `phone` duy nhất (chuẩn hóa 0xxxxxxxxx). Chưa có sửa/xóa/xuất danh sách.                                       |
| `orders`              | `subtotal_vnd`, `discount_vnd`, `total_vnd` với `CHECK total = subtotal − discount`, `applied_approval_id`; `number` từ sequence (mã `DH001001`), `version` cho optimistic concurrency, `created_by_id`, `sales_staff_id`, `assigned_to_id` tách riêng. |
| `order_lines`         | Snapshot tên, mã SKU, giá, bảo hành tại thời điểm xác nhận. `CHECK line_total = unit_price * quantity`.         |
| `order_line_serials`  | `UNIQUE(serial_unit_id)`: mỗi thiết bị chỉ thuộc một dòng bàn giao.                                             |
| `payments`            | Index duy nhất có điều kiện: tối đa một payment `SUCCEEDED` mỗi đơn (thanh toán đủ một lần).                    |
| `idempotency_records` | `UNIQUE(user_id, operation, key)`, lưu hash payload và response; ghi cùng transaction nghiệp vụ.               |
| `discount_approval_requests` | Gắn `order_version` + `subtotal_vnd` lúc gửi; `CHECK 0 < discount < subtotal`; tối đa một yêu cầu PENDING/APPROVED mỗi đơn (index duy nhất có điều kiện). |
| `notifications`       | Theo người nhận; `read_at` null = chưa đọc; liên kết đơn/yêu cầu.                                               |
| `audit_logs`          | actor, thời gian server, đối tượng, hành động, lý do, dữ liệu phụ (jsonb). Không chứa token/mật khẩu.          |

Tiền là `bigint` VND (số nguyên), không dùng số thực.

### Ảnh danh mục — ProductDemoImages

`products` có ba cột nullable: `image_url varchar(2048)` (URL ảnh HTTPS),
`image_alt varchar(300)` (mô tả ảnh), `image_source_url varchar(2048)` (trang nguồn tham khảo).
Một ảnh đại diện thuộc cấp sản phẩm; các SKU dùng chung ảnh dòng sản phẩm và có cấu hình riêng.
Không lưu binary, đường dẫn file local hoặc ảnh trên dòng đơn hàng. Phiếu bán hàng vẫn dùng snapshot nghiệp vụ.
`CatalogImageSeeder` đọc manifest được nhúng trong assembly, chỉ bổ sung khi `image_url IS NULL`
và mã SKU khớp catalog demo. Không gọi mạng trong quá trình seed.

## Quyền dữ liệu (kiểm tra ở API)

- Danh tính chỉ lấy từ access token: `sub`, `store`, `role`, `sstamp`. Server bỏ qua `createdBy`, `role`, `storeId`, giá do client gửi.
- Staff thấy đơn khi `store_id` trùng và (`created_by_id = mình` hoặc `assigned_to_id = mình`). Manager/Admin thấy toàn cửa hàng.
  Quy tắc này dùng chung (`OrderAccess`) cho danh sách, chi tiết, tìm kiếm, phiếu, lịch sử khách, tra bảo hành; lọc trước khi phân trang/đếm.
- Đơn ngoài phạm vi trả 404 (không phân biệt "không tồn tại" và "không được xem").
- Tổng quan bán hàng chỉ tính đơn có `sales_staff_id = mình`. Giao đơn không đổi người được ghi nhận doanh số.
- `/me` chỉ trả hồ sơ của chính mình; không có API danh sách/hồ sơ đồng nghiệp cho staff. `/admin/*` yêu cầu MANAGER/ADMIN.
- Response sản phẩm không có giá nhập, lợi nhuận hay lương.

## Trạng thái đơn và thanh toán

```mermaid
stateDiagram-v2
    [*] --> DRAFT: POST /orders
    DRAFT --> DRAFT: PATCH (đổi khách/dòng)
    DRAFT --> CONFIRMED: confirm (giá server + giữ hàng)
    DRAFT --> CANCELLED: cancel (lý do)
    CONFIRMED --> CANCELLED: cancel khi UNPAID (trả reserved)
    CONFIRMED --> COMPLETED: fulfill khi PAID (đủ serial)
```

Thanh toán (chỉ khi `CONFIRMED`): tiền mặt `UNPAID → PAID`; chuyển khoản `UNPAID → PENDING_VERIFICATION → PAID`
hoặc về `UNPAID` kèm lý do khi từ chối. Đơn `PENDING_VERIFICATION`/`PAID` không hủy được (chưa có hoàn tiền).

## Tồn kho và serial

| Sự kiện               | on_hand | reserved | Cơ chế                                                                 |
| --------------------- | ------- | -------- | ---------------------------------------------------------------------- |
| Lưu nháp              | —       | —        | Không giữ hàng, không cố định giá.                                     |
| Xác nhận              | —       | +qty     | `UPDATE … WHERE on_hand - reserved >= qty`; thiếu một dòng → rollback. |
| Hủy đơn đã xác nhận   | —       | −qty     | Trong cùng transaction với khóa đơn; chỉ một lần.                      |
| Bàn giao              | −qty    | −qty     | Khóa serial `FOR UPDATE`, kiểm tra đúng SKU/cửa hàng/IN_STOCK.         |

Mọi thao tác đổi trạng thái khóa dòng đơn (`SELECT … FOR UPDATE`) trước, nên thanh toán/hủy/bàn giao chạy đồng thời
trên cùng một đơn được tuần tự hóa. `GET /admin/stock/reconciliation` đối soát `reserved` với tổng đơn CONFIRMED và
`on_hand` với số serial IN_STOCK.
