# Laptop Staff Mobile

Xem [README gốc](../README.md) để cấu hình và chạy app.

## Phần mobile đã triển khai

- Shell Expo Router với tabs Trang chủ, Sản phẩm, Khách hàng và Cá nhân.
- Đăng nhập bằng API, lưu access/refresh token trong SecureStore và refresh phiên.
- Hồ sơ cá nhân, đổi mật khẩu, đăng xuất và xóa cache phiên.
- Tra cứu/lọc sản phẩm, chi tiết SKU, tồn khả dụng và bảo hành.
- Tra cứu/tạo khách hàng theo số điện thoại.
- Quét barcode/QR bằng camera và nhập mã SKU/serial thủ công.
- So sánh hai sản phẩm và tra cứu bảo hành bằng serial.
- Hiển thị loading, empty, API error và timeout, với retry ở danh mục.

## Luồng bán hàng mobile tuần 1

- Chọn SKU vào giỏ, chỉnh số lượng, chọn khách hoặc khách lẻ.
- Lưu nháp qua API, giữ nội dung giỏ khi lỗi mạng, mở lại nháp từ danh sách đơn.
- Danh sách/chi tiết đơn, xác nhận với tổng do server tính và xử lý xung đột 409.
- Thanh toán tiền mặt hoặc chuyển khoản có bước xác minh thủ công; hủy đơn chưa thanh toán có lý do.
- Nhập đủ serial và xác nhận bàn giao khi đơn đã thanh toán.
- Giữ idempotency key trong SecureStore qua lần mở lại app; xóa giỏ khi đăng xuất.

Backend đã có các endpoint tương ứng. Mobile có phiếu bán hàng nội bộ, yêu cầu giảm giá cho
đơn nháp, màn hình duyệt tối thiểu cho quản lý và hộp thông báo tải lại mỗi 30 giây.
Chưa có kết quả nghiệm thu trên điện thoại thật hoặc APK.
