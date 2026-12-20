using System.Text.Json;
using FileFlow.Api.DTOs;
using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Services;
using FileFlow.Application.Processing;
using FileFlow.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace FileFlow.Api.Controllers;

[ApiController]
[Route("api/jobs")]
public sealed class JobsController(IJobManagementService jobs, IJobResultService results) : ControllerBase
{
    /// <summary>Tạo Job đang chờ xử lý cho một tệp đã tải lên.</summary>
    [HttpPost]
    [ProducesResponseType<JobDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<JobDto>> Create([FromBody] CreateJobApiRequest request, CancellationToken cancellationToken)
    {
        var job = await jobs.CreateAsync(new CreateJobRequest(request.FileId, request.JobType,
            request.Parameters, request.Priority, HttpContext.TraceIdentifier), cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = job.Id }, job);
    }

    /// <summary>Liệt kê Job, có phân trang, tìm kiếm và lọc.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<JobListItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResponse<JobListItemDto>>> GetPage(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] JobStatus? status = null, [FromQuery] JobType? jobType = null,
        [FromQuery] Guid? fileId = null, [FromQuery] string? search = null,
        [FromQuery] bool newestFirst = true, CancellationToken cancellationToken = default)
    {
        var result = await jobs.GetPageAsync(page, pageSize, status, jobType, fileId, search, newestFirst, cancellationToken);
        return Ok(new PagedResponse<JobListItemDto>(result.Items, result.Page, result.PageSize, result.TotalCount));
    }

    /// <summary>Xem thông tin Job, tệp liên quan và lịch sử sự kiện.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<JobDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<JobDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.GetByIdAsync(id, cancellationToken);
        return job is null ? NotFound(new ApiErrorResponse("job_not_found", "Không tìm thấy Job.")) : Ok(job);
    }

    /// <summary>Hủy Job đang ở trạng thái Pending.</summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<JobDto>> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.CancelAsync(id, cancellationToken);
        return job is null ? NotFound(new ApiErrorResponse("job_not_found", "Không tìm thấy Job.")) : Ok(job);
    }

    /// <summary>Đưa Job Failed trở lại Pending nếu còn lượt thử lại.</summary>
    [HttpPost("{id:guid}/retry")]
    public async Task<ActionResult<JobDto>> Retry(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.RetryAsync(id, cancellationToken);
        return job is null ? NotFound(new ApiErrorResponse("job_not_found", "Không tìm thấy Job.")) : Ok(job);
    }

    /// <summary>Xem lịch sử Job theo thứ tự thời gian tăng dần.</summary>
    [HttpGet("{id:guid}/logs")]
    public async Task<ActionResult<JobLogPageDto>> GetLogs(Guid id, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var result = await jobs.GetLogsAsync(id, page, pageSize, cancellationToken);
        return result is null ? NotFound(new ApiErrorResponse("job_not_found", "Không tìm thấy Job.")) : Ok(result);
    }

    [HttpGet("{id:guid}/result")]
    public async Task<ActionResult<JobResultDto>> GetResult(Guid id, CancellationToken cancellationToken)
    {
        var result = await results.GetAsync(id, cancellationToken);
        return result is null ? NotFound(new ApiErrorResponse("job_result_not_found", "Job chưa có kết quả.")) : Ok(result);
    }

    [HttpGet("{id:guid}/result/download")]
    public async Task<IActionResult> DownloadResult(Guid id, CancellationToken cancellationToken)
    {
        var result = await results.OpenDownloadAsync(id, cancellationToken);
        return result is null ? NotFound(new ApiErrorResponse("job_result_not_found", "Job chưa có kết quả."))
            : File(result.Content, result.ContentType, Path.GetFileName(result.FileName));
    }

    [HttpGet("{id:guid}/completed")]
    public async Task<IActionResult> IsCompleted(Guid id, CancellationToken cancellationToken)
    {
        var completed = await results.IsCompletedAsync(id, cancellationToken);
        return completed is null ? NotFound(new ApiErrorResponse("job_not_found", "Không tìm thấy Job."))
            : Ok(new { jobId = id, completed });
    }
}

public sealed record CreateJobApiRequest(Guid FileId, JobType JobType, JsonElement? Parameters = null, int Priority = 0);
