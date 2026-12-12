# Tích hợp RabbitMQ

## Vai trò trong FileFlow

RabbitMQ là message broker: API và thành phần xử lý nền có thể giao tiếp qua message mà không cần xử lý file trong cùng HTTP request. API ghi nhận Job nhanh chóng; Outbox Publisher chạy nền và chuyển các message đã lưu sang RabbitMQ. Consumer Giai đoạn 6 nhận Job từ queue và chuyển sang Processing sau khi cập nhật PostgreSQL.

Topology được khai báo tập trung tại `RabbitMqTopologyInitializer` và có thể khai báo lại an toàn:

| Thành phần | Giá trị | Vai trò |
| --- | --- | --- |
| Exchange | `fileflow.exchange` (direct, durable) | Nhận message từ publisher và định tuyến theo routing key |
| Queue | `fileflow.jobs` (durable) | Giữ công việc chờ Consumer |
| Routing key | `file.process` | Kết nối message xử lý file với queue công việc |
| Dead Letter Exchange | `fileflow.dlx` (direct, durable) | Đích định tuyến message bị từ chối/hết hạn trong các giai đoạn có Consumer |
| Dead Letter Queue | `fileflow.failed` (durable) | Giữ message dead-letter để kiểm tra |
| Dead Letter Routing Key | `file.process.failed` | Định tuyến dead-letter đến queue lỗi |

Message được đánh dấu persistent và queue/exchange durable để broker có thể khôi phục chúng sau khi khởi động lại (cần cấu hình lưu trữ bền vững của broker). Consumer dùng `PrefetchCount` để giới hạn delivery chưa ACK; `ConsumerConcurrency` giới hạn số callback xử lý song song.

## Publisher và xác nhận

`RabbitMqConnectionProvider` quản lý một connection dài hạn, bật automatic recovery và khởi tạo topology. `RabbitMqMessagePublisher` mở channel riêng cho từng lần publish, bật publisher confirms, gửi persistent JSON với `mandatory: true`, rồi chỉ hoàn tất khi client nhận xác nhận từ broker. Channel không được chia sẻ giữa các lần publish đồng thời. Outbox chỉ chuyển sang Processed sau xác nhận này; lỗi hoặc timeout được lưu để thử lại.

## Chạy RabbitMQ bằng Docker Compose

Trong PowerShell tại thư mục gốc repo:

```powershell
Copy-Item .env.example .env
# Đổi RABBITMQ_DEFAULT_USER và RABBITMQ_DEFAULT_PASS trong .env trước khi chạy.
docker compose up -d rabbitmq
docker compose ps
```

Management UI: `http://localhost:15672`; AMQP: `localhost:5672`. Đăng nhập bằng giá trị trong `.env`. Không commit `.env`; chỉ `.env.example` chứa giá trị mẫu. Nếu chạy ứng dụng ngoài Docker, cấu hình credentials bằng User Secrets hoặc environment variables:

```powershell
dotnet user-secrets set "RabbitMQ:UserName" "<user>" --project src/FileFlow.Api
dotnet user-secrets set "RabbitMQ:Password" "<password>" --project src/FileFlow.Api
dotnet user-secrets set "RabbitMQ:UserName" "<user>" --project src/FileFlow.Worker
dotnet user-secrets set "RabbitMQ:Password" "<password>" --project src/FileFlow.Worker
```

Các thiết lập không nhạy cảm như host/port/exchange nằm trong appsettings. Khi chạy API và Worker trong container cùng compose network, thay host `localhost` bằng tên service `rabbitmq`; cấu hình compose hiện chỉ khởi chạy broker.

Khởi chạy API và Worker ở hai terminal riêng:

```powershell
dotnet run --project src/FileFlow.Api
dotnet run --project src/FileFlow.Worker
```

PostgreSQL phải được cấu hình và migration `AddTransactionalOutbox` phải được áp dụng trước. Worker poll Outbox và consume queue; API không publish message trực tiếp. Gửi `POST /api/jobs`, sau đó theo dõi trạng thái Job, Outbox và queue trong Management UI. `GET /health` trên API kiểm tra API, PostgreSQL và RabbitMQ; HTTP 200 khi các dependency dùng được, nếu không trả 503 cùng trạng thái từng dependency.

## Theo dõi

Trong Management UI, xem `Exchanges` để xác nhận exchange/binding; `Queues` để xem Ready/Unacked, số Consumers và queue `fileflow.failed`; `Connections`/`Channels` để kiểm tra kết nối. Message bị từ chối với `requeue: false` được Dead Letter Exchange định tuyến tới DLQ. Outbox vượt số lần retry vẫn được giữ ở trạng thái Failed trong PostgreSQL để phục hồi thủ công theo [tài liệu Outbox](outbox-pattern.md).

## Luồng tổng thể

```mermaid
flowchart LR
    Client --> API[FileFlow API]
    API -->|Job + Outbox trong một transaction| DB[(PostgreSQL)]
    DB --> Publisher[Outbox Publisher trong Worker]
    Publisher -->|persistent message + confirm| Exchange[Direct exchange<br/>fileflow.exchange]
    Exchange -->|file.process| Queue[(fileflow.jobs)]
    Queue --> Consumer[Consumer Giai đoạn 6]
    Consumer -->|Queued → Processing + JobLog| DB
    Consumer -. xử lý file Giai đoạn 7 .-> Future[Worker xử lý Job]
    Queue -. dead-letter .-> DLX[Exchange fileflow.dlx]
    DLX --> DLQ[(fileflow.failed)]
```

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant D as PostgreSQL
    participant W as Outbox Publisher
    participant R as RabbitMQ
    participant X as Consumer
    C->>A: POST /api/jobs
    A->>D: Lưu Job Pending + JobLog + Outbox
    D-->>A: Transaction commit
    A-->>C: Job Pending
    W->>D: Claim Outbox bằng lease
    W->>R: Publish persistent message
    R-->>W: Publisher confirm
    W->>D: Outbox Processed, Job Queued, ghi JobLog
    R-->>X: Deliver FileProcessingMessage
    X->>D: Kiểm tra MessageId, Job và File
    D-->>X: Chuyển Queued → Processing + JobLog
    X->>R: Manual ACK
```

## Phạm vi

Giai đoạn 6 đã thêm Consumer và chỉ nhận Job sang Processing. Chưa xử lý nội dung file, hoàn tất Job, tạo thumbnail/ZIP, frontend hay SignalR. Xem [Worker và Consumer](worker-consumer.md), [Message Contract](message-contract.md) và [Transactional Outbox](outbox-pattern.md).
