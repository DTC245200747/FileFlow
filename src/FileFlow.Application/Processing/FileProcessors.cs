using System.IO.Compression;
using System.Text.Json;
using FileFlow.Application.Processing;
using FileFlow.Domain.Entities;
using ImageMagick;

namespace FileFlow.Application.Processing;

public sealed class ImageConvertProcessor : IFileProcessor
{
    private static readonly IReadOnlyDictionary<string, (MagickFormat Format, string ContentType)> Formats =
        new Dictionary<string, (MagickFormat, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["jpeg"] = (MagickFormat.Jpeg, "image/jpeg"), ["jpg"] = (MagickFormat.Jpeg, "image/jpeg"),
            ["png"] = (MagickFormat.Png, "image/png"), ["webp"] = (MagickFormat.WebP, "image/webp")
        };

    public JobType JobType => JobType.ImageConvert;

    public async Task<ProcessedFile> ProcessAsync(FileProcessingContext context, CancellationToken cancellationToken)
    {
        var input = RequireSingleFile(context);
        var extension = GetString(context.Parameters, "format")?.TrimStart('.').ToLowerInvariant();
        if (extension is null || !Formats.TryGetValue(extension, out var target))
            throw new FileProcessingException("unsupported_output_format", "format phải là jpeg, png hoặc webp.");
        await using var stream = await context.Storage.OpenReadAsync(input.StoragePath, cancellationToken)
            ?? throw new FileProcessingException("input_missing", "Không tìm thấy tệp đầu vào trong Storage.");
        using var image = LoadImage(stream);
        EnsureSupported(image);
        image.Format = target.Format;
        using var output = new MemoryStream();
        await image.WriteAsync(output, cancellationToken);
        return new ProcessedFile(output.ToArray(), BuildName(input.OriginalFileName, extension), target.ContentType);
    }

    internal static ProcessingFile RequireSingleFile(FileProcessingContext context) => context.Files.Count == 1
        ? context.Files[0] : throw new FileProcessingException("invalid_input", "Tác vụ yêu cầu đúng một tệp đầu vào.");

    internal static void EnsureSupported(IMagickImage<byte> image)
    {
        if (image.Format is not (MagickFormat.Jpeg or MagickFormat.Png or MagickFormat.WebP))
            throw new FileProcessingException("unsupported_input_format", "Chỉ hỗ trợ ảnh JPEG, PNG và WebP.");
        if (image.Width == 0 || image.Height == 0 || (ulong)image.Width * image.Height > 100_000_000)
            throw new FileProcessingException("image_dimensions_invalid", "Kích thước ảnh vượt giới hạn xử lý.");
    }

    internal static MagickImage LoadImage(Stream stream)
    {
        try { return new MagickImage(stream); }
        catch (MagickException)
        {
            throw new FileProcessingException("unsupported_input_format", "Tệp đầu vào không phải ảnh JPEG, PNG hoặc WebP hợp lệ.");
        }
    }

    internal static string? GetString(string? json, string name)
    {
        if (json is null) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
        }
        catch (JsonException) { throw new FileProcessingException("invalid_parameters", "Parameters không phải JSON hợp lệ."); }
    }

    internal static string BuildName(string originalName, string suffix) =>
        $"{Path.GetFileNameWithoutExtension(Path.GetFileName(originalName))}.{suffix}";
}

public sealed class ThumbnailProcessor : IFileProcessor
{
    public JobType JobType => JobType.Thumbnail;

    public async Task<ProcessedFile> ProcessAsync(FileProcessingContext context, CancellationToken cancellationToken)
    {
        var input = ImageConvertProcessor.RequireSingleFile(context);
        var width = GetDimension(context.Parameters, "width", 320);
        var height = GetDimension(context.Parameters, "height", 320);
        if (width is < 1 or > 4096 || height is < 1 or > 4096)
            throw new FileProcessingException("invalid_dimensions", "width và height phải nằm trong khoảng 1–4096.");
        await using var stream = await context.Storage.OpenReadAsync(input.StoragePath, cancellationToken)
            ?? throw new FileProcessingException("input_missing", "Không tìm thấy tệp đầu vào trong Storage.");
        using var image = ImageConvertProcessor.LoadImage(stream);
        ImageConvertProcessor.EnsureSupported(image);
        image.Resize(new MagickGeometry($"{width}x{height}>"));
        var extension = image.Format switch { MagickFormat.Jpeg => "jpg", MagickFormat.Png => "png", _ => "webp" };
        using var output = new MemoryStream();
        await image.WriteAsync(output, cancellationToken);
        return new ProcessedFile(output.ToArray(), ImageConvertProcessor.BuildName(input.OriginalFileName, $"thumb.{extension}"),
            extension == "jpg" ? "image/jpeg" : $"image/{extension}");
    }

    private static int GetDimension(string? json, string name, int fallback)
    {
        if (json is null) return fallback;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty(name, out var value)) return fallback;
            if (!value.TryGetInt32(out var number)) throw new FileProcessingException("invalid_dimensions", $"{name} phải là số nguyên.");
            return number;
        }
        catch (JsonException) { throw new FileProcessingException("invalid_parameters", "Parameters không phải JSON hợp lệ."); }
    }
}

public sealed class ZipCompressProcessor : IFileProcessor
{
    public JobType JobType => JobType.ZipCompress;

    public async Task<ProcessedFile> ProcessAsync(FileProcessingContext context, CancellationToken cancellationToken)
    {
        if (context.Files.Count is < 1 or > 100)
            throw new FileProcessingException("invalid_file_ids", "ZipCompress yêu cầu từ 1 đến 100 FileId hợp lệ.");
        if (context.Files.Any(file => file.SizeBytes < 1))
            throw new FileProcessingException("input_size_invalid", "Tệp ZIP đầu vào phải có kích thước dương.");
        if (context.Files.Sum(file => file.SizeBytes) > 100 * 1024 * 1024)
            throw new FileProcessingException("zip_size_limit", "Tổng kích thước đầu vào ZIP vượt 100 MiB.");
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in context.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var safeName = Path.GetFileName(file.OriginalFileName);
                if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or ".." || safeName.Contains("..", StringComparison.Ordinal))
                    throw new FileProcessingException("invalid_file_name", "Tên tệp đầu vào không hợp lệ.");
                if (!names.Add(safeName)) safeName = $"{Path.GetFileNameWithoutExtension(safeName)}-{file.Id:N}{Path.GetExtension(safeName)}";
                var entry = archive.CreateEntry(safeName, CompressionLevel.Optimal);
                await using var source = await context.Storage.OpenReadAsync(file.StoragePath, cancellationToken)
                    ?? throw new FileProcessingException("input_missing", "Không tìm thấy một tệp đầu vào trong Storage.");
                await using var destination = entry.Open();
                await source.CopyToAsync(destination, cancellationToken);
            }
        }
        return new ProcessedFile(output.ToArray(), $"job-{context.JobId:N}.zip", "application/zip");
    }
}
