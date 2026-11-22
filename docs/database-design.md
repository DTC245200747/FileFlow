# Thiết kế database và PostgreSQL

## Quyết định thiết kế

Bảng `Files` chỉ lưu metadata. Nội dung tệp ở `storage/uploads` để database không phình to và có thể thay tầng storage về sau. `Id` là Guid do ứng dụng tạo; tên lưu trữ là Guid ngẫu nhiên kèm extension đã được allowlist xác nhận. `StoragePath` chỉ là đường dẫn tương đối như `uploads/abc.pdf`, không phụ thuộc thư mục cá nhân. SHA-256 cho phép nhận diện và kiểm tra tính toàn vẹn.

Các index hỗ trợ tra cứu tên gốc, chống trùng tên lưu trữ và lấy danh sách theo trạng thái xóa/thời điểm. `IsDeleted` cho phép xóa mềm; unique tên lưu trữ vẫn an toàn vì tên được tạo ngẫu nhiên. Thiết kế hiện chỉ tạo bảng Files. Các bảng Job tương lai có thể tham chiếu Files bằng Guid nhưng chưa được tạo.

| Trường | Kiểu PostgreSQL | Ghi chú |
|---|---|---|
| Id | uuid | Khóa chính |
| OriginalFileName | varchar(255) | Tên gốc đã loại bỏ đường dẫn và ký tự điều khiển |
| StoredFileName | varchar(100) | Tên Guid do server tạo; unique |
| Extension | varchar(20) | Extension đã kiểm tra |
| ContentType | varchar(255) | MIME type phải khớp allowlist cấu hình |
| SizeBytes | bigint | Kích thước nội dung |
| StoragePath | varchar(512) | Đường dẫn tương đối dưới storage root |
| ChecksumSha256 | char(64) | SHA-256 dạng hex thường |
| CreatedAtUtc | timestamp with time zone | UTC |
| UpdatedAtUtc | timestamp with time zone, nullable | Được đặt khi xóa mềm |
| IsDeleted | boolean | Mặc định false |

Sơ đồ: [ERD Files](diagrams/files-erd.md). `OriginalFileName` dùng giới hạn 255 ký tự; `CreatedAtUtc` lưu UTC; nội dung tệp không nằm trong database.

## Chạy PostgreSQL bằng Docker trên Windows

Mở Docker Desktop để khởi động Docker Engine. Sau đó tạo volume bền vững và container:

```powershell
docker volume create fileflow-postgres-data
docker run --name fileflow-postgres `
  -e POSTGRES_DB=fileflow_db `
  -e POSTGRES_USER=fileflow_user `
  -e POSTGRES_PASSWORD=THAY_BANG_MAT_KHAU_CUA_BAN `
  -p 5432:5432 `
  -v fileflow-postgres-data:/var/lib/postgresql/data `
  -d postgres:17
```

Thay giá trị mật khẩu mẫu bằng mật khẩu tự chọn. Không commit mật khẩu hoặc đưa mật khẩu thật vào tài liệu.

## Cấu hình connection string

`appsettings.json` có thông tin host/database/user mặc định, không chứa password. Đặt chuỗi đầy đủ bằng User Secrets (khuyến nghị khi phát triển):

```powershell
dotnet user-secrets set "ConnectionStrings:FileFlow" "Host=localhost;Port=5432;Database=fileflow_db;Username=fileflow_user;Password=MAT_KHAU_CUA_BAN" --project src/FileFlow.Api
```

`UserSecretsId` đã được khai báo cho API trong project. EF design-time factory cũng đọc User Secrets của API khi chạy migration. Hoặc đặt biến môi trường `ConnectionStrings__FileFlow` trước khi chạy API/EF CLI; biến môi trường được ưu tiên hơn User Secrets.

Giới hạn upload mặc định là 20 MiB. Điều chỉnh `FileUpload:MaxFileSizeBytes` và `FileUpload:AllowedContentTypesByExtension` trong cấu hình. MIME type được so khớp với extension; đây là kiểm tra metadata request, không phải phân tích byte sâu định dạng tài liệu.

Storage mặc định là `../../storage` tính từ content root của API, tức thư mục `storage/` ở repo. Có thể đặt `FileStorage:RootPath` thành đường dẫn tương đối phù hợp môi trường triển khai.

## Tạo và áp dụng migration

Tool manifest giữ phiên bản EF CLI phù hợp trong repo:

```powershell
dotnet tool restore
dotnet ef migrations add InitialCreate --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api --output-dir Persistence/Migrations
dotnet ef database update --project src/FileFlow.Infrastructure --startup-project src/FileFlow.Api
```

Migration `InitialCreate` được commit cùng source. Lệnh `database update` chỉ tạo/cập nhật schema theo migration; không xóa database. Không chạy lệnh này trên database có dữ liệu quan trọng trước khi kiểm tra connection string.

## ERD

Hiện chỉ có `Files`; chưa có bảng Jobs hoặc bảng kết quả.
