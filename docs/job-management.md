# Quản lý Job

Giai đoạn 4 xây dựng API quản lý Job; Giai đoạn 5 thêm Outbox/publisher và Giai đoạn 6 thêm Consumer. Worker hiện chỉ nhận Job sang Processing; chưa xử lý nội dung file.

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
    Queued --> Processing: Giai đoạn 6 / Consumer tiếp nhận
    Processing --> Completed: Giai đoạn 7 / Processor
    Processing --> Failed: Giai đoạn 7 / Processor
```

API Giai đoạn 4 chỉ cho phép `Pending → Cancelled` và `Failed → Pending`; publisher Giai đoạn 5 thực hiện `Pending → Queued` sau broker confirm; Consumer Giai đoạn 6 thực hiện nguyên tử `Queued → Processing` và ghi JobLog. Các trạng thái Completed/Failed do xử lý file thuộc Giai đoạn 7. Không cho phép client gửi status để tự đặt trạng thái. Retry tăng RetryCount, xóa ErrorCode/ErrorMessage và mốc bắt đầu/kết thúc cũ; vượt MaxRetries trả 409.

Mỗi Job mới, lần hủy và lần retry đều ghi JobLog với loại sự kiện, trạng thái cũ/mới, thông điệp không chứa dữ liệu nhạy cảm và UTC timestamp.

## Tài liệu liên quan

- [API Job](api/job-management-api.md)
- [Thiết kế database](database-design.md)
- [ERD](diagrams/jobs-erd.md)
- [Sơ đồ trạng thái](diagrams/job-state.md)
- [Worker và Consumer](worker-consumer.md)
- [Báo cáo kiểm thử Giai đoạn 4](report/phase-4-testing.md)
