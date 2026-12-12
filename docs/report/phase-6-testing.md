# Báo cáo kiểm thử Giai đoạn 6

## Nội dung triển khai

- Worker chạy Outbox publisher và RabbitMQ Consumer thành hai Hosted Service.
- Consumer dùng queue `fileflow.jobs` hiện có, prefetch và concurrency có cấu hình, manual ACK.
- Message được decode UTF-8 nghiêm ngặt, deserialize theo `FileProcessingMessage` và kiểm tra version, định danh, JobType, timestamp, Parameters và correlation ID.
- Repository kiểm tra MessageId đã Processed trong Outbox, Job/File tương ứng và trạng thái. Chuyển `Queued → Processing` có điều kiện trong PostgreSQL transaction cùng JobLog `ProcessingStarted`.
- Duplicate/Job đã rời Queued được ACK mà không thêm log. Message sai, Job/File không tồn tại và lỗi DB được reject `requeue: false` sang DLQ; trạng thái chưa sẵn sàng được thử lại có giới hạn để xử lý race giữa publisher confirm và commit PostgreSQL.
- RabbitMQ.Client automatic recovery và retry khi khởi động được bật; shutdown hủy consumer và để delivery chưa ACK được redeliver.

Không thêm migration hoặc bảng mới. Giai đoạn 6 không xử lý file và không chuyển Job sang Completed/Failed.

## Kết quả kiểm tra

| Kiểm tra | Kết quả |
| --- | --- |
| `dotnet build FileFlow.slnx --no-restore` | Thành công, 0 warning, 0 error |
| `dotnet test FileFlow.slnx --no-build --no-restore` | 47 unit test và 4 HTTP integration test đạt; tổng 51, không lỗi/bỏ qua |
| EF pending model changes | Thành công; không phát sinh thay đổi schema cần migration |
| RabbitMQ thật | Chưa chạy được: Docker Engine không khả dụng và TCP `localhost:5672` đóng |
| PostgreSQL thật | Chưa chạy được: TCP `localhost:5432` đóng |

Unit test mới kiểm tra message không hợp lệ, trạng thái handler, duplicate, ACK/NACK, dead-letter, tình huống Job Pending vừa được publisher commit và exception từ tầng xử lý. HTTP integration tests hiện hữu chạy bằng TestServer, không kết nối RabbitMQ/PostgreSQL thật.

## Giới hạn

Chưa xác minh end-to-end bằng broker/database thật, bao gồm recovery, routing DLQ, manual ACK qua RabbitMQ, và transaction PostgreSQL. Cần khởi động PostgreSQL và RabbitMQ, áp dụng migration Outbox, chạy API/Worker, tạo Job rồi quan sát Job Pending → Queued → Processing cùng queue/JobLog trong Management UI. Job Processing chờ processor thuộc Giai đoạn 7.
