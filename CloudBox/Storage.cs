using Azure.Storage.Blobs;
public interface IStorage
{
    Task Remove(Guid id);
    Task<string> Put(Guid document, Stream data, CancellationToken token);
    Task<Stream> Open(Guid document, string version, CancellationToken token);
}

public class DiskStorage(string root) : IStorage
{
    public Task Remove(Guid id)
    {
        var path = Path.Combine(root, id.ToString());
        if (Directory.Exists(path)) Directory.Delete(path, true);
        return Task.CompletedTask;
    }
    public async Task<string> Put(Guid document, Stream data, CancellationToken token)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, document.ToString()));
        var key = Guid.NewGuid().ToString();
        var path = Path.Combine(dir.FullName, key);
        try
        {
            await using var target = File.Create(path);
            await data.CopyToAsync(target, token);
            return key;
        }
        catch { File.Delete(path); throw; }
    }
    public Task<Stream> Open(Guid document, string version, CancellationToken token) =>
        Task.FromResult<Stream>(File.OpenRead(Path.Combine(root, document.ToString(), version)));
}

public class BlobStorage(string connection) : IStorage
{
    public async Task Remove(Guid id)
    {
        var name = id.ToString();
        var blob = container.GetBlobClient(name);
        await blob.DeleteIfExistsAsync();
        await foreach (var item in container.GetBlobsAsync(new Azure.Storage.Blobs.Models.GetBlobsOptions { States = Azure.Storage.Blobs.Models.BlobStates.Version, Prefix = name }))
            if (item.Name == name && item.VersionId != null)
                await blob.WithVersion(item.VersionId).DeleteIfExistsAsync();
    }

    private readonly BlobContainerClient container = new(connection, "documents");
    public async Task<string> Put(Guid document, Stream data, CancellationToken token)
    {
        var result = await container.GetBlobClient(document.ToString()).UploadAsync(data, overwrite: true, cancellationToken: token);
        return result.Value.VersionId ?? throw new InvalidOperationException("Enable Blob versioning before uploading.");
    }
    public async Task<Stream> Open(Guid document, string version, CancellationToken token) =>
        (await container.GetBlobClient(document.ToString()).WithVersion(version).DownloadStreamingAsync(cancellationToken: token)).Value.Content;
}
