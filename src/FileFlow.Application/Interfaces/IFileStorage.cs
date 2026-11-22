namespace FileFlow.Application.Interfaces;

/// <summary>Thao tác với tệp vật lý; Application không phụ thuộc cách lưu cụ thể.</summary>
public interface IFileStorage
{
    Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken);
    Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken);
    Task<string?> MoveToTrashAsync(string relativePath, CancellationToken cancellationToken);
    Task RestoreFromTrashAsync(string relativePath, string trashPath, CancellationToken cancellationToken);
    Task PurgeTrashAsync(string trashPath, CancellationToken cancellationToken);
    Task DeleteAsync(string relativePath, CancellationToken cancellationToken);
}
