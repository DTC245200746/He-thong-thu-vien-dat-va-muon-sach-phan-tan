# Kế hoạch chia nhỏ phần code thành 5 tuần

Mục tiêu là mỗi tuần có phần chạy được, có commit GitHub thể hiện tiến độ và không để toàn bộ code dồn vào tuần cuối. Stack theo yêu cầu đề tài: C#, .NET 10, ASP.NET Core Minimal API, RabbitMQ và Docker; cơ sở dữ liệu quan hệ (đề xuất PostgreSQL).

## Quy ước Git áp dụng suốt dự án

- Nhánh `main` luôn ở trạng thái có thể build/chạy; làm việc trên nhánh `feature/<ten-viec>` rồi merge.
- Mỗi commit gói một thay đổi có ý nghĩa, không đợi đến cuối tuần. Ví dụ: `feat(api): add book catalog endpoints`, `feat(worker): process reservation messages`.
- Tuối thiểu một commit tổng kết mỗi tuần, nhưng nên có 3–6 commit nhỏ nếu khối lượng cho phép.
- Không commit secret hoặc `.env`; chỉ commit `.env.example`, cấu hình mặc định an toàn và hướng dẫn thiết lập.
- Trước khi merge, tự build/chạy luồng vừa làm và cập nhật README nếu cách chạy thay đổi.

## Tuần 1 — Khung solution và hợp đồng

### Code cần làm

1. Tạo solution .NET 10 và các project ban đầu:
   - `src/Library.Api` — ASP.NET Core Minimal API.
   - `src/Library.Worker` — Worker Service (có thể tạo skeleton, chưa xử lý message).
   - `src/Library.Contracts` — DTO và message contract dùng chung.
2. Tạo thư mục `docs/`, chuyển/đưa tài liệu kiến trúc, API và quy tắc trạng thái vào đó.
3. Thêm `.gitignore`, `README.md` bản đầu, cấu hình nullable và project reference.
4. Tạo endpoint kiểm tra tối thiểu `GET /health` trong API và để solution build được.

### Commit gợi ý

- `chore: initialize .NET 10 solution and project structure`
- `docs: define architecture and API contracts`
- `feat(api): add initial health endpoint`

### Bàn giao tuần

Repository clone được; solution build được; API chạy và health endpoint phản hồi; README chỉ dẫn lệnh chạy.

## Tuần 2 — Database và tra cứu sách

### Code cần làm

1. Thêm persistence project hoặc thư mục Infrastructure, Entity Framework Core và PostgreSQL provider.
2. Tạo entity/configuration cho `Book`, `User`, `Reservation`; cấu hình khóa, ràng buộc số bản, index và quan hệ.
3. Thêm migration và seed một số sách/người dùng phục vụ demo.
4. Cấu hình connection string qua environment variables; bổ sung health check database nếu phù hợp.
5. Hoàn thiện `GET /books` và `GET /books/{id}`; trả số bản khả dụng.

### Commit gợi ý

- `feat(data): add book user and reservation persistence models`
- `feat(data): add initial migration and demo seed data`
- `feat(api): implement book catalog endpoints`

### Bàn giao tuần

Database tạo được schema và dữ liệu mẫu; hai API tra cứu sách trả kết quả; lỗi ID không tồn tại được phản hồi rõ.

## Tuần 3 — RabbitMQ và xử lý đặt mượn bất đồng bộ

### Code cần làm

1. Thêm cấu hình RabbitMQ và queue `reservation-requests`.
2. Cài đặt `POST /reservations`: kiểm tra user/book, tạo bản ghi `Pending`, publish message và trả `202 Accepted` cùng ID.
3. Viết consumer trong `Library.Worker` để nhận message và xử lý yêu cầu.
4. Giữ bản sách bằng cập nhật nguyên tử/transaction để tránh hai worker cùng xác nhận vượt tồn kho.
5. Chuyển yêu cầu thành `Reserved` nếu còn sách, `Rejected` nếu hết; chỉ ack sau khi lưu kết quả.
6. Ghi log cơ bản cho nhận message và quyết định xử lý.

