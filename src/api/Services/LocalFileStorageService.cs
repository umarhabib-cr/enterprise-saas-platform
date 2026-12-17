using System.Security.Cryptography;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public sealed record StoredFileResponse(Guid Id, string OriginalName, string ContentType, long SizeBytes, string Sha256, DateTimeOffset CreatedAt);

public sealed class LocalFileStorageService(AppDbContext db, IConfiguration configuration, IWebHostEnvironment environment)
{
    private const long MaxFileSize = 10 * 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, (string ContentType, byte[]? Signature)> Allowed =
        new Dictionary<string, (string, byte[]?)>(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = ("application/pdf", "%PDF-"u8.ToArray()),
            [".png"] = ("image/png", new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            [".jpg"] = ("image/jpeg", new byte[] { 255, 216, 255 }),
            [".jpeg"] = ("image/jpeg", new byte[] { 255, 216, 255 }),
            [".webp"] = ("image/webp", "RIFF"u8.ToArray()),
            [".txt"] = ("text/plain", null),
            [".csv"] = ("text/csv", null)
        };

    private string RootPath => Path.GetFullPath(configuration["FILE_STORAGE_PATH"] ?? Path.Combine(environment.ContentRootPath, "storage"));

    public async Task<StoredFileResponse> UploadAsync(Guid tenantId, Guid userId, IFormFile file, CancellationToken ct)
    {
        if (file.Length <= 0 || file.Length > MaxFileSize)
            throw new InvalidOperationException("Files must be between 1 byte and 10 MB.");
        var extension = Path.GetExtension(Path.GetFileName(file.FileName));
        if (!Allowed.TryGetValue(extension, out var rule))
            throw new InvalidOperationException("Allowed file types are PDF, PNG, JPG, WEBP, TXT and CSV.");

        var safeOriginalName = Path.GetFileName(file.FileName);
        if (string.IsNullOrWhiteSpace(safeOriginalName) || safeOriginalName.Length > 180)
            throw new InvalidOperationException("The file name is invalid or too long.");

        var id = Guid.NewGuid();
        var storageName = id.ToString("N") + extension.ToLowerInvariant();
        var tenantDirectory = Path.Combine(RootPath, tenantId.ToString("N"));
        Directory.CreateDirectory(tenantDirectory);
        var destination = Path.Combine(tenantDirectory, storageName);

        await using var input = file.OpenReadStream();
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        var firstBytes = new byte[12];
        var firstLength = 0;
        long total = 0;
        string hash;
        try
        {
            while (true)
            {
                var read = await input.ReadAsync(buffer, ct);
                if (read == 0) break;
                total += read;
                if (total > MaxFileSize) throw new InvalidOperationException("The file exceeds the 10 MB upload limit.");
                if (firstLength < firstBytes.Length)
                {
                    var take = Math.Min(firstBytes.Length - firstLength, read);
                    buffer.AsSpan(0, take).CopyTo(firstBytes.AsSpan(firstLength));
                    firstLength += take;
                }
                hasher.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
            }

            if (rule.Signature is not null && !firstBytes.AsSpan(0, rule.Signature.Length).SequenceEqual(rule.Signature))
                throw new InvalidOperationException("The file contents do not match the selected file type.");
            if (extension.Equals(".webp", StringComparison.OrdinalIgnoreCase) &&
                !firstBytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
                throw new InvalidOperationException("The file contents do not match the WEBP format.");
            hash = Convert.ToHexString(hasher.GetHashAndReset());
        }
        catch
        {
            await output.DisposeAsync();
            if (File.Exists(destination)) File.Delete(destination);
            throw;
        }
        var entity = new StoredFile
        {
            Id = id,
            TenantId = tenantId,
            UploadedByUserId = userId,
            OriginalName = safeOriginalName,
            StorageName = storageName,
            ContentType = rule.ContentType,
            SizeBytes = total,
            Sha256 = hash
        };
        try
        {
            db.StoredFiles.Add(entity);
            db.AuditEvents.Add(new AuditEvent { TenantId = tenantId, UserId = userId, Action = "file.uploaded", EntityType = "StoredFile", EntityId = id.ToString(), Details = safeOriginalName });
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            output.Close();
            File.Delete(destination);
            throw;
        }
        return ToResponse(entity);
    }

    public async Task<IReadOnlyList<StoredFileResponse>> ListAsync(Guid tenantId, CancellationToken ct) =>
        await db.StoredFiles.AsNoTracking().Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new StoredFileResponse(x.Id, x.OriginalName, x.ContentType, x.SizeBytes, x.Sha256, x.CreatedAt))
            .Take(100)
            .ToListAsync(ct);

    public async Task<(Stream Stream, StoredFileResponse Metadata)?> OpenAsync(Guid tenantId, Guid id, CancellationToken ct)
    {
        var entity = await db.StoredFiles.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct);
        if (entity is null) return null;
        var path = Path.GetFullPath(Path.Combine(RootPath, tenantId.ToString("N"), entity.StorageName));
        var expectedPrefix = Path.GetFullPath(Path.Combine(RootPath, tenantId.ToString("N"))) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(expectedPrefix, StringComparison.Ordinal) || !File.Exists(path)) return null;
        return (File.OpenRead(path), ToResponse(entity));
    }

    public async Task<bool> DeleteAsync(Guid tenantId, Guid userId, Guid id, CancellationToken ct)
    {
        var entity = await db.StoredFiles.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct);
        if (entity is null) return false;
        db.StoredFiles.Remove(entity);
        db.AuditEvents.Add(new AuditEvent { TenantId = tenantId, UserId = userId, Action = "file.deleted", EntityType = "StoredFile", EntityId = id.ToString(), Details = entity.OriginalName });
        await db.SaveChangesAsync(ct);
        var path = Path.Combine(RootPath, tenantId.ToString("N"), entity.StorageName);
        if (File.Exists(path)) File.Delete(path);
        return true;
    }

    private static StoredFileResponse ToResponse(StoredFile x) =>
        new(x.Id, x.OriginalName, x.ContentType, x.SizeBytes, x.Sha256, x.CreatedAt);
}