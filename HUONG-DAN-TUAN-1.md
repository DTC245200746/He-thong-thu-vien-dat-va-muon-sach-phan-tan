# Tuần 1 — Phân tích và thiết kế

## 1. Mục tiêu

Thiết kế một hệ thống thư viện phân tán cho phép tra cứu sách và gửi yêu cầu giữ/mượn sách. Việc xác nhận yêu cầu được xử lý bất đồng bộ bởi worker qua RabbitMQ. Hệ thống phải tránh xác nhận vượt quá số bản sách còn khả dụng khi nhiều yêu cầu đến đồng thời.

## 2. Phạm vi phiên bản đầu

### Bao gồm

- Tra cứu danh sách sách, chi tiết sách và số bản khả dụng.
- Tạo yêu cầu giữ sách cho một người dùng và một đầu sách.
- Xử lý yêu cầu nền: xác nhận hoặc từ chối theo tồn kho.
- Tra cứu trạng thái một yêu cầu và danh sách yêu cầu của người dùng.
- Chuyển trạng thái nghiệp vụ sang đang mượn và đã trả (có thể thao tác quản trị/seed trong bản đầu nếu chưa có giao diện nhân viên).
- Lưu dữ liệu bền vững; chạy các service bằng Docker Compose; theo dõi luồng xử lý bằng log.

### Ngoài phạm vi bắt buộc

- Đăng nhập/phân quyền đầy đủ, thanh toán/phạt trễ, đặt nhiều đầu sách trong một yêu cầu, tìm kiếm nâng cao, giao diện đồ họa hoàn chỉnh.
- Retry/dead-letter queue, idempotent consumer, correlation ID, health check nâng cao và service thống kê là phần mở rộng sau khi luồng chính ổn định.

## 3. Vai trò và quy tắc nghiệp vụ

- **Người dùng thư viện:** tra cứu sách, gửi yêu cầu, xem trạng thái và lịch sử yêu cầu.
- **Library API:** xác thực dữ liệu đầu vào, tạo yêu cầu `Pending`, phát thông điệp và cung cấp các API tra cứu.
- **Reservation Worker:** nhận yêu cầu, kiểm tra/cập nhật tồn kho nguyên tử, rồi ghi kết quả.
- **Database:** lưu đầu sách, số lượng bản, người dùng và yêu cầu.

Quy tắc:

1. `TotalCopies >= 0`, `AvailableCopies >= 0`, `AvailableCopies <= TotalCopies`.
2. Yêu cầu chỉ được xác nhận nếu còn bản khả dụng tại thời điểm worker giữ chỗ.
3. Việc kiểm tra và trừ một bản phải là một thao tác nguyên tử ở database (ví dụ conditional update hoặc transaction/row lock), không chỉ đọc số lượng rồi cập nhật riêng lẻ.
4. Yêu cầu hợp lệ mới được tạo ở trạng thái `Pending`; `Reserved` nghĩa là một bản đã được giữ.
5. Từ `Pending`, kết quả xử lý chỉ có thể là `Reserved` hoặc `Rejected`.
6. `Reserved → Borrowed → Returned`; không cho chuyển ngược hoặc lặp trạng thái ngoài quy tắc đã định.
7. Khi sách được trả, tăng `AvailableCopies` đúng một lần.
8. Nếu không còn bản, yêu cầu chuyển sang `Rejected` với lý do dễ hiểu; không thay đổi tồn kho.
9. Mỗi yêu cầu tham chiếu người dùng và đầu sách tồn tại. Bản đầu hỗ trợ một đầu sách trên mỗi yêu cầu.

## 4. Trạng thái và luồng

```text
Client
  | POST /reservations
  v
Library API ---- ghi Reservation(Pending) ----> Database
  | publish ReservationRequested
  v
RabbitMQ (reservation-requests)
  |
  v
Reservation Worker ---- giữ bản nguyên tử + cập nhật trạng thái ----> Database
  |                                                        |
  +---------------- ack sau khi lưu kết quả ----------------+

GET /reservations/{id} hoặc GET /users/{userId}/reservations đọc trạng thái
```

Trạng thái:

```text
Pending ── còn bản ──> Reserved ── giao sách ──> Borrowed ── nhận trả ──> Returned
   └──── không còn bản ──> Rejected
```

Nếu publish message thất bại sau khi đã tạo `Pending`, yêu cầu có thể bị treo. Đây là rủi ro cần xử lý ở tuần triển khai (ít nhất ghi log/đánh dấu lỗi; transactional outbox là cải tiến nếu còn thời gian). Worker chỉ ack sau khi kết quả database đã được ghi; cần lưu ý khả năng message được giao lại và thiết kế xử lý lặp an toàn.

## 5. Thành phần đề xuất

- **Library API** — ASP.NET Core Minimal API, .NET 10; endpoints tra cứu sách và yêu cầu.
- **Reservation Worker** — .NET Worker Service, .NET 10; consumer RabbitMQ xử lý xác nhận.
- **Database** — quan hệ, ví dụ PostgreSQL; schema tối thiểu dưới đây.
- **RabbitMQ** — broker cho hàng đợi `reservation-requests`.
- **Client** — phạm vi tối thiểu có thể là Swagger/OpenAPI hoặc console client để demo API; yêu cầu đề bài cho phép Console App hoặc Web App.

