# Hướng dẫn demo

1. Bật Docker Desktop, chạy `docker compose up --build -d` tại thư mục gốc. Kiểm tra `docker compose ps` và mở `http://localhost:5156/`.
2. Mở `http://localhost:5156/health/ready`. Kết quả mong đợi là `Healthy`, `database: true`, `rabbitmq: true`.
3. Tìm sách **Clean Code** trong giao diện, xem số bản và gửi yêu cầu bằng người dùng mẫu **Demo Reader**. Theo dõi `Pending` chuyển sang `Reserved` hoặc `Rejected` nếu hết sách.
4. Sao chép ID yêu cầu. Dùng PowerShell bên dưới để ghi nhận giao và trả sách. Thay giá trị `$id` bằng ID vừa tạo.

```powershell
$baseUrl = 'http://localhost:5156'
$id = '<reservationId>'
Invoke-RestMethod "$baseUrl/reservations/$id"
Invoke-RestMethod -Method Post "$baseUrl/reservations/$id/borrow"
Invoke-RestMethod -Method Post "$baseUrl/reservations/$id/return"
Invoke-RestMethod "$baseUrl/books/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"
```

Chỉ gọi borrow khi yêu cầu đã `Reserved`. Sau khi trả, trạng thái là `Returned` và số bản tăng một. Gọi return lần nữa sẽ nhận `409 Conflict`.

5. Xem log bằng `docker compose logs api worker`. Dùng `X-Correlation-ID` trong phản hồi để đối chiếu log. Mở `http://localhost:15672` để xem queue RabbitMQ.
6. Chạy `pwsh -NoProfile -File ./scripts/verify-integration.ps1` để kiểm tra tự động trên một môi trường dữ liệu riêng. Script cần PowerShell 7 và Docker Compose hỗ trợ `!reset`, `!override`.

## Nội dung trình bày

Giải thích sơ đồ trong `ARCHITECTURE.md`, vai trò API, hàng đợi và Worker. Minh họa cách khóa bản ghi và transaction ngăn giữ hoặc hoàn sách lặp. Chụp màn hình giao diện, trạng thái yêu cầu và log Worker làm minh chứng.
