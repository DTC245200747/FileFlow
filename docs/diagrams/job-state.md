# Job State Diagram

```mermaid
stateDiagram-v2
    [*] --> Pending: Tạo
    Pending --> Cancelled: Hủy qua API
    Failed --> Pending: Retry qua API
    Pending --> Queued: Giai đoạn 5
    Queued --> Processing: Giai đoạn 6
    Processing --> Completed: Giai đoạn 7 processor
    Processing --> Failed: Giai đoạn 7 processor
```

API Giai đoạn 4 thực hiện Pending → Cancelled và Failed → Pending. Publisher Giai đoạn 5 thực hiện Pending → Queued sau broker confirm. Consumer Giai đoạn 6 nhận Queued → Processing và ghi JobLog. Completed/Failed chờ xử lý file ở Giai đoạn 7.
