# Kiến trúc

```text
Client --HTTP--> Library.Api --HTTP--> Database
                     |
                     +-- publish --> RabbitMQ --> Library.Worker --HTTP--> Database
```

`Library.Api` là ASP.NET Core Minimal API và phục vụ giao diện web tĩnh từ `wwwroot/`. Giao diện gọi API cùng origin để tra cứu sách, xem tồn kho, gửi yêu cầu đặt mượn và theo dõi trạng thái. API lưu yêu cầu `Pending`, sau đó publish message persistent vào RabbitMQ. `Library.Worker` tiêu thụ message và xử lý reservation trong transaction PostgreSQL. `Library.Contracts` chứa DTO/message contract, còn `Library.Infrastructure` chia sẻ persistence, migration và RabbitMQ publisher/topology giữa các tiến trình.

Khi xác nhận giữ sách, worker phải kiểm tra và giảm số bản khả dụng trong cùng thao tác nguyên tử ở database để không xác nhận vượt số bản.

## Thành phần

- `Library.Api`: health check, tra cứu sách, tạo và tra cứu yêu cầu đặt mượn.
- `Library.Api/wwwroot`: giao diện web tra cứu sách và theo dõi đặt mượn.
- `Library.Worker`: consumer RabbitMQ xử lý đặt mượn bất đồng bộ.
- `Library.Contracts`: trạng thái, DTO đặt mượn và hợp đồng message.
- `Library.Infrastructure`: PostgreSQL/EF Core, migration và RabbitMQ.
- `docker-compose.yml`: PostgreSQL, RabbitMQ, API và Worker.

## Quyết định ban đầu

- .NET 10, C#, Minimal API.
- HTTP cho client gọi API; RabbitMQ cho xử lý nền.
- UUID làm định danh; timestamps theo UTC.
- PostgreSQL lưu sách, người dùng, yêu cầu đặt mượn và trạng thái xử lý.
