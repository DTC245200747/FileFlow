# Quản lý Job

Giai đoạn 4 quản lý yêu cầu xử lý file và trạng thái trong PostgreSQL. Giai đoạn này không xử lý nội dung file, không gửi message và không chạy Worker.

## Quy trình tạo

1. Client gửi `FileId`, `JobType`, Parameters tùy chọn và Priority.
2. Application kiểm tra JobType, JSON object, Priority và file chưa bị xóa mềm.
3. Job được lưu ở `Pending`, `RetryCount = 0`; `MaxRetries` lấy từ `Jobs:DefaultMaxRetries` (mặc định 3).
4. Job và sự kiện `Created` trong JobLogs được lưu cùng lần `SaveChanges`.

Priority mặc định là 0 và được giới hạn từ -10 đến 10. Parameters chỉ nhận JSON object tối đa 4000 ký tự. Chưa áp dụng schema tham số riêng theo JobType vì các loại tác vụ hiện mới được khai báo, chưa xử lý.

## Trạng thái

```mermaid
stateDiagram-v2
    [*] --> Pending: Tạo Job
    Pending --> Cancelled: Người dùng hủy
    Failed --> Pending: Người dùng retry còn lượt
    Pending --> Queued: Giai đoạn 5 / RabbitMQ
    Queued --> Processing: Giai đoạn 6 / Worker
    Processing --> Completed: Worker hoàn tất
    Processing --> Failed: Worker báo lỗi
```

API Giai đoạn 4 chỉ cho phép `Pending → Cancelled` và `Failed → Pending`. Các đường chuyển tương lai là định hướng kiến trúc, chưa có API, publisher hay Worker thực hiện. Không cho phép client gửi status để tự đặt trạng thái. Retry tăng RetryCount, xóa ErrorCode/ErrorMessage và mốc bắt đầu/kết thúc cũ; vượt MaxRetries trả 409.

Mỗi Job mới, lần hủy và lần retry đều ghi JobLog với loại sự kiện, trạng thái cũ/mới, thông điệp không chứa dữ liệu nhạy cảm và UTC timestamp.

## Tài liệu liên quan

- [API Job](api/job-management-api.md)
- [Thiết kế database](database-design.md)
- [ERD](diagrams/jobs-erd.md)
- [Sơ đồ trạng thái](diagrams/job-state.md)
- [Báo cáo kiểm thử Giai đoạn 4](report/phase-4-testing.md)
