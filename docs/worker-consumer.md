# Background Worker và RabbitMQ Consumer

## Thành phần

`FileFlow.Worker` chạy hai Hosted Service độc lập:

- `Worker`: publisher poll Outbox và gửi message chưa xử lý lên broker.
- `RabbitMqConsumerWorker`: đăng ký manual-ack consumer trên queue đã khai báo từ Giai đoạn 5, `fileflow.jobs`.

Cả hai dùng connection dài hạn từ `RabbitMqConnectionProvider`. RabbitMQ.Client bật automatic recovery cho connection, channel và consumer; lỗi khi khởi động được retry theo `RabbitMQ:ReconnectDelaySeconds`. Khi host dừng, consumer gửi BasicCancel trong thời gian chờ ngắn, dispose channel và để delivery chưa ACK được broker đưa lại queue.

## Luồng nhận message

1. Consumer copy body từ RabbitMQ buffer, giải mã UTF-8 nghiêm ngặt và deserialize `FileProcessingMessage`.
2. Application kiểm tra version, GUID, JobType, timestamp, correlation ID và Parameters.
3. Repository xác nhận MessageId tồn tại trong Outbox và đã được đánh dấu Processed; đối chiếu JobId, FileId, JobType và File chưa bị xóa.
4. Chỉ Job Queued mới được nhận. Cập nhật có điều kiện chuyển Job sang Processing, ghi StartedAtUtc và JobLog `ProcessingStarted` trong cùng transaction.
5. Sau khi transaction commit, Consumer ACK message.

Publisher confirm và cập nhật Job Queued là hai bước riêng. Consumer đợi một số lần có giới hạn nếu thấy Outbox/Job chưa sẵn sàng để xử lý khoảng thời gian giữa hai bước. Nếu vẫn chưa sẵn sàng, message được reject qua Dead Letter Exchange.

## Idempotency và lỗi

- MessageId phải khớp bản ghi Outbox tương ứng. Duplicate của Job đã Processing, Completed, Failed hoặc Cancelled được ACK mà không ghi thêm JobLog.
- Cập nhật `WHERE Status = Queued` là nguyên tử; nếu nhiều delivery cùng Job cạnh tranh thì chỉ một delivery chuyển trạng thái và ghi log.
- JSON/UTF-8 sai, contract không hợp lệ, thiếu Job/File, metadata không khớp và lỗi xử lý không phục hồi được sẽ bị reject với `requeue: false`; cấu hình queue ở Giai đoạn 5 đưa chúng tới `fileflow.failed`.
- Không tự requeue vô hạn. Delivery chưa ACK do host dừng hoặc connection/channel mất sẽ được RabbitMQ redeliver; trạng thái Job bảo vệ việc nhận trùng.
- Database exception được log theo loại lỗi, không ghi payload hoặc credentials; delivery được đưa vào DLQ để điều tra/phục hồi.

Việc chuyển Job sang Processing chỉ là xác nhận đã tiếp nhận. Giai đoạn 6 chưa xử lý nội dung file và không đánh dấu Completed. Consumer ACK sau khi cập nhật database để queue không giữ lại message vốn đã được nhận; Job Processing sẽ chờ processor ở Giai đoạn 7.

## Cấu hình

Worker đọc cấu hình `RabbitMQ` từ appsettings, environment variables hoặc User Secrets. Các thiết lập mới:

| Tên | Mặc định | Ý nghĩa |
| --- | ---: | --- |
| `ConsumerConcurrency` | 4 | Số callback xử lý delivery đồng thời tối đa. |
| `PrefetchCount` | 8 | Số delivery chưa ACK broker gửi trước; không nhỏ hơn concurrency. |
| `PendingJobWaitAttempts` | 5 | Số lần chờ Job/Outbox commit sau publisher confirm. |
| `PendingJobWaitDelayMilliseconds` | 100 | Khoảng nghỉ giữa lần kiểm tra trạng thái. |
| `ReconnectDelaySeconds` | 5 | Khoảng nghỉ khi không thể tạo connection/consumer ban đầu. |

RabbitMQ connection credentials phải được cấu hình qua `RabbitMQ:UserName` và `RabbitMQ:Password`, không lưu trong appsettings.

## Chạy và quan sát

Thực hiện các bước khởi động PostgreSQL, migration và RabbitMQ ở [README](../README.md), sau đó chạy API và Worker ở hai terminal. Gọi `POST /api/jobs`, rồi xem:

- Job: Pending → Queued sau publisher confirm → Processing sau Consumer transaction.
- JobLog: Created, Queued và ProcessingStarted.
- RabbitMQ Management UI: `fileflow.jobs` giảm Ready/Unacked sau Consumer ACK; message lỗi xuất hiện trong `fileflow.failed`.
- Worker logs: kết nối/phục hồi RabbitMQ, consumer registration, Job nhận thành công, duplicate và message gửi DLQ.

## Kiểm thử

Unit test kiểm tra validation, trạng thái xử lý, duplicate, ACK/NACK, malformed payload, retry ngắn ở trạng thái chưa sẵn sàng và lỗi handler. Việc xác minh ACK/DLQ, PostgreSQL transaction và broker recovery thực tế cần chạy RabbitMQ/PostgreSQL; báo cáo kiểm thử Giai đoạn 6 ghi nhận trạng thái môi trường.