Các service đóng gói bằng Dockerfile riêng và nối cùng Docker network trong `docker-compose.yml`. Client gọi API bằng HTTP; API và worker dùng database; API publish và worker consume qua RabbitMQ. Không buộc chọn REST/gRPC cho giao tiếp service-to-service khác trước khi biết yêu cầu giảng viên; với luồng này dùng HTTP cho client/API và RabbitMQ cho tác vụ bất đồng bộ.

## 6. Thiết kế dữ liệu tối thiểu

| Bảng | Trường chính | Ghi chú |
|---|---|---|
| `Books` | `Id`, `Title`, `Author`, `Isbn`, `TotalCopies`, `AvailableCopies` | ISBN duy nhất; kiểm tra giới hạn số bản. |
| `Users` | `Id`, `FullName`, `Email` | Email duy nhất; bản đầu chưa hàm ý xác thực tài khoản. |
| `Reservations` | `Id`, `UserId`, `BookId`, `Status`, `CreatedAtUtc`, `UpdatedAtUtc`, `DecisionReason` | FK tới Users/Books; status có tập giá trị cho phép. |

Khuyến nghị dùng UUID cho ID để thuận tiện mở rộng service; thời gian lưu UTC. Thêm index cho `Reservations(UserId, CreatedAtUtc)` và `Reservations(Status)`. Số bản đang được giữ/mượn được phản ánh bằng cách giảm `AvailableCopies` khi xác nhận và tăng lại khi trả; `TotalCopies` giữ nguyên.

## 7. Hợp đồng API tối thiểu

| Method & path | Ý nghĩa | Kết quả dự kiến |
|---|---|---|
| `GET /books` | Danh sách/tìm sách cơ bản | `200` với thông tin và số bản khả dụng |
| `GET /books/{id}` | Chi tiết sách | `200`, hoặc `404` |
| `POST /reservations` | Tạo yêu cầu `{ userId, bookId }` | `202 Accepted` với `reservationId`, `status: Pending` |
| `GET /reservations/{id}` | Xem trạng thái yêu cầu | `200`, hoặc `404` |
| `GET /users/{userId}/reservations` | Danh sách yêu cầu của người dùng | `200` với danh sách theo thời gian |

`POST /reservations` chỉ xác nhận đã nhận yêu cầu, không khẳng định đã giữ được sách; client tra cứu trạng thái sau. Trả `400` cho dữ liệu sai, `404` cho tài nguyên tham chiếu không tồn tại, `202` khi đã nhận yêu cầu. API chuyển `Borrowed`/`Returned` có thể bổ sung ở tuần 4 nếu cần demo toàn bộ vòng đời.

Ví dụ thông điệp:

```json
{
  "messageId": "uuid",
  "reservationId": "uuid",
  "userId": "uuid",
  "bookId": "uuid",
  "createdAtUtc": "2026-01-01T00:00:00Z"
}
```

Thông điệp chỉ mang định danh và dữ liệu cần xử lý; trạng thái cuối cùng vẫn được đọc từ database/API.

## 8. Git và cách tổ chức công việc

- Tạo repository Git ngay tuần 1, thêm `.gitignore` cho .NET/IDE và `README.md` khởi tạo.
- Commit theo thay đổi có ý nghĩa, ví dụ `docs: add project requirements and architecture`.
- Đề xuất nhánh `main` ổn định và nhánh ngắn `feature/...` cho từng phần; merge sau khi rà soát.
- Không đưa secret, mật khẩu database hoặc cấu hình cá nhân vào Git; dùng biến môi trường và `.env.example` không chứa bí mật.
- Ghi quyết định kiến trúc trong tài liệu để các tuần sau triển khai thống nhất.

## 9. Tiêu chí nghiệm thu thiết kế tuần 1

- Mô tả rõ chức năng trong phạm vi và phần mở rộng.
- Có sơ đồ thành phần và luồng message.
- Có schema dữ liệu, trạng thái và quy tắc giữ bản chống oversell.
- Có danh sách API tối thiểu, phương thức, đầu vào và ý nghĩa phản hồi.
- Chốt phương án giao tiếp: HTTP cho client/API, RabbitMQ cho xử lý nền.
- Repository đã sẵn sàng cho mã nguồn và lịch sử commit.

## 10. Các việc triển khai tiếp theo

1. Tuần 2: tạo solution .NET 10, Library API, database/schema, Dockerfile và Compose; hoàn thành tra cứu sách.
2. Tuần 3: publish/consume RabbitMQ và worker; hoàn thành xử lý `Pending → Reserved/Rejected`.
3. Tuần 4: lịch sử/trạng thái, vòng đời mượn-trả, xử lý lỗi và kiểm tra tranh chấp tồn kho.
4. Tuần 5: tài liệu chạy, log/demo, hoàn thiện báo cáo và chuẩn bị trình bày.
