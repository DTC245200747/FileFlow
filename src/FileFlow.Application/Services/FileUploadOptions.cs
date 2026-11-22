namespace FileFlow.Application.Services;

/// <summary>Cấu hình kiểm soát loại và dung lượng tệp tải lên.</summary>
public sealed class FileUploadOptions
{
    public const string SectionName = "FileUpload";
    public long MaxFileSizeBytes { get; set; } = 20 * 1024 * 1024;
    public Dictionary<string, string[]> AllowedContentTypesByExtension { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ["image/jpeg"],
        [".jpeg"] = ["image/jpeg"],
        [".png"] = ["image/png"],
        [".pdf"] = ["application/pdf"],
        [".txt"] = ["text/plain"],
        [".docx"] = ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"]
    };
}
