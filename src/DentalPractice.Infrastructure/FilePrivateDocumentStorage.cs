using DentalPractice.Application;
using Microsoft.Extensions.Configuration;

namespace DentalPractice.Infrastructure;

public sealed class FilePrivateDocumentStorage : IPrivateDocumentStorage
{
    private readonly string rootPath;

    public FilePrivateDocumentStorage(IConfiguration configuration)
    {
        var configuredPath = configuration["PrivateDocumentStorage:RootPath"];
        rootPath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(AppContext.BaseDirectory, "private-documents")
            : configuredPath);
        Directory.CreateDirectory(rootPath);
    }

    public async Task WriteAsync(string privateKey, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var path = ResolvePath(privateKey);
        var temporaryPath = Path.Combine(rootPath, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(content, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, path, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public Task<Stream?> OpenReadAsync(string privateKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePath(privateKey);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan)
            : null;
        return Task.FromResult(stream);
    }

    private string ResolvePath(string privateKey)
    {
        if (!privateKey.EndsWith(".pdf", StringComparison.Ordinal)
            || !Guid.TryParseExact(privateKey[..^4], "N", out _))
            throw new InvalidDataException("Invalid private document key.");

        var path = Path.GetFullPath(Path.Combine(rootPath, privateKey));
        if (!path.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Private document key escaped the storage root.");
        return path;
    }
}
