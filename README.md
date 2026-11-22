# Hệ thống thư viện và đặt mượn sách phân tán

Khung solution cho đề tài môn Phát triển ứng dụng phân tán, sử dụng C# và .NET 10.

## Cấu trúc

- `src/Library.Api` — ASP.NET Core Minimal API.
- `src/Library.Worker` — worker xử lý yêu cầu đặt mượn nền.
- `src/Library.Contracts` — hợp đồng DTO/message dùng chung.
- `docs/` — kiến trúc và hợp đồng API.
- `HUONG-DAN-TUAN-1.md` — phân tích yêu cầu và thiết kế ban đầu.
- `KE-HOACH-CODE-5-TUAN.md` — kế hoạch triển khai theo tuần.

## Yêu cầu

- .NET SDK 10.0.

## Build và chạy

Chạy các lệnh sau từ thư mục gốc repository trong PowerShell hoặc Developer PowerShell:

```powershell
# Khôi phục package NuGet
dotnet restore LibrarySystem.sln

# Biên dịch toàn bộ solution
dotnet build LibrarySystem.sln

# Chạy API
dotnet run --project src/Library.Api
```

Khi chạy thành công, terminal in ra địa chỉ HTTP/HTTPS. Mở địa chỉ đó kèm `/health`, ví dụ `https://localhost:7107/health` hoặc `http://localhost:5156/health`. Nhấn `Ctrl+C` trong terminal để dừng API.

## Chạy bằng Visual Studio

1. Mở `LibrarySystem.sln`.
2. Chọn `Library.Api` làm startup project nếu chưa được chọn.
3. Nhấn `F5` để chạy có debugger hoặc `Ctrl+F5` để chạy không debugger.
4. Trình duyệt mở endpoint `/health`; có thể kiểm tra trực tiếp URL được in trong terminal.

## Chạy Worker (khung tuần 1)

Mở terminal thứ hai tại thư mục gốc repository và chạy:

```powershell
dotnet run --project src/Library.Worker
```

Worker hiện chỉ khởi động và ghi log trạng thái sẵn sàng. Nhận message RabbitMQ sẽ được triển khai ở tuần 3. Dừng Worker bằng `Ctrl+C`.

## Endpoint hiện có

- `GET /` — thông tin API và đường dẫn health check.
- `GET /health` — trạng thái `Healthy`, tên service và thời điểm UTC.

Các endpoint sách, đặt mượn và tích hợp database/RabbitMQ sẽ được bổ sung ở các tuần tiếp theo.

## Kiểm tra nhanh

Khi API đang chạy, mở URL được in trong console kèm `/health` (profile HTTP mặc định là `http://localhost:5156/health`). Phản hồi JSON dự kiến gồm `status: Healthy`, `service: Library.Api` và thời điểm UTC.

## Cấu hình

Không commit thông tin bí mật. Cấu hình theo môi trường sẽ được bổ sung khi kết nối database và RabbitMQ.
