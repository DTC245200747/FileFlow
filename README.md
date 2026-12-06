# FileFlow

FileFlow là backend .NET quản lý tệp và các công việc xử lý tệp theo hướng bất đồng bộ. Nội dung tệp được lưu trên filesystem; PostgreSQL lưu metadata, Job, lịch sử trạng thái và Outbox; RabbitMQ nhận message công việc sau khi Outbox Publisher được broker xác nhận.

> **Trạng thái hiện tại:** đã hoàn thành Giai đoạn 1–5. Giai đoạn 5 đã có RabbitMQ publisher và Transactional Outbox. Chưa có Consumer xử lý message, nên Job chưa được xử lý thành `Completed`.

## Các giai đoạn

| Giai đoạn | Nội dung đã thực hiện |
| --- | --- |
| **1 – Khởi tạo** | Tạo solution .NET và các project Domain, Application, Infrastructure, API, Worker; chuẩn bị thư mục tài liệu, frontend và lưu trữ. |
| **2 – Kiến trúc và nền tảng** | Tổ chức các lớp, cấu hình dependency injection, EF Core/PostgreSQL và kiểm thử nền tảng. |
| **3 – Quản lý tệp** | Upload, liệt kê/tìm kiếm/phân trang, xem metadata, tải xuống và xóa mềm; kiểm tra kích thước, phần mở rộng, MIME type; lưu tệp an toàn trên filesystem và metadata trong PostgreSQL. |
| **4 – Quản lý Job** | Tạo, xem, lọc, phân trang Job; xem JobLog; hủy Job Pending và retry Job Failed; lưu lịch sử trạng thái và migration riêng. |
| **5 – Message Queue** | Tạo `FileProcessingMessage`, khai báo RabbitMQ topology, publisher confirms, retry và Transactional Outbox; Job chỉ chuyển sang Queued sau xác nhận từ RabbitMQ. |

## Tính năng hiện có

- API ASP.NET Core và Swagger.
- Lưu file vật lý trong `storage/uploads`; tên lưu trữ do server tạo, không dùng tên file do client truyền làm đường dẫn.
- PostgreSQL lưu metadata file, Job, JobLog, JobResult và Outbox message.
- Xử lý lỗi API theo response JSON an toàn, không trả stack trace cho client.
- Job hỗ trợ các loại `ImageConvert`, `Thumbnail`, `ZipCompress`; tham số nhận JSON object và có giới hạn kích thước.
- Outbox lưu cùng transaction với Job; publisher claim message bằng lease, retry có backoff và chỉ đánh dấu Processed sau publisher confirm.
- RabbitMQ topology gồm exchange `fileflow.exchange`, queue `fileflow.jobs`, routing key `file.process`, DLX `fileflow.dlx` và DLQ `fileflow.failed`.
- Worker hiện chỉ poll Outbox và publish message. Queue chưa có Consumer ở giai đoạn này.

## Kiến trúc

```mermaid
flowchart LR
    Client --> API[FileFlow API]
    API --> App[Application]
    App --> Domain[Domain]
    App --> Infra[Infrastructure]
    Infra --> DB[(PostgreSQL)]
    Infra --> Disk[(Filesystem)]
    DB --> Outbox[Outbox Publisher trong Worker]
    Outbox --> Exchange[RabbitMQ Exchange]
    Exchange --> Queue[(RabbitMQ Queue)]
    Queue -. Consumer ở Giai đoạn 6 .-> Processor[Xử lý Job]
```

| Project | Trách nhiệm |
| --- | --- |
| `src/FileFlow.Domain` | Entity, enum và quy tắc trạng thái nghiệp vụ. |
| `src/FileFlow.Application` | DTO, service, repository contract, message contract và serializer. |
| `src/FileFlow.Infrastructure` | EF Core/PostgreSQL, repository, lưu file, RabbitMQ connection/topology/publisher. |
| `src/FileFlow.Api` | HTTP controllers, cấu hình ứng dụng, Swagger và `GET /health`. |
| `src/FileFlow.Worker` | Tiến trình nền đọc Outbox và publish message; chưa consume queue. |
| `tests/FileFlow.UnitTests` | Kiểm thử quy tắc Domain và Application. |
| `tests/FileFlow.IntegrationTests` | Kiểm thử HTTP bằng ASP.NET Core TestServer. |

