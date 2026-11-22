# Báo cáo kiểm thử Giai đoạn 2–3

Ngày kiểm thử: 22/11/2026. Môi trường: Windows 11, .NET SDK 10.0.403, runtime 10.0.14, PostgreSQL client/container command có trên máy nhưng Docker Engine không chạy; không có server lắng nghe cổng 5432.

## Lệnh đã chạy và kết quả

| Lệnh/kiểm tra | Kết quả thực tế |
|---|---|
| `dotnet restore FileFlow.slnx --source https://api.nuget.org/v3/index.json` | Thành công cho 7 project sau khi restore qua nuget.org |
| `dotnet build FileFlow.slnx --no-restore` | Thành công, 0 warning, 0 error |
| `dotnet test FileFlow.slnx --no-build` | 16 test thành công: 14 unit, 2 HTTP integration; 0 failed, 0 skipped |
| Tạo migration `InitialCreate` | Thành công; migration và model snapshot được tạo trong Infrastructure |
| `dotnet ef migrations has-pending-model-changes ...` | Thành công; không có thay đổi model chưa được ghi migration |
| `dotnet ef migrations script ...` | Thành công; tạo được SQL script dài 1,315 byte từ migration |
| `dotnet ef migrations list ...` | Đọc được migration `InitialCreate`, nhưng không thể xác định trạng thái pending/applied do không kết nối được `localhost:5432` |
| Chạy API và gọi `/swagger/v1/swagger.json` | Thành công; mô tả 3 route và upload `multipart/form-data` có trường binary `file` |
| Kết nối/áp dụng migration vào PostgreSQL | Chưa thực hiện được: PostgreSQL không chạy và Docker Engine không có pipe hoạt động |

## Các trường hợp đã kiểm tra

### Unit test

- Validator chấp nhận extension/MIME/size hợp lệ.
- Từ chối tệp rỗng, vượt giới hạn, extension không hỗ trợ và MIME không khớp.
- Tên lưu trữ có dạng Guid ngẫu nhiên và chỉ giữ extension.
- Storage từ chối path traversal, trả null với tệp vật lý bị thiếu, ghi đúng bytes và tính SHA-256 đúng.
- Khi repository mô phỏng lỗi lưu metadata, Application yêu cầu xóa tệp mới.
- Khi repository mô phỏng lỗi xóa metadata, trạng thái entity được khôi phục và storage được yêu cầu khôi phục tệp từ vùng tạm.

### HTTP integration test

Hai test chạy trên ASP.NET Core TestServer với `IFileManagementService` in-memory thay thế. Chúng xác nhận upload multipart, response 201, danh sách/tìm kiếm/phân trang, metadata, download, xóa mềm qua HTTP, 404 sau khi xóa và lỗi JSON 400 khi thiếu trường file.

Các test HTTP này không kết nối PostgreSQL và không xác nhận câu SQL/provider chạy với server thật. Các trường hợp size/extension/MIME được kiểm tra trực tiếp ở unit test validator thay vì qua database-backed API.

## Lỗi phát hiện và đã sửa

- Swagger ban đầu không sinh OpenAPI cho `IFormFile` có `[FromForm]`; bỏ annotation đó và xác nhận lại schema multipart có trường `file` dạng binary.
- EF Core transitive versions ban đầu không đồng nhất; pin EF Core/Relational/Design về 10.0.14 để build toàn solution sạch.
- Thêm bù trừ trạng thái entity trong bộ nhớ khi xóa metadata thất bại, cùng kiểm thử hồi phục.

## Chưa kiểm tra được / giới hạn

- Chưa chạy `dotnet ef database update`, kiểm tra bảng/index thực tế hoặc thêm/đọc/xóa metadata với PostgreSQL. Muốn kiểm tra cần khởi động Docker Desktop hoặc PostgreSQL, đặt `ConnectionStrings:FileFlow`, rồi chạy lệnh trong `docs/database-design.md`.
- Chưa chạy trọn vòng upload/download/delete với PostgreSQL thật và filesystem đồng thời. HTTP test dùng fake service; unit tests kiểm tra riêng validator, storage và bù trừ lỗi.
- MIME type được kiểm tra theo header request đối chiếu allowlist extension; chưa phân tích chữ ký byte để xác định định dạng thực.
- Chưa có Integration Test nối database riêng. Không sử dụng database cá nhân để chạy test.
