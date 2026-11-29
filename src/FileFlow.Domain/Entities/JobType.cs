namespace FileFlow.Domain.Entities;

/// <summary>Loại tác vụ được hỗ trợ; việc xử lý thật sẽ do Worker ở giai đoạn sau thực hiện.</summary>
public enum JobType
{
    ImageConvert,
    Thumbnail,
    ZipCompress
}
