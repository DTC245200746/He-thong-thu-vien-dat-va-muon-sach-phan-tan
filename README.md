# Hệ thống thư viện và đặt mượn sách phân tán

Hệ thống tra cứu sách và xử lý yêu cầu đặt mượn bất đồng bộ bằng RabbitMQ.

## Cấu trúc

- `src/Library.Api` — ASP.NET Core Minimal API và giao diện web client trong `wwwroot/`.
- `src/Library.Worker` — worker xử lý yêu cầu đặt mượn nền.
- `src/Library.Contracts` — hợp đồng DTO/message dùng chung.
- `src/Library.Infrastructure` — PostgreSQL, EF Core, migration và tích hợp RabbitMQ dùng chung.
- `docs/` — kiến trúc và hợp đồng API.

## Yêu cầu

- Docker Desktop đang chạy với Docker Compose. Chạy toàn bộ bằng Docker không cần cài .NET SDK.
- .NET SDK 10.0 nếu chạy bằng Visual Studio hoặc `dotnet`.
- PowerShell 7 (`pwsh`) nếu chạy script kiểm thử.

## Chạy toàn bộ hệ thống bằng Docker

Chạy từ thư mục gốc repository:

```powershell
docker compose up --build -d
docker compose ps
```

Chờ `db`, `rabbitmq` và `api` có trạng thái `healthy`. Worker khởi động sau khi API sẵn sàng. Compose tạo mạng riêng và dùng tên `db`, `rabbitmq` để các service kết nối. Dockerfile của API và Worker nằm trong từng thư mục project và dùng build nhiều giai đoạn.

Compose khởi động PostgreSQL, RabbitMQ, API và Worker. API tự chạy migration và thêm dữ liệu sách/người dùng mẫu khi khởi động. Mở `http://localhost:5156/` để dùng giao diện thư viện, `http://localhost:5156/health` để kiểm tra API hoặc `http://localhost:5156/books` để xem dữ liệu JSON. RabbitMQ Management ở `http://localhost:15672`, tài khoản phát triển mặc định `library` / `library_dev`.

Dừng các container nhưng giữ dữ liệu:

```powershell
docker compose down
```

## Chạy API và Worker bằng .NET/Visual Studio

Đầu tiên khởi động PostgreSQL và RabbitMQ:

```powershell
docker compose up -d db rabbitmq
```

Sau đó, từ thư mục gốc repository:

```powershell
dotnet restore LibrarySystem.sln
dotnet build LibrarySystem.sln -m:1
```

Chạy API trong một terminal:

```powershell
dotnet run --project src/Library.Api
```

Chạy Worker trong terminal thứ hai:

```powershell
dotnet run --project src/Library.Worker
```

Trong Visual Studio, mở `LibrarySystem.sln`, chọn `Library.Api` làm startup project rồi nhấn `F5` hoặc `Ctrl+F5`. Trình duyệt sẽ mở giao diện thư viện ở `/index.html` (đường dẫn `/` cũng mở giao diện); `/health` vẫn là endpoint JSON kiểm tra trạng thái. Chạy `Library.Worker` từ terminal riêng bằng lệnh trên. Dừng mỗi tiến trình bằng `Ctrl+C`.

Profile `http` của Visual Studio/.NET dùng `http://localhost:5157`; profile `https` dùng `https://localhost:7257` và `http://localhost:5157`. Cổng `5156` được giữ cho API chạy trong Docker Compose để có thể bật cả hai cách chạy cùng lúc.

## Luồng đặt mượn

Gửi yêu cầu bằng PowerShell (người dùng mẫu và sách mẫu được tạo khi API khởi động):

```powershell
$body = @{
    userId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"
    bookId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"
} | ConvertTo-Json

# Docker Compose: http://localhost:5156
# Visual Studio/.NET: đổi thành http://localhost:5157
$baseUrl = "http://localhost:5156"

$reservation = Invoke-RestMethod `
    -Uri "$baseUrl/reservations" `
    -Method Post `
    -ContentType "application/json" `
    -Body $body

$reservation
```

API trả `202 Accepted` cùng ID và trạng thái ban đầu `Pending`. Worker đọc message, kiểm tra tồn kho và đổi trạng thái thành `Reserved` hoặc `Rejected`. Tra cứu yêu cầu theo ID hoặc xem các yêu cầu của người dùng:

```powershell
Invoke-RestMethod "$baseUrl/reservations/$($reservation.reservationId)"
Invoke-RestMethod "$baseUrl/users/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1/reservations"
```

## Endpoint

