# Hợp đồng API dự kiến

Tra cứu sách và health check được triển khai ở tuần 2. Các endpoint đặt mượn sẽ được triển khai ở tuần 3–4.

| Method | Path | Mục đích | Kết quả chính |
|---|---|---|---|
| `GET` | `/health` | Kiểm tra API còn hoạt động | `200` và trạng thái `Healthy` |
| `GET` | `/books` | Tra cứu danh sách sách | `200` và danh sách, gồm số bản khả dụng |
| `GET` | `/books/{id}` | Xem chi tiết sách | `200`, hoặc `404` |
| `POST` | `/reservations` | Gửi yêu cầu giữ sách | `202` với ID và trạng thái `Pending` |
| `GET` | `/reservations/{id}` | Tra cứu kết quả xử lý | `200`, hoặc `404` |
| `GET` | `/users/{userId}/reservations` | Xem yêu cầu của người dùng | `200` và danh sách yêu cầu |

`POST /reservations` nhận `CreateReservationRequest` gồm `userId` và `bookId`. Phản hồi ban đầu không đồng nghĩa sách đã được giữ; client tra cứu trạng thái sau. Các trạng thái thống nhất: `Pending`, `Reserved`, `Rejected`, `Borrowed`, `Returned`.
