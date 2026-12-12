# Thiết kế database FileFlow

FileFlow dùng PostgreSQL. Nội dung file nằm trên filesystem; database lưu metadata và trạng thái xử lý. `InitialCreate` được giữ nguyên; các migration sau bổ sung Job và Outbox. Giai đoạn 6 không thêm bảng hoặc migration mới.

## Bảng

- `Files`: metadata file và cờ xóa mềm `IsDeleted`.
- `Jobs`: FileId, JobType, Status, JSONB Parameters, Priority, số lần retry, lỗi an toàn và các mốc thời gian.
- `JobLogs`: sự kiện tạo, hủy, retry và lịch sử trạng thái theo Job.
- `JobResults`: cấu trúc metadata đầu ra dự kiến cho giai đoạn xử lý tương lai; Giai đoạn 4 không ghi kết quả giả.
- `OutboxMessages`: payload message, MessageId, trạng thái publish, retry và lease của Outbox Publisher. Một Job có thể liên kết nhiều Outbox message qua các lần retry.

Enum `JobType` và `JobStatus` được lưu thành chuỗi varchar để thêm giá trị mới mà không phụ thuộc mã số enum. `Parameters` lưu dưới dạng PostgreSQL `jsonb`.

Các khóa ngoại dùng `RESTRICT`: Job tham chiếu File không bị xóa vật lý, JobLogs/JobResults không bị xóa dây chuyền khi xóa Job. Hiện không có API xóa Job. File được xóa mềm nên lịch sử Job vẫn truy vấn được; API tạo Job từ chối File đã xóa.

Index: `Jobs(FileId)`, `Jobs(Status, CreatedAtUtc)`, `Jobs(JobType, CreatedAtUtc)`, `JobLogs(JobId, CreatedAtUtc)`, `JobResults(JobId)`, `OutboxMessages(MessageId)` unique, `OutboxMessages(Status, AvailableAtUtc, CreatedAtUtc)`, `OutboxMessages(JobId)`.

## ERD

```mermaid
erDiagram
    FILES ||--o{ JOBS : has
    JOBS ||--o{ JOB_LOGS : records
    JOBS ||--o{ JOB_RESULTS : produces
    JOBS ||--o{ OUTBOX_MESSAGES : publishes
    FILES {
        uuid Id PK
        varchar OriginalFileName
        boolean IsDeleted
    }
    JOBS {
        uuid Id PK
        uuid FileId FK
        varchar JobType
        varchar Status
        jsonb Parameters
        integer Priority
        integer RetryCount
        integer MaxRetries
        varchar ErrorCode
        varchar ErrorMessage
        timestamptz CreatedAtUtc
        timestamptz UpdatedAtUtc
        timestamptz StartedAtUtc
        timestamptz CompletedAtUtc
    }
    JOB_LOGS {
        uuid Id PK
        uuid JobId FK
        varchar EventType
        varchar OldStatus
        varchar NewStatus
        varchar Message
        timestamptz CreatedAtUtc
    }
    JOB_RESULTS {
        uuid Id PK
        uuid JobId FK
        varchar ResultFileName
        varchar StoragePath
        varchar ContentType
        bigint SizeBytes
        timestamptz CreatedAtUtc
    }
    OUTBOX_MESSAGES {
        uuid Id PK
        uuid MessageId UK
        uuid JobId FK
        varchar MessageType
        jsonb Payload
        varchar Status
        integer RetryCount
        timestamptz CreatedAtUtc
        timestamptz ProcessedAtUtc
    }
```

## Tạo và áp dụng migration

Tool manifest giữ phiên bản EF CLI phù hợp trong repo:

```powershell
dotnet tool restore
dotnet ef database update --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api
```

Lệnh trên áp dụng migration chưa chạy; không xóa database. Cấu hình connection string qua User Secrets `ConnectionStrings:FileFlow` hoặc biến môi trường `ConnectionStrings__FileFlow`. Không đưa mật khẩu vào `appsettings.json` hay Git.

Migration Giai đoạn 4: `20261129064115_AddJobManagement`. Có thể xem SQL trước khi áp dụng:

```powershell
dotnet ef migrations script --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api
```

## Trạng thái database trong lần triển khai

Migration được sinh từ EF model và gồm đúng các bảng `Jobs`, `JobLogs`, `JobResults` cùng khóa ngoại/index tương ứng. Không có PostgreSQL lắng nghe tại `localhost:5432` trong môi trường triển khai, nên migration chưa được áp dụng hoặc kiểm tra trên database thực tế. Chạy lệnh `database update` sau khi cấu hình PostgreSQL.
