# Tài liệu FileFlow

FileFlow đã hoàn thành Giai đoạn 1–6. Hệ thống có API quản lý file/Job, PostgreSQL, RabbitMQ Outbox Publisher và Worker Consumer. Consumer chỉ nhận Job từ Queued sang Processing; xử lý file thật và hoàn tất Job thuộc Giai đoạn 7.

## Thành phần

- `FileFlow.Domain`: entity, enum và quy tắc trạng thái File/Job/Outbox.
- `FileFlow.Application`: service, DTO, repository contract và message contract.
- `FileFlow.Infrastructure`: EF Core/PostgreSQL, filesystem, RabbitMQ topology và publisher.
- `FileFlow.Api`: endpoint quản lý File/Job, Swagger và health check.
- `FileFlow.Worker`: Outbox publisher và RabbitMQ Consumer chạy như Hosted Service.

## Hướng dẫn sử dụng

- Bắt đầu ở [README gốc](../README.md) để cài đặt và chạy local.
- [Thiết kế database và migration](database-design.md)
- [API quản lý File](api/file-management-api.md)
- [API quản lý Job](api/job-management-api.md)
- [Worker và Consumer](worker-consumer.md)
- [Tích hợp RabbitMQ](rabbitmq-integration.md)
- [Message Contract](message-contract.md)
- [Transactional Outbox](outbox-pattern.md)
- [Quản lý Job](job-management.md)

## Báo cáo

- [Giai đoạn 2–3](report/phase-2-3-testing.md)
- [Giai đoạn 4](report/phase-4-testing.md)
- [Giai đoạn 5](report/phase-5-testing.md)
- [Giai đoạn 6](report/phase-6-testing.md)
- [Giai đoạn 6](report/phase-6-testing.md)

- [Xử lý tệp Giai đoạn 7](file-processors.md)
