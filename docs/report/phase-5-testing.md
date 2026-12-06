# Báo cáo kiểm thử Giai đoạn 5

## Phạm vi triển khai

Giai đoạn 5 bổ sung contract `FileProcessingMessage`, RabbitMQ connection/topology/publisher, publisher confirms, PostgreSQL Transactional Outbox và Worker poll Outbox. Tạo Job lưu Job, JobLog và Outbox cùng transaction; Job chỉ chuyển sang Queued sau broker confirm. Retry Job tạo message mới. Không triển khai Consumer hoặc xử lý file.

## Kết quả xác minh

| Hạng mục | Kết quả |
| --- | --- |
| `dotnet restore FileFlow.slnx --source https://api.nuget.org/v3/index.json` | Thành công; NuGet không truy cập được vulnerability service nên có cảnh báo NU1900 |
| `dotnet build FileFlow.slnx --no-restore` | Thành công; 0 lỗi, 3 cảnh báo NU1900 về dữ liệu lỗ hổng package |
| `dotnet test FileFlow.slnx --no-build --no-restore` | Thành công; 29 unit test + 4 integration test, tổng 33/33 đạt |
| `dotnet ef migrations has-pending-model-changes` | Thành công; không có thay đổi model chưa được migration ghi nhận |
| Sinh SQL từ `20261129064115_AddJobManagement` | Thành công; SQL tạo OutboxMessages với index JobId không unique và MessageId unique |
| Áp dụng migration | Chưa áp dụng vì PostgreSQL không khả dụng tại localhost:5432 |
| RabbitMQ end-to-end | Chưa xác minh được vì Docker Engine không khả dụng trong môi trường triển khai |
| PostgreSQL end-to-end | Chưa xác minh được vì không có PostgreSQL lắng nghe trên localhost:5432 |

Các unit test mới bao phủ serialization/deserialization, publisher confirm thành công, không chuyển Job sang Queued khi publish lỗi, retry/backoff, giới hạn retry và trạng thái Outbox. Bộ integration test hiện hữu cũng chạy thành công; chúng không khởi tạo PostgreSQL hay RabbitMQ thật.

## Giới hạn

Không đánh dấu kiểm thử broker/database thật là PASS. Cần chạy RabbitMQ và PostgreSQL, áp dụng migration, chạy API/Worker, tạo Job và xác nhận message trong queue để xác minh toàn luồng. Queue chưa có Consumer ở giai đoạn này.
