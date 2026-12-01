using Amazon.S3;
using Amazon.S3.Model;
using KYIMarketplace.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace KYIMarketplace.Infrastructure.Services;

public class S3StorageService : IFileStorageService
{
    private readonly IAmazonS3 _s3Client;
    private readonly string _bucketName;
    private readonly string _publicBaseUrl;

    public S3StorageService(IConfiguration configuration)
    {
        _bucketName = configuration["Storage:BucketName"] ?? "kyimarketplace-media";
        _publicBaseUrl = configuration["Storage:PublicBaseUrl"]?.TrimEnd('/') ?? string.Empty;

        var serviceUrl = configuration["Storage:ServiceUrl"];
        var accessKey = configuration["Storage:AccessKey"];
        var secretKey = configuration["Storage:SecretKey"];

        var config = new AmazonS3Config
        {
            ForcePathStyle = !string.IsNullOrWhiteSpace(serviceUrl)
        };

        if (!string.IsNullOrWhiteSpace(serviceUrl))
        {
            config.ServiceURL = serviceUrl;
        }

        _s3Client = !string.IsNullOrWhiteSpace(accessKey) && !string.IsNullOrWhiteSpace(secretKey)
            ? new AmazonS3Client(accessKey, secretKey, config)
            : new AmazonS3Client(config);
    }

    public async Task<string> UploadAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        string folder,
        CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(fileName);
        var key = $"{folder.Trim('/')}/{Guid.NewGuid():N}{ext}";

        var request = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = key,
            InputStream = fileStream,
            ContentType = contentType
        };

        await _s3Client.PutObjectAsync(request, cancellationToken);

        return string.IsNullOrWhiteSpace(_publicBaseUrl)
            ? $"/{_bucketName}/{key}"
            : $"{_publicBaseUrl}/{key}";
    }

    public async Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            return;
        }

        var key = !string.IsNullOrWhiteSpace(_publicBaseUrl) && fileUrl.StartsWith(_publicBaseUrl)
            ? fileUrl[(_publicBaseUrl.Length + 1)..]
            : fileUrl.TrimStart('/');

        await _s3Client.DeleteObjectAsync(_bucketName, key, cancellationToken);
    }
}