# Transactional Outbox

## Vì sao cần Outbox

PostgreSQL và RabbitMQ không tham gia chung một transaction nguyên tử trong thiết kế này. Nếu API ghi Job rồi publish trực tiếp, một trong hai hệ thống có thể thành công trong khi hệ thống còn lại thất bại. FileFlow lưu Job, log `Created` và payload Outbox trong cùng `SaveChanges`/transaction PostgreSQL. Worker publisher chỉ đọc các bản ghi đã commit nên Job không bị mất khi broker tạm dừng.

## Trạng thái và retry

`OutboxMessages` giữ `MessageId`, `JobId`, loại và payload JSONB, thời điểm tạo/xử lý, trạng thái, số lần retry, lỗi an toàn, lease token và thời điểm hết lease. Unique index trên `MessageId` ngăn message trùng định danh; một Job có thể có nhiều Outbox message để hỗ trợ retry Job.

Publisher claim các bản ghi khả dụng bằng PostgreSQL `FOR UPDATE SKIP LOCKED` và lease, nhờ vậy nhiều instance không claim cùng message. Sau khi RabbitMQ publisher confirm:

1. Đánh dấu Outbox `Processed`.
2. Chuyển Job `Pending` sang `Queued`.
3. Ghi JobLog `Queued`.

Các cập nhật này nằm trong transaction PostgreSQL. Nếu publish lỗi, Job tiếp tục Pending, Outbox được thử lại với exponential backoff và giới hạn retry. Nếu tiến trình dừng sau broker confirm nhưng trước khi commit DB, lease hết hạn và message có thể được gửi lại. Vì vậy bảo đảm là at-least-once, không phải exactly-once; Consumer Giai đoạn 6 cần xử lý idempotent theo `MessageId`.

Job tạo lại qua API Retry nhận một Outbox message mới; các bản ghi cũ được giữ để có lịch sử. Outbox vượt giới hạn retry được giữ ở trạng thái Failed, không bị xóa.

## Phục hồi thủ công

Trước khi phục hồi, kiểm tra broker và logs, rồi xác định Outbox ID/MessageId. Có thể đưa một bản ghi Failed về Pending bằng SQL có điều kiện sau khi xử lý nguyên nhân:

```sql
UPDATE "OutboxMessages"
SET "Status" = 'Pending',
    "RetryCount" = 0,
    "ErrorMessage" = NULL,
    "AvailableAtUtc" = now(),
    "LockToken" = NULL,
    "LeaseExpiresAtUtc" = NULL
WHERE "Id" = '<outbox-guid>' AND "Status" = 'Failed';
```

Không xóa Outbox để khôi phục; payload lưu lại là nguồn gửi lại. Chỉ một trong các Outbox cho cùng Job nên được phục hồi sau khi xác minh trạng thái nghiệp vụ.

## Migration

Migration `AddTransactionalOutbox` thêm bảng và index mà không sửa/xóa bảng giai đoạn trước. Sau khi cấu hình PostgreSQL, xem SQL bằng `dotnet ef migrations script --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api`, rồi áp dụng bằng `dotnet ef database update --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api`.
