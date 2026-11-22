# File Management API

Base URL khi chạy profile HTTP: `http://localhost:5161`. Swagger UI ở `/swagger`.

Mọi lỗi dùng JSON `{ "code": "...", "message": "..." }`. Lỗi hệ thống không trả stack trace. Upload cho phép `.jpg`, `.jpeg`, `.png`, `.pdf`, `.txt`, `.docx` và so khớp MIME type theo `FileUpload:AllowedContentTypesByExtension`.

## Upload

`POST /api/files`, `multipart/form-data`, trường `file`.

```powershell
curl.exe -X POST "http://localhost:5161/api/files" -F "file=@C:\temp\sample.pdf;type=application/pdf"
```

Trả `201 Created`, `Location` trỏ tới metadata:

```json
{
  "id": "d1bcac05-cf41-46d7-a9dc-9be673319685",
  "originalFileName": "sample.pdf",
  "extension": ".pdf",
  "contentType": "application/pdf",
  "sizeBytes": 1234,
  "checksumSha256": "...64 ký tự hex...",
  "createdAtUtc": "2026-11-22T10:00:00Z",
  "updatedAtUtc": null
}
```

Tệp rỗng hoặc request không hợp lệ trả 400; vượt giới hạn trả 413; extension/MIME type không cho phép trả 415. Tên lưu trữ luôn do server sinh.

## Danh sách và tìm kiếm

`GET /api/files?page=1&pageSize=20&search=sample&newestFirst=true`. `page` bắt đầu từ 1; `pageSize` giới hạn 1–100; tìm kiếm không phân biệt hoa thường. Chỉ trả metadata, không có đường dẫn storage.

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 0
}
```

## Chi tiết

`GET /api/files/{id}` trả metadata hoặc 404. Id sai định dạng trả 400.

## Download

`GET /api/files/{id}/download` trả nội dung với MIME type và tên gốc an toàn. Metadata không tồn tại hoặc tệp vật lý đã mất trả 404. Đường dẫn lấy từ database được kiểm tra nằm bên trong storage root; client không thể truyền đường dẫn.

## Xóa

`DELETE /api/files/{id}` trả 204 khi xóa mềm metadata và xóa nội dung khỏi storage; tệp đã xóa không xuất hiện trong danh sách và không tải xuống được. Không tìm thấy trả 404. Tệp vật lý được chuyển tạm để khôi phục nếu cập nhật database thất bại.

## Mã lỗi thường gặp

| HTTP | code thường gặp | Ý nghĩa |
|---|---|---|
| 400 | `file_required`, `empty_file`, `invalid_id`, `invalid_pagination` | Request thiếu/sai dữ liệu |
| 404 | `file_not_found` | Không có metadata hoặc tệp vật lý không còn |
| 413 | `file_too_large` | Vượt giới hạn cấu hình |
| 415 | `unsupported_extension`, `unsupported_content_type` | Extension hoặc MIME không được phép |
| 500 | `database_error`, `internal_server_error` | Lỗi hạ tầng; chi tiết chỉ ghi log server |

Swagger UI của API hỗ trợ thử form multipart trực tiếp.
