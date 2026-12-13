# Hệ thống thư viện và đặt mượn sách phân tán

Hệ thống tra cứu sách và xử lý yêu cầu đặt mượn bất đồng bộ bằng RabbitMQ.

## Cấu trúc

- `src/Library.Api` — ASP.NET Core Minimal API và giao diện web client trong `wwwroot/`.
- `src/Library.Worker` — worker xử lý yêu cầu đặt mượn nền.
- `src/Library.Contracts` — hợp đồng DTO/message dùng chung.
- `src/Library.Infrastructure` — PostgreSQL, EF Core, migration và tích hợp RabbitMQ dùng chung.
- `docs/` — kiến trúc và hợp đồng API.

## Yêu cầu

- .NET SDK 10.0.
- Docker Desktop đang chạy.

## Chạy toàn bộ hệ thống bằng Docker

Chạy từ thư mục gốc repository:

```powershell
docker compose up --build -d
docker compose ps
```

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

- `GET /` — thông tin API.
- `GET /health` — health check.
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

## Cấu hình

Connection string `LibraryDb` và nhóm `RabbitMq` có thể ghi đè bằng biến môi trường ASP.NET Core, ví dụ `ConnectionStrings__LibraryDb`, `RabbitMq__HostName` và `RabbitMq__Password`. Các giá trị mặc định chỉ dành cho phát triển cục bộ; không dùng mật khẩu mẫu trong môi trường triển khai.
