# Giai đoạn 7: Xử lý tệp

## Kiến trúc và luồng Worker

`IFileProcessor` là hợp đồng chung. `FileProcessorFactory` ánh xạ `JobType` sang `ImageConvertProcessor`, `ThumbnailProcessor` hoặc `ZipCompressProcessor`. `JobFileProcessingService` đọc Job và metadata file qua repository, gọi processor, lưu output vào `results/{jobId}/{random}.{extension}`, rồi ghi `JobResult`, trạng thái và JobLog trong một transaction PostgreSQL.

Consumer ACK sau khi transaction kết quả/trạng thái hoàn tất. Lỗi đầu vào hoặc lỗi xử lý được ghi thành `Failed` và ACK để tránh lặp poison message; API Retry tạo message Outbox mới. Lỗi không ghi được trạng thái tiếp tục bị reject sang Dead Letter Queue. Delivery lặp khi Job còn `Processing` được chạy lại; cập nhật hoàn tất có điều kiện và unique index trên `JobResults.JobId` bảo vệ khỏi bản ghi kết quả trùng. Không giả định delivery Exactly-once.

File đầu vào luôn được mở theo `StoragePath` lấy từ database và không bị sửa. Tên ZIP chỉ dùng basename của metadata file; không có đường dẫn máy chủ trong archive. Tệp kết quả chỉ được mở qua repository metadata và `IFileStorage`, không nhận đường dẫn từ request.

## Processor và Parameters

| JobType | Parameters | Quy tắc |
| --- | --- | --- |
| `ImageConvert` | `{ "format": "webp" }` | `format` nhận `jpeg`, `jpg`, `png`, `webp`; đầu vào phải là ảnh JPEG/PNG/WebP hợp lệ. |
| `Thumbnail` | `{ "width": 320, "height": 240 }` | Mặc định 320×320; mỗi chiều từ 1 đến 4096; giữ tỷ lệ và giới hạn ảnh nằm trong hộp yêu cầu. |
| `ZipCompress` | `{ "fileIds": ["guid-1", "guid-2"] }` | 1–100 Guid duy nhất; mọi file phải tồn tại và chưa xóa; tổng size metadata tối đa 100 MiB. |

Ảnh được xử lý bằng Magick.NET-Q8-AnyCPU 15.1.2 (Apache-2.0), có encoder JPEG/PNG/WebP. Ảnh vượt 100 triệu pixel bị từ chối. Dung lượng ảnh đầu vào tối đa 20 MiB theo giới hạn upload hiện tại. Output tối đa 100 MiB.

## Ví dụ tạo Job

```http
POST /api/jobs
Content-Type: application/json

{
  "fileId": "<uploaded-file-guid>",
  "jobType": "ImageConvert",
  "parameters": { "format": "webp" }
}
```

```json
{
  "fileId": "<uploaded-file-guid>",
  "jobType": "Thumbnail",
  "parameters": { "width": 320, "height": 240 }
}
```

```json
{
  "fileId": "<an-existing-file-guid>",
  "jobType": "ZipCompress",
  "parameters": { "fileIds": ["<file-guid-1>", "<file-guid-2>"] }
}
```

## API kết quả

- `GET /api/jobs/{id}/completed`: trả `{ "jobId": "...", "completed": true|false }` hoặc 404 nếu Job không tồn tại.
- `GET /api/jobs/{id}/result`: metadata kết quả, không trả StoragePath.
- `GET /api/jobs/{id}/result/download`: tải tệp nếu Job có JobResult; nếu chưa có kết quả trả 404.
- `GET /api/jobs/{id}` tiếp tục trả trạng thái Job và lỗi xử lý theo API đã có.

## Kiểm tra

```powershell
dotnet restore FileFlow.slnx
dotnet build FileFlow.slnx
dotnet test FileFlow.slnx
```

Integration tests hiện chạy qua TestServer. Cần PostgreSQL chạy và áp dụng migration để kiểm tra transaction repository thật; RabbitMQ cần thiết để kiểm tra delivery end-to-end.

## Giới hạn

- Hiện API không có xác thực/phân quyền người dùng hoặc tenancy. FileId được giới hạn vào các FileEntity còn hoạt động trong cùng hệ thống; phạm vi theo người dùng cần bổ sung khi có mô hình identity.
- Processor giữ nội dung đầu ra trong bộ nhớ, do đó giới hạn output 100 MiB và ZIP input tổng 100 MiB.
- Lỗi xử lý được lưu thành Failed để dùng endpoint Retry hiện hữu; lỗi hạ tầng không ghi được trạng thái được đưa sang DLQ. Chưa có retry tự động có backoff.
- Nếu process bị kill đột ngột sau khi lưu tệp và trước khi commit DB, có thể còn orphan file; cleanup chỉ chạy cho lỗi bắt được trong tiến trình.