## API

Base URL theo profile HTTP mặc định: `http://localhost:5161`. Swagger UI: `/swagger`.

### Files

| Method | Endpoint | Mô tả |
| --- | --- | --- |
| `POST` | `/api/files` | Upload `multipart/form-data`, trường `file`. |
| `GET` | `/api/files` | Liệt kê, tìm kiếm và phân trang metadata. |
| `GET` | `/api/files/{id}` | Xem metadata. |
| `GET` | `/api/files/{id}/download` | Tải nội dung tệp. |
| `DELETE` | `/api/files/{id}` | Xóa tệp và đánh dấu metadata đã xóa. |

Các phần mở rộng mặc định được phép: `.jpg`, `.jpeg`, `.png`, `.pdf`, `.txt`, `.docx`; giới hạn mặc định 20 MiB. Có thể thay đổi trong `FileUpload` của appsettings.

### Jobs

| Method | Endpoint | Mô tả |
| --- | --- | --- |
| `POST` | `/api/jobs` | Tạo Job từ `fileId`, `jobType`, `parameters` và `priority`. |
| `GET` | `/api/jobs` | Liệt kê/lọc/phân trang Job. |
| `GET` | `/api/jobs/{id}` | Xem Job, metadata file và lịch sử. |
| `GET` | `/api/jobs/{id}/logs` | Xem JobLog có phân trang. |
| `POST` | `/api/jobs/{id}/cancel` | Hủy Job đang Pending. |
| `POST` | `/api/jobs/{id}/retry` | Đưa Job Failed đủ điều kiện về Pending và tạo Outbox message mới. |

Ví dụ tạo Job:

```json
{
  "fileId": "a950f325-d0e4-41d6-b32f-32571df74819",
  "jobType": "Thumbnail",
  "parameters": { "width": 320, "height": 240 },
  "priority": 0
}
```

Chi tiết request/response và mã lỗi xem trong [tài liệu API File](docs/api/file-management-api.md) và [tài liệu API Job](docs/api/job-management-api.md).

## Yêu cầu môi trường

- .NET SDK 10.
- PostgreSQL tương thích với EF Core/Npgsql 10.
- Docker Desktop hoặc RabbitMQ cài đặt riêng nếu cần chạy message broker.
- Git nếu clone repo.

## Cấu hình và chạy local

### 1. Clone và restore

```powershell
git clone https://github.com/DTC245200747/FileFlow.git
Set-Location FileFlow
dotnet restore FileFlow.slnx
```

### 2. Cấu hình PostgreSQL

Tạo database và user PostgreSQL theo môi trường của bạn. Connection string phải được đặt cho cả API và Worker vì cả hai project cùng truy cập database:

```powershell
$connection = "Host=localhost;Port=5432;Database=fileflow_db;Username=fileflow_user;Password=<mat-khau>"
dotnet user-secrets set "ConnectionStrings:FileFlow" $connection --project src/FileFlow.Api
dotnet user-secrets set "ConnectionStrings:FileFlow" $connection --project src/FileFlow.Worker
```

User Secrets chỉ dùng cho phát triển local. Khi triển khai, dùng secret store hoặc environment variable `ConnectionStrings__FileFlow`. Không đưa mật khẩu thật vào Git.

Áp dụng các migration:

```powershell
dotnet tool restore
dotnet ef database update --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api
```

Lệnh này tạo schema trên database được cấu hình. Để xem SQL migration trước khi áp dụng, tham khảo [thiết kế database](docs/database-design.md).

### 3. Khởi động RabbitMQ

```powershell
Copy-Item .env.example .env
# Sửa RABBITMQ_DEFAULT_USER và RABBITMQ_DEFAULT_PASS trong .env trước khi chạy.
docker compose up -d rabbitmq
docker compose ps
```

Management UI ở `http://localhost:15672`; cổng AMQP là `5672`. Đặt cùng credentials cho API và Worker:

