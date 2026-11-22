namespace FileFlow.Application.Services;

public enum FileUploadValidationError
{
    None,
    Empty,
    InvalidFileName,
    TooLarge,
    UnsupportedExtension,
    UnsupportedContentType
}

/// <summary>Kiểm tra metadata trước khi nội dung được ghi xuống ổ đĩa.</summary>
public sealed class FileUploadValidator(FileUploadOptions options)
{
    public FileUploadValidationError Validate(string fileName, string? contentType, long sizeBytes)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255)
            return FileUploadValidationError.InvalidFileName;
        if (sizeBytes <= 0) return FileUploadValidationError.Empty;
        if (sizeBytes > options.MaxFileSizeBytes) return FileUploadValidationError.TooLarge;

        var extension = Path.GetExtension(fileName);
        if (!options.AllowedContentTypesByExtension.TryGetValue(extension, out var allowedTypes))
            return FileUploadValidationError.UnsupportedExtension;

        if (string.IsNullOrWhiteSpace(contentType) ||
            !allowedTypes.Contains(contentType.Trim(), StringComparer.OrdinalIgnoreCase))
            return FileUploadValidationError.UnsupportedContentType;

        return FileUploadValidationError.None;
    }
}
