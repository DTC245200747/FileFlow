# ERD Giai đoạn 2

```mermaid
erDiagram
    FILES {
        uuid Id PK
        varchar OriginalFileName
        varchar StoredFileName UK
        varchar Extension
        varchar ContentType
        bigint SizeBytes
        varchar StoragePath
        char ChecksumSha256
        timestamptz CreatedAtUtc
        timestamptz UpdatedAtUtc
        boolean IsDeleted
    }
```

Ở giai đoạn hiện tại chưa có quan hệ bảng vì chỉ có bảng `Files`. Các job tương lai có thể tham chiếu `Files.Id`.
