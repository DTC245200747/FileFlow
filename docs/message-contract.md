# Message Contract

`FileProcessingMessage` là hợp đồng JSON độc lập với HTTP DTO và entity database. API lưu JSON contract trong Outbox; Outbox Publisher deserialize rồi gửi nguyên metadata sang RabbitMQ. Không gửi nội dung file, đường dẫn lưu trữ hay thông tin đăng nhập.

| Trường | Kiểu | Ý nghĩa |
| --- | --- | --- |
| `Version` | integer | Phiên bản contract; hiện tại là `1` |
| `MessageId` | Guid | Định danh duy nhất, dùng cho trace và xử lý idempotent |
| `JobId` | Guid | Định danh Job trong FileFlow |
| `FileId` | Guid | Định danh metadata file; Consumer đối chiếu với File gắn với Job |
| `JobType` | enum dạng chuỗi trong JSON | Loại tác vụ, hiện được khai báo trong Domain |
| `Parameters` | object JSON tùy chọn | Tham số nghiệp vụ đã kiểm tra; không chứa nội dung file |
| `CreatedAtUtc` | ISO-8601 UTC | Thời gian tạo thông điệp |
| `CorrelationId` | string tùy chọn | Liên kết log với request gốc |

Ví dụ:

```json
{
  "version": 1,
  "messageId": "f74fd99c-f76f-4f66-8df2-f4127ec141ce",
  "jobId": "a0a9a42e-3d0b-42ef-955a-a6ef4fb49617",
  "fileId": "a950f325-d0e4-41d6-b32f-32571df74819",
  "jobType": "Thumbnail",
  "parameters": { "width": 320 },
  "createdAtUtc": "2026-12-06T07:00:00Z",
  "correlationId": "request-trace-id"
}
```

`MessageId` cũng được đặt trong AMQP properties cùng `ContentType=application/json`, contract version và Job ID. Consumer đối chiếu MessageId với Outbox đã Processed trước khi chuyển Job sang Processing. Khi thay đổi schema, tăng `Version` và giữ khả năng tương thích cho Consumer đang triển khai. RabbitMQ giao nhận at-least-once; Consumer dùng MessageId cùng trạng thái Job để bỏ qua delivery trùng.
