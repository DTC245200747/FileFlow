# FileFlow

FileFlow là API quản lý metadata tệp và Job. Tệp được lưu trên filesystem; PostgreSQL lưu metadata tệp, trạng thái Job và lịch sử. Giai đoạn 4 chưa tích hợp RabbitMQ hoặc xử lý nền.

## Kiến trúc

- `FileFlow.Domain`: entity và quy tắc trạng thái File/Job.
- `FileFlow.Application`: hợp đồng repository/storage, validator và nghiệp vụ quản lý File/Job.
- `FileFlow.Infrastructure`: EF Core, PostgreSQL, repository và lưu tệp vật lý.
- `FileFlow.Api`: controller HTTP, cấu hình, Swagger và xử lý lỗi.
- `FileFlow.Worker`: host trống để dành cho giai đoạn sau; chưa tiêu thụ queue hay chạy xử lý nền.

Luồng upload: API nhận multipart → Application kiểm tra metadata → Infrastructure ghi tệp mới với tên Guid và tính SHA-256 → lưu metadata vào PostgreSQL. Nếu ghi DB lỗi, ứng dụng xóa tệp vừa ghi. Khi xóa, tệp được chuyển tạm vào `.trash`; nếu cập nhật DB lỗi, tệp được khôi phục.

## Yêu cầu

- .NET SDK 10.
- PostgreSQL 16 trở lên.
- Docker Desktop nếu muốn chạy PostgreSQL trong container.

## Cấu hình và khởi động

Xem [hướng dẫn database](database-design.md) để tạo database, cấu hình connection string và chạy migration. Sau đó:

```powershell
dotnet restore
dotnet build
dotnet run --project src/FileFlow.Api
```

Swagger UI: `http://localhost:5161/swagger` (theo profile HTTP trong launch settings).

Xem [tài liệu API File](api/file-management-api.md) và [API Job](api/job-management-api.md) để thử các endpoint.

## Kiểm thử

```powershell
dotnet test FileFlow.slnx
```

Kết quả các giai đoạn trước: [báo cáo Giai đoạn 2–3](report/phase-2-3-testing.md). Kết quả Giai đoạn 4: [báo cáo kiểm thử](report/phase-4-testing.md).
