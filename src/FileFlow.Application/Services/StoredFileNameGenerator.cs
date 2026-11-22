namespace FileFlow.Application.Services;

/// <summary>Tạo tên lưu trữ không chứa dữ liệu do người dùng kiểm soát.</summary>
public static class StoredFileNameGenerator
{
    public static string Create(string extension) => $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
}