### Commit gợi ý

- `feat(messaging): configure RabbitMQ reservation queue`
- `feat(api): create pending reservation and publish message`
- `feat(worker): reserve available copy or reject request`

### Bàn giao tuần

Một POST tạo yêu cầu Pending; worker xử lý nền và lưu kết quả; thử nhiều yêu cầu cùng sách không làm tồn kho âm hoặc xác nhận quá số bản.

## Tuần 4 — Tra cứu yêu cầu và hoàn thiện nghiệp vụ

### Code cần làm

1. Hoàn thiện `GET /reservations/{id}` và `GET /users/{userId}/reservations`.
2. Thêm nghiệp vụ chuyển `Reserved → Borrowed → Returned` (endpoint phù hợp cho nhân viên hoặc thao tác demo có kiểm soát).
3. Khi trả sách, tăng `AvailableCopies` đúng một lần; từ chối chuyển trạng thái không hợp lệ.
4. Chuẩn hóa validation và phản hồi lỗi API; xử lý trường hợp message giao lại để tránh trừ tồn kho lặp.
5. Bổ sung structured logging và correlation/message ID nếu thời gian cho phép.

### Commit gợi ý

- `feat(api): expose reservation status and user history`
- `feat(reservations): add borrow and return transitions`
- `fix(worker): make reservation processing safe for redelivery`
- `chore(logging): add structured reservation logs`

### Bàn giao tuần

Có thể theo dõi yêu cầu đến trạng thái cuối, xem lịch sử, mượn và trả sách; các chuyển trạng thái sai bị chặn.

## Tuần 5 — Docker Compose, chạy toàn hệ thống và hoàn thiện bàn giao

> Nếu giảng viên yêu cầu Docker Compose sớm để demo tích hợp, hãy tạo bản compose tối thiểu từ tuần 2–3 rồi hoàn thiện ở tuần này.

### Code cần làm

1. Viết Dockerfile riêng cho API và Worker; cấu hình image database và RabbitMQ.
2. Hoàn thiện `docker-compose.yml`, network, service name, biến môi trường và startup dependency/health checks phù hợp.
3. Chạy thử luồng tích hợp từ khởi động sạch: migrate/seed → tra cứu → đặt mượn → worker xác nhận/từ chối → xem trạng thái → trả sách.
4. Hoàn thiện README: yêu cầu cài đặt, lệnh build/chạy, cấu hình, endpoints, dữ liệu demo, khắc phục lỗi thường gặp.
5. Cập nhật sơ đồ kiến trúc/luồng, ví dụ request/response và hướng dẫn demo để phục vụ báo cáo.
6. Chọn tối đa một cải tiến mở rộng còn thiếu thời gian, ưu tiên health check hoặc retry/dead-letter queue; không để ảnh hưởng luồng chính.

### Commit gợi ý

- `build: add Dockerfiles for API and worker`
- `build: compose API worker database and RabbitMQ`
- `docs: complete setup and demo instructions`
- `chore: finalize end-to-end project delivery`

### Bàn giao tuần

Clone repository rồi làm theo README để khởi chạy hệ thống; demo được luồng nghiệp vụ; mã nguồn, cấu hình triển khai, tài liệu và sơ đồ đã nằm trên GitHub.

## Mốc kiểm soát cuối mỗi tuần

| Tuần | Điều kiện trước khi kết thúc |
|---|---|
| 1 | Solution build; API khởi động; tài liệu và hợp đồng đã commit. |
| 2 | Database/schema/seed hoạt động; API sách tra cứu được. |
| 3 | RabbitMQ nối API với worker; yêu cầu được Reserved hoặc Rejected. |
| 4 | Tra cứu trạng thái/lịch sử và vòng đời mượn-trả hoạt động; xử lý lặp an toàn. |
| 5 | Compose khởi động toàn hệ thống; README và demo hoàn chỉnh; GitHub có lịch sử commit theo tiến độ. |
