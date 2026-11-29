using FileFlow.Application.DTOs;
using FileFlow.Domain.Entities;

namespace FileFlow.Application.Interfaces;

public interface IJobManagementService
{
    Task<JobDto> CreateAsync(CreateJobRequest request, CancellationToken cancellationToken);
    Task<PagedResult<JobListItemDto>> GetPageAsync(int page, int pageSize, JobStatus? status, JobType? jobType,
        Guid? fileId, string? search, bool newestFirst, CancellationToken cancellationToken);
    Task<JobDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<JobDto?> CancelAsync(Guid id, CancellationToken cancellationToken);
    Task<JobDto?> RetryAsync(Guid id, CancellationToken cancellationToken);
    Task<JobLogPageDto?> GetLogsAsync(Guid id, int page, int pageSize, CancellationToken cancellationToken);
}
