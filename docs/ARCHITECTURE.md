# Kiến trúc ban đầu

```text
Client --HTTP--> Library.Api --HTTP--> Database
                     |
                     +-- publish --> RabbitMQ --> Library.Worker --HTTP--> Database
```

`Library.Api` là ASP.NET Core Minimal API phụ trách tra cứu và tiếp nhận yêu cầu. `Library.Worker` là tiến trình nền xử lý giữ sách bất đồng bộ. `Library.Contracts` chứa DTO và message contract dùng chung để API và worker thống nhất cấu trúc dữ liệu. Database và RabbitMQ sẽ được tích hợp ở các tuần sau.

Khi xác nhận giữ sách, worker phải kiểm tra và giảm số bản khả dụng trong cùng thao tác nguyên tử ở database để không xác nhận vượt số bản.

## Thành phần tuần 1

- `Library.Api`: có endpoint liveness `GET /health`.
- `Library.Worker`: host chạy nền; consumer sẽ được bổ sung tuần 3.
- `Library.Contracts`: trạng thái, DTO đặt mượn và hợp đồng message.

## Quyết định ban đầu

- .NET 10, C#, Minimal API.
- HTTP cho client gọi API; RabbitMQ cho xử lý nền.
- UUID làm định danh; timestamps theo UTC.
- PostgreSQL là phương án database quan hệ đề xuất; sẽ được cấu hình tuần 2.
