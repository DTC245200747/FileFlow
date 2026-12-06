# FileFlow

FileFlow quản lý metadata tệp và Job. File nằm trên filesystem; PostgreSQL lưu metadata, trạng thái Job, lịch sử và Outbox. RabbitMQ nhận message từ Outbox Publisher. Giai đoạn 5 chưa có Consumer xử lý file; phần này dành cho Giai đoạn 6.

## Kiến trúc

- `FileFlow.Domain`: entity và quy tắc trạng thái File/Job/Outbox.
- `FileFlow.Application`: hợp đồng repository, message contract, serializer và nghiệp vụ File/Job/Outbox.
- `FileFlow.Infrastructure`: EF Core, PostgreSQL, filesystem, RabbitMQ topology và publisher.
- `FileFlow.Api`: HTTP API, Swagger và health endpoint.
- `FileFlow.Worker`: tiến trình nền poll Outbox và publish message; chưa consume queue.

## Khởi chạy

Cần .NET SDK 10, PostgreSQL và RabbitMQ. Cấu hình `ConnectionStrings:FileFlow` và credentials RabbitMQ qua User Secrets hoặc environment variables. Không commit `.env` hay secrets.

Xem [hướng dẫn RabbitMQ](rabbitmq-integration.md) để chạy broker với Docker Compose, thiết lập credentials, khởi chạy API/Worker và theo dõi Management UI. Áp dụng migration bằng lệnh tại [thiết kế database](database-design.md) sau khi cấu hình PostgreSQL.

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project src/FileFlow.Api
dotnet run --project src/FileFlow.Worker
```

Swagger UI theo profile HTTP: `http://localhost:5161/swagger`. Health check: `GET /health`.

## Giai đoạn 5

- [RabbitMQ và luồng tích hợp](rabbitmq-integration.md)
- [Message Contract](message-contract.md)
- [Transactional Outbox](outbox-pattern.md)
- [Báo cáo kiểm thử Giai đoạn 5](report/phase-5-testing.md)
- [API quản lý File](api/file-management-api.md)
- [API quản lý Job](api/job-management-api.md)
- [Quản lý Job](job-management.md)
