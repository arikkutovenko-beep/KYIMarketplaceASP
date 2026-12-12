using KYIMarketplace.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace KYIMarketplace.Infrastructure.Services;

/// <summary>
/// Зберігання файлів на диску сервера (Storage:Provider = Local). API роздає їх як статичні файли
/// за адресою {Storage:PublicBaseUrl}/{folder}/{file}. У Docker тека монтується як том, тож фото переживають перезапуск.
/// </summary>
public class LocalFileStorageService : IFileStorageService
{
    public const string DefaultRequestPath = "/uploads";

    private readonly string _root;
    private readonly string _publicBaseUrl;

    public LocalFileStorageService(IConfiguration configuration)
    {
        _root = ResolveRoot(configuration);
        _publicBaseUrl = (configuration["Storage:PublicBaseUrl"] ?? DefaultRequestPath).TrimEnd('/');
        Directory.CreateDirectory(_root);
    }

    public static string ResolveRoot(IConfiguration configuration)
    {
        var path = configuration["Storage:LocalPath"];
        if (string.IsNullOrWhiteSpace(path)) path = "uploads";
        // відносний шлях - від робочої теки застосунку (тека проєкту при dotnet run, /app у Docker)
        var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(Directory.GetCurrentDirectory(), path));
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    public async Task<string> UploadAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        string folder,
        CancellationToken cancellationToken = default)
    {
        var safeFolder = string.Join('/', folder.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part != "." && part != ".."));
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var relative = $"{safeFolder}/{Guid.NewGuid():N}{ext}";

        var fullPath = Path.GetFullPath(Path.Combine(_root, relative));
        if (!fullPath.StartsWith(_root, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid storage path.");

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using (var target = File.Create(fullPath))
        {
            await fileStream.CopyToAsync(target, cancellationToken);
        }

        return $"{_publicBaseUrl}/{relative}";
    }

    public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl) || !fileUrl.StartsWith(_publicBaseUrl + "/", StringComparison.Ordinal))
            return Task.CompletedTask;

        var relative = fileUrl[(_publicBaseUrl.Length + 1)..];
        var fullPath = Path.GetFullPath(Path.Combine(_root, relative));
        if (fullPath.StartsWith(_root, StringComparison.Ordinal) && File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }
}
