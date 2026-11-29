# ERD Job Management

```mermaid
erDiagram
    FILES ||--o{ JOBS : has
    JOBS ||--o{ JOB_LOGS : records
    JOBS ||--o{ JOB_RESULTS : produces
```

Chi tiết cột và chính sách khóa ngoại ở [database-design.md](../database-design.md).
