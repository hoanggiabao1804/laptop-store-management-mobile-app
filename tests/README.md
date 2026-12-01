# Kiểm thử

Khởi tạo: lint, typecheck, Expo Doctor, Android JS export và build API.
Chưa có test nghiệp vụ vì chưa triển khai nghiệp vụ.

Ưu tiên integration tests PostgreSQL thật cho quyền, tồn kho, payment/cancel, idempotency và serial.

Luồng mobile tuần 1 hiện chỉ được kiểm tra bằng typecheck, lint và Android bundle. Chưa thể
ghi kết quả nghiệm thu ORDER/STOCK/PAY/SERIAL/RETRY trước khi API thật được triển khai.
