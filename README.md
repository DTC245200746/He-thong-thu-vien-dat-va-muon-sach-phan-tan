# Hệ thống thư viện và đặt mượn sách phân tán

Khung solution cho đề tài môn Phát triển ứng dụng phân tán, sử dụng C# và .NET 10.

## Cấu trúc

- `src/Library.Api` — ASP.NET Core Minimal API.
- `src/Library.Worker` — worker xử lý yêu cầu đặt mượn nền.
- `src/Library.Contracts` — hợp đồng DTO/message dùng chung.
- `docs/` — kiến trúc và hợp đồng API.

## Yêu cầu

- .NET SDK 10.0.
- Docker Desktop đang chạy, hoặc PostgreSQL 17 có thể kết nối tại `localhost:5432`.

## Build và chạy

Chạy các lệnh sau từ thư mục gốc repository trong PowerShell hoặc Developer PowerShell:

```powershell
# Khởi động Docker Desktop trước, sau đó khởi động PostgreSQL
docker compose up -d db

# Khôi phục package NuGet
dotnet restore LibrarySystem.sln

# Biên dịch toàn bộ solution
dotnet build LibrarySystem.sln -m:1

# Chạy API
dotnet run --project src/Library.Api
```

Khi API khởi động, nó tự áp dụng migration và thêm dữ liệu mẫu vào PostgreSQL. Terminal in ra địa chỉ HTTP/HTTPS. Mở địa chỉ đó kèm `/health` hoặc `/books`, ví dụ `https://localhost:7107/books` hoặc `http://localhost:5156/books`. Đây là API nên `/books` trả dữ liệu JSON. Nhấn `Ctrl+C` trong terminal để dừng API.

## Chạy bằng Visual Studio

1. Mở `LibrarySystem.sln`.
2. Chọn `Library.Api` làm startup project nếu chưa được chọn.
3. Nhấn `F5` để chạy có debugger hoặc `Ctrl+F5` để chạy không debugger.
4. Trình duyệt mở endpoint `/health`; mở thêm `/books` để xem danh sách sách mẫu.

## Chạy Worker (khung tuần 1, cập nhật sau)

Mở terminal thứ hai tại thư mục gốc repository và chạy:

```powershell
dotnet run --project src/Library.Worker
```

Worker hiện chỉ khởi động và ghi log trạng thái sẵn sàng. Nhận message RabbitMQ sẽ được triển khai ở tuần 3. Dừng Worker bằng `Ctrl+C`.

## Endpoint hiện có

- `GET /` — thông tin API và đường dẫn health check.
- `GET /health` — trạng thái `Healthy`, tên service và thời điểm UTC.
- `GET /books` — danh sách sách mẫu, gồm số bản khả dụng.
- `GET /books/{id}` — chi tiết sách theo UUID; trả `404` nếu không tồn tại.

Các endpoint đặt mượn và tích hợp RabbitMQ sẽ được bổ sung ở các tuần tiếp theo.

## Kiểm tra nhanh

Khi API đang chạy, mở URL được in trong console kèm `/health` (profile HTTP mặc định là `http://localhost:5156/health`). Phản hồi JSON dự kiến gồm `status: Healthy`, `service: Library.Api` và thời điểm UTC.

## Cấu hình database

Connection string mặc định trong `appsettings.json` dành riêng cho PostgreSQL phát triển cục bộ. Có thể ghi đè bằng biến môi trường `ConnectionStrings__LibraryDb`. Không dùng mật khẩu mẫu này ngoài máy cá nhân hoặc môi trường triển khai.

Dừng PostgreSQL container bằng `docker compose down`. Dữ liệu được lưu trong Docker volume `library-postgres-data` và giữ lại khi container dừng.
