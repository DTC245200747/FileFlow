# Báo cáo Giai đoạn 4 – Quản lý Job

## Trạng thái trước khi làm

Nhánh `main` sạch và đồng bộ `origin/main` tại `6c46aaf`. Solution đã có File Management, PostgreSQL/EF Core, Worker host chưa xử lý nền và hai bộ test. Migration cũ `InitialCreate` tạo bảng `Files`; không sửa migration đó. PostgreSQL không hoạt động tại `localhost:5432` trong môi trường thực hiện.

## Phạm vi đã triển khai

- Domain: Job, JobLog, JobResult, enum JobType/JobStatus và quy tắc chuyển trạng thái.
- Application: service, repository contract, DTO, validation JSON/priority/pagination và cấu hình retry.
- Infrastructure: EF mapping/repository, DbContext và migration `20261129064115_AddJobManagement` tạo `Jobs`, `JobLogs`, `JobResults`.
- API: `POST /api/jobs`, `GET /api/jobs`, `GET /api/jobs/{id}`, `GET /api/jobs/{id}/logs`, `POST /api/jobs/{id}/cancel`, `POST /api/jobs/{id}/retry`.
- Docs: hướng dẫn Job, API, database/ERD, state diagram và báo cáo này.

## Kết quả kiểm tra thực tế

| Kiểm tra | Kết quả |
|---|---|
| `dotnet restore FileFlow.slnx` | Thành công |
| `dotnet build FileFlow.slnx` | Thành công, 0 warning, 0 error |
| `dotnet test FileFlow.slnx` | 28 passed, 0 failed: 24 unit + 4 HTTP integration |
| File API regression | Upload, list/paging, detail, download, delete và lỗi multipart thiếu file được kiểm tra trong bộ integration test; đạt |
| EF pending model changes | Không có thay đổi model sau migration |
| SQL migration từ InitialCreate | Sinh thành công; chỉ tạo Jobs, JobLogs, JobResults; FK và index hiện diện |
| Áp dụng migration lên PostgreSQL | Chưa thực hiện: không có server tại `localhost:5432` |

HTTP integration tests sử dụng TestServer và service giả trong bộ nhớ, nên kiểm tra routing/serialization/API mà không kiểm tra truy vấn PostgreSQL. Migration được sinh và xuất SQL thành công, nhưng chưa được xác minh trên database đang chạy.

## Quy tắc và giới hạn

Job mới là `Pending`, `RetryCount = 0`, mặc định tối đa 3 lượt retry. API chỉ cho phép `Pending → Cancelled` và `Failed → Pending` khi còn lượt. Mỗi tạo/hủy/retry ghi JobLog. Priority cho phép -10 đến 10; Parameters là JSON object tối đa 4000 ký tự. Các chuyển trạng thái `Queued`, `Processing`, `Completed`, `Failed` do RabbitMQ/Worker tương lai thực hiện; hiện chưa có xử lý file, message broker, Worker, SignalR hay frontend.

Để áp dụng schema khi PostgreSQL sẵn sàng, cấu hình connection string bằng User Secrets hoặc biến môi trường `ConnectionStrings__FileFlow`, sau đó chạy:

```powershell
dotnet ef database update --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api
```

## Git

Commit triển khai `e76b64cd1aeeeec5f7a5cb038cde20faaf2785a8` với message `feat: implement job management and job status tracking` đã push thành công lên `origin/main` (từ `6c46aaf`). Sau push, working tree sạch và nhánh local theo kịp `origin/main`.
