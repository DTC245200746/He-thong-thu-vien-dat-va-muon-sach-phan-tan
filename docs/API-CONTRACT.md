# Hợp đồng API

Health check, tra cứu sách và luồng đặt mượn bất đồng bộ đã được triển khai. API tiếp nhận yêu cầu, lưu `Pending`, sau đó gửi message RabbitMQ để Worker kiểm tra tồn kho và chốt trạng thái.

| Method | Path | Mục đích | Kết quả chính |
|---|---|---|---|
| `GET` | `/health` | Kiểm tra API còn hoạt động | `200` và trạng thái `Healthy` |
| `GET` | `/books` | Tra cứu danh sách sách | `200` và danh sách, gồm số bản khả dụng |
| `GET` | `/books/{id}` | Xem chi tiết sách | `200`, hoặc `404` |
| `POST` | `/reservations` | Gửi yêu cầu giữ sách vào RabbitMQ | `202` với ID và trạng thái `Pending` |
| `GET` | `/reservations/{id}` | Tra cứu kết quả xử lý | `200`, hoặc `404` |
| `GET` | `/users/{userId}/reservations` | Xem yêu cầu của người dùng | `200` và danh sách yêu cầu |

`POST /reservations` nhận `CreateReservationRequest` gồm `userId` và `bookId`. Phản hồi ban đầu không đồng nghĩa sách đã được giữ; client tra cứu trạng thái sau. Các trạng thái thống nhất: `Pending`, `Reserved`, `Rejected`, `Borrowed`, `Returned`.

RabbitMQ dùng durable queue `reservation.requested`; message được publish persistent và chờ publisher confirm. Message không hợp lệ được chuyển đến `reservation.dead-letter`. Worker xác nhận message sau khi hoàn tất transaction database; lỗi xử lý sẽ được đưa lại vào queue. Việc trừ số bản sách dùng cập nhật có điều kiện trong transaction để không thể giảm tồn kho dưới 0 hoặc xử lý lại cùng reservation hai lần.
