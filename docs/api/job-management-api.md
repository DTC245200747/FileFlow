# Job Management API

Base URL: `http://localhost:5161`. Enum request/response được biểu diễn bằng chuỗi. Lỗi có dạng `{ "code": "...", "message": "..." }`.

## Tạo Job

`POST /api/jobs` — trả `201 Created` và URL chi tiết.

```json
{
  "fileId": "a950f325-d0e4-41d6-b32f-32571df74819",
  "jobType": "Thumbnail",
  "parameters": { "width": 320, "height": 240 },
  "priority": 2
}
```

Job mới luôn `Pending`, retry count bằng 0. File không tồn tại hoặc đã xóa trả 404. JobType/Parameters/Priority không hợp lệ trả 400.

Response rút gọn:

```json
{
  "id": "b47b763b-3a91-4174-94ac-d1f501f8b432",
  "fileId": "a950f325-d0e4-41d6-b32f-32571df74819",
  "file": { "id": "a950f325-d0e4-41d6-b32f-32571df74819", "originalFileName": "sample.pdf" },
  "jobType": "Thumbnail",
  "status": "Pending",
  "parameters": { "width": 320, "height": 240 },
  "priority": 2,
  "retryCount": 0,
  "maxRetries": 3,
  "logs": [{ "eventType": "Created", "oldStatus": null, "newStatus": "Pending" }]
}
```

## Danh sách, tìm kiếm và lọc

`GET /api/jobs?page=1&pageSize=20&status=Pending&jobType=Thumbnail&fileId=<guid>&search=report&newestFirst=true`

Các filter đều tùy chọn. `search` khớp tên file, không phân biệt hoa thường. `pageSize` từ 1 đến 100. Response có `items`, `page`, `pageSize`, `totalCount`; mỗi dòng chỉ trả metadata công khai của file và Job.

## Chi tiết và log

- `GET /api/jobs/{id}` trả Job, metadata file liên quan và log theo thời gian.
- `GET /api/jobs/{id}/logs?page=1&pageSize=50` trả log có phân trang theo thời gian tăng dần.
- Không tìm thấy Job trả 404 (`job_not_found`).

## Hủy và retry

- `POST /api/jobs/{id}/cancel` hủy Job Pending; trạng thái khác trả 409 `invalid_job_transition`.
- `POST /api/jobs/{id}/retry` chỉ retry Job Failed. RetryCount phải nhỏ hơn MaxRetries; hết lượt trả 409 `max_retries_exceeded`.

Hai endpoint không nhận status từ client. Retry chỉ đưa Job về Pending, không tự xử lý file.

## Cấu hình

`Jobs:DefaultMaxRetries` đặt số lượt retry tối đa cho Job mới (mặc định 3). Thay đổi bằng appsettings theo môi trường hoặc biến môi trường `Jobs__DefaultMaxRetries`.