```powershell
$rabbitUser = "fileflow-local"
$rabbitPassword = "<mat-khau-trong-env>"
dotnet user-secrets set "RabbitMQ:UserName" $rabbitUser --project src/FileFlow.Api
dotnet user-secrets set "RabbitMQ:Password" $rabbitPassword --project src/FileFlow.Api
dotnet user-secrets set "RabbitMQ:UserName" $rabbitUser --project src/FileFlow.Worker
dotnet user-secrets set "RabbitMQ:Password" $rabbitPassword --project src/FileFlow.Worker
```

`.env` bị Git bỏ qua; chỉ `.env.example` với giá trị mẫu được commit. Các giá trị host, port, exchange, queue và retry nằm trong appsettings. Xem [hướng dẫn tích hợp RabbitMQ](docs/rabbitmq-integration.md) nếu broker chạy ở host khác.

### 4. Chạy API và Worker

Mở hai terminal tại thư mục repo:

```powershell
dotnet run --project src/FileFlow.Api
```

```powershell
dotnet run --project src/FileFlow.Worker
```

Mở Swagger tại `http://localhost:5161/swagger`. `GET /health` kiểm tra API, PostgreSQL và RabbitMQ; trả `503` khi một dependency chưa sẵn sàng.

## Luồng tạo Job

1. Client gọi `POST /api/jobs`.
2. API kiểm tra file và dữ liệu Job.
3. PostgreSQL lưu Job ở Pending, JobLog Created và Outbox message trong cùng transaction.
4. Worker claim Outbox message và publish persistent JSON lên RabbitMQ.
5. Sau publisher confirm, Worker đánh dấu Outbox Processed, chuyển Job sang Queued và ghi JobLog.
6. Nếu publish lỗi, Job không bị báo Queued; Outbox được lên lịch retry. Message có thể được gửi lại nếu tiến trình dừng sau khi broker nhận nhưng trước khi database xác nhận, vì vậy Consumer tương lai cần idempotent theo `MessageId`.

## Migration và database

| Migration | Nội dung |
| --- | --- |
| `InitialCreate` | Schema quản lý metadata File. |
| `AddJobManagement` | Các bảng Job, JobLog và JobResult. |
| `AddTransactionalOutbox` | Bảng Outbox, trạng thái publish/retry và các index. |

Migration Giai đoạn 5 chưa được áp dụng lên PostgreSQL trong lần triển khai trước do database local không khả dụng. Hãy cấu hình database rồi chạy lệnh update ở phần khởi động trước khi dùng API/Worker.

## Kiểm thử

```powershell
dotnet build FileFlow.slnx
dotnet test FileFlow.slnx
```

Kết quả kiểm thử gần nhất được ghi tại [báo cáo Giai đoạn 5](docs/report/phase-5-testing.md): build thành công, 29 unit test và 4 integration test đạt. Integration test HTTP dùng TestServer; chưa thay thế kiểm thử với PostgreSQL/RabbitMQ thật. Các hướng dẫn và báo cáo cũ hơn:

- [Báo cáo Giai đoạn 2–3](docs/report/phase-2-3-testing.md)
- [Báo cáo Giai đoạn 4](docs/report/phase-4-testing.md)

## Tài liệu

- [Tài liệu dự án và cấu trúc](docs/README.md)
- [Quản lý Job và trạng thái](docs/job-management.md)
- [Thiết kế database](docs/database-design.md)
- [Sơ đồ kiến trúc](docs/diagrams/architecture.md)
- [Sơ đồ trạng thái Job](docs/diagrams/job-state.md)
- [RabbitMQ và luồng tích hợp](docs/rabbitmq-integration.md)
- [Message Contract](docs/message-contract.md)
- [Transactional Outbox và phục hồi](docs/outbox-pattern.md)

## Phạm vi chưa triển khai

- RabbitMQ Consumer và xử lý message trong queue.
- Chuyển Job sang Processing, Completed hoặc Failed bởi Worker xử lý.
- Chuyển đổi ảnh, tạo thumbnail, nén ZIP và ghi JobResult thực tế.
- Frontend, SignalR, phân quyền người dùng và cơ chế lưu trữ phân tán.

Các phần này không thuộc Giai đoạn 1–5 hiện tại.
