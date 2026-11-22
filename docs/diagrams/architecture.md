# Sơ đồ kiến trúc Giai đoạn 2–3

```mermaid
flowchart LR
    Client --> Api[ASP.NET Core API]
    Api --> App[Application services]
    App --> Repo[File repository]
    App --> Storage[File storage interface]
    Repo --> Db[(PostgreSQL / EF Core)]
    Storage --> Disk[storage/uploads]
```

API không trả về StoragePath hoặc StoredFileName. Tầng Application gọi interface, còn Infrastructure cung cấp PostgreSQL và filesystem implementation.