- `GET /` — giao diện thư viện.
- `GET /health` — health check.
- `GET /health/ready` — kiểm tra kết nối PostgreSQL và RabbitMQ, trả `503` khi chưa sẵn sàng.
- `GET /books` — danh sách sách và số bản khả dụng.
- `GET /books/{id}` — chi tiết sách.
- `POST /reservations` — tạo yêu cầu `Pending` và gửi message vào RabbitMQ.
- `GET /reservations/{id}` — tra cứu trạng thái xử lý.
- `GET /users/{userId}/reservations` — danh sách yêu cầu của người dùng.
- `POST /reservations/{id}/borrow` — nhân viên ghi nhận giao sách; chỉ nhận trạng thái `Reserved`.
- `POST /reservations/{id}/return` — ghi nhận trả sách; chỉ nhận trạng thái `Borrowed` và cộng lại một bản khả dụng đúng một lần.

Luồng nhân viên có thể demo bằng cách chờ reservation ở trạng thái `Reserved`, sau đó gọi:

```powershell
Invoke-RestMethod -Method Post "$baseUrl/reservations/$($reservation.reservationId)/borrow"
Invoke-RestMethod -Method Post "$baseUrl/reservations/$($reservation.reservationId)/return"
```

Chuyển trạng thái không hợp lệ hoặc thao tác trả lặp nhận `409 Conflict`. Lỗi API dùng `ProblemDetails`. Gửi header `X-Correlation-ID` dạng UUID để nối log giữa API và Worker; nếu không gửi, API tự sinh ID và trả lại trong response header.

Giao diện web tại `/` dùng các API tra cứu và đặt mượn để tìm/lọc sách theo tiêu đề, tác giả hoặc ISBN; xem chi tiết sách và số bản còn; gửi yêu cầu đặt mượn; xem danh sách yêu cầu và tra cứu trạng thái từng yêu cầu. Trạng thái được tự làm mới định kỳ để hiển thị kết quả Worker xử lý.

## Kiểm thử tuần 4

Sau khi API, PostgreSQL và RabbitMQ đang chạy, có thể kiểm tra hai API tra cứu cùng trường hợp không tìm thấy bằng PowerShell:

```powershell
pwsh.exe -NoProfile -File .\scripts\verify-reservation-queries.ps1 -BaseUrl "http://localhost:5156"
```

Lệnh dùng PowerShell 7 (`pwsh`). Lệnh trên chạy với API trong Docker Compose. Nếu chạy API bằng Visual Studio, đổi `BaseUrl` thành `https://localhost:7257` (profile `https`) hoặc `http://localhost:5157` (profile `http`). Script tạo một yêu cầu mẫu, chờ Worker giữ sách, kiểm tra hai API tra cứu, chạy `Reserved → Borrowed → Returned`, xác nhận tồn kho chỉ tăng một lần, thử chuyển trạng thái sai/trả lặp và kiểm tra `404` cho reservation và user không tồn tại. Chạy khi PostgreSQL, RabbitMQ, API và Worker đang hoạt động; script tạo một bản ghi reservation kiểm thử trong database.

## Kiểm thử tích hợp tuần 5

```powershell
pwsh -NoProfile -File ./scripts/verify-integration.ps1
```

Script build hai image, tạo một Compose project và volume riêng, chờ các service sẵn sàng, kiểm tra dữ liệu seed, đặt mượn, mượn/trả và từ chối khi hết sách. Container, mạng, volume và image của project thử được dọn khi kết thúc. Cần Docker Compose hỗ trợ `!reset` và `!override`.

## Dữ liệu và demo

Người dùng mẫu **Demo Reader** có ID `bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1`. Sách **Clean Code** có ID `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1`. API tạo dữ liệu khi bảng sách và người dùng còn trống. Xem [hướng dẫn demo](docs/DEMO.md) và [sơ đồ kiến trúc](docs/ARCHITECTURE.md).

## Khắc phục lỗi thường gặp

- `failed to connect to the docker API` hoặc thiếu named pipe trên Windows: mở Docker Desktop, chờ Engine chạy rồi thử `docker info`.
- `port is already allocated`: kiểm tra `docker compose ps` và các ứng dụng đang dùng cổng `5156`, `5432`, `5672`, `15672`. Dừng ứng dụng trùng cổng rồi chạy lại.
- API chưa `healthy`: chạy `docker compose logs api db rabbitmq` để xem lỗi kết nối hoặc migration. Với cấu hình tùy chỉnh, kiểm tra thông tin đăng nhập trong `.env` và volume đã tồn tại.
- Yêu cầu ở `Pending` quá lâu: xem `docker compose logs worker` và kiểm tra queue trong RabbitMQ Management.
- Muốn giữ dữ liệu khi dừng, dùng `docker compose down`. Lệnh `docker compose down -v` xóa cả dữ liệu trong volume, chỉ dùng khi muốn đặt lại dữ liệu demo.

## Cấu hình

Connection string `LibraryDb` và nhóm `RabbitMq` có thể ghi đè bằng biến môi trường ASP.NET Core, ví dụ `ConnectionStrings__LibraryDb`, `RabbitMq__HostName` và `RabbitMq__Password`. Các giá trị mặc định chỉ dành cho phát triển cục bộ; không dùng mật khẩu mẫu trong môi trường triển khai.
