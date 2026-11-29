# Job State Diagram

```mermaid
stateDiagram-v2
    [*] --> Pending: Tạo
    Pending --> Cancelled: Hủy qua API
    Failed --> Pending: Retry qua API
    Pending --> Queued: Giai đoạn 5
    Queued --> Processing: Giai đoạn 6
    Processing --> Completed: Worker
    Processing --> Failed: Worker
```

Chỉ hai chuyển trạng thái đầu tiên được thực hiện trong Giai đoạn 4. Các bước còn lại dành cho tích hợp tương lai.
