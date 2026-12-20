# Kiến trúc

```mermaid
flowchart LR
    Client[Trình duyệt hoặc client] -->|HTTP| API[Library.Api]
    API -->|EF Core / SQL| DB[(PostgreSQL)]
    API -->|AMQP publish| MQ[RabbitMQ]
    MQ -->|AMQP consume| Worker[Library.Worker]
    Worker -->|Transaction / SQL| DB
    Worker -->|Ack sau commit| MQ
```

## Triển khai bằng Docker Compose

```mermaid
flowchart TB
    Browser[Trình duyệt] -->|localhost:5156| API
    subgraph Network[Mạng mặc định của Compose]
        API[api :8080] -->|db:5432| DB[(db)]
        API -->|rabbitmq:5672| MQ[rabbitmq]
        W[worker] -->|db:5432| DB
        W -->|rabbitmq:5672| MQ
    end
```

Compose chờ PostgreSQL và RabbitMQ khỏe trước khi chạy API. API kiểm tra hai dịch vụ qua `/health/ready`; Worker chờ API khỏe để schema đã được cập nhật. Dữ liệu PostgreSQL và RabbitMQ được lưu trong volume.

`Library.Api` là ASP.NET Core Minimal API và phục vụ giao diện web tĩnh từ `wwwroot/`. Giao diện gọi API cùng origin để tra cứu sách, xem tồn kho, gửi yêu cầu đặt mượn và theo dõi trạng thái. API lưu yêu cầu `Pending`, sau đó publish message persistent vào RabbitMQ. `Library.Worker` tiêu thụ message và xử lý reservation trong transaction PostgreSQL. `Library.Contracts` chứa DTO/message contract, còn `Library.Infrastructure` chia sẻ persistence, migration và RabbitMQ publisher/topology giữa các tiến trình.

Khi xác nhận giữ sách, worker phải kiểm tra và giảm số bản khả dụng trong cùng thao tác nguyên tử ở database để không xác nhận vượt số bản.

Các thao tác nhân viên chuyển reservation `Reserved → Borrowed → Returned`. Cả hai thao tác khóa reservation trong transaction; thao tác trả cộng tồn kho và cập nhật `Returned` cùng transaction, do đó yêu cầu trả lặp không cộng tồn kho lần nữa. HTTP và message worker dùng correlation ID để nối log theo cùng yêu cầu.

## Thành phần

- `Library.Api`: health check, tra cứu sách, tạo/tra cứu yêu cầu và ghi nhận mượn/trả sách.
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
