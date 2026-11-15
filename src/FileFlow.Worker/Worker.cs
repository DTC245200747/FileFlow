namespace FileFlow.Worker;

/// <summary>
/// Worker nền của FileFlow. Các consumer sẽ được bổ sung ở giai đoạn sau.
/// </summary>
public class Worker : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Giữ host hoạt động mà chưa xử lý công việc nào trong giai đoạn khởi tạo.
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
