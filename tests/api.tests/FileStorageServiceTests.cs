using System.Text;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace EnterpriseSaaS.Api.Tests;

public sealed class FileStorageServiceTests
{
    [Fact]
    public async Task UploadAndDownload_AreScopedToTheOwningTenant()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var db = CreateDb();
            var tenantId = Guid.NewGuid();
            db.Tenants.Add(new EnterpriseSaaS.Api.Models.Tenant { Id = tenantId, Name = "File tenant" });
            await db.SaveChangesAsync();
            var service = CreateService(db, root);
            var bytes = Encoding.ASCII.GetBytes("%PDF-1.7\nportfolio test file");
            var response = await service.UploadAsync(tenantId, Guid.NewGuid(), MakeFile("portfolio.pdf", bytes), CancellationToken.None);

            Assert.Equal("application/pdf", response.ContentType);
            Assert.Equal(bytes.LongLength, response.SizeBytes);
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), response.Sha256);
            Assert.Single(await service.ListAsync(tenantId, CancellationToken.None));
            Assert.Empty(await service.ListAsync(Guid.NewGuid(), CancellationToken.None));

            var stored = await service.OpenAsync(tenantId, response.Id, CancellationToken.None);
            Assert.NotNull(stored);
            await using var stream = stored!.Value.Stream;
            using var reader = new MemoryStream();
            await stream.CopyToAsync(reader);
            Assert.Equal(bytes, reader.ToArray());

            Assert.Null(await service.OpenAsync(Guid.NewGuid(), response.Id, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Upload_RejectsUnsupportedExtensionAndMismatchedSignature()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var db = CreateDb();
            var service = CreateService(db, root);
            var tenantId = Guid.NewGuid();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.UploadAsync(tenantId, Guid.NewGuid(), MakeFile("payload.exe", [1, 2, 3]), CancellationToken.None));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.UploadAsync(tenantId, Guid.NewGuid(), MakeFile("fake.pdf", Encoding.ASCII.GetBytes("not a pdf")), CancellationToken.None));

            Assert.Empty(await db.StoredFiles.ToListAsync());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_RemovesOnlyTheCurrentTenantsFile()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var db = CreateDb();
            var service = CreateService(db, root);
            var tenantA = Guid.NewGuid();
            var tenantB = Guid.NewGuid();
            db.Tenants.AddRange(new EnterpriseSaaS.Api.Models.Tenant { Id = tenantA, Name = "Tenant A" }, new EnterpriseSaaS.Api.Models.Tenant { Id = tenantB, Name = "Tenant B" });
            await db.SaveChangesAsync();
            var upload = await service.UploadAsync(tenantA, Guid.NewGuid(), MakeFile("report.txt", Encoding.UTF8.GetBytes("tenant file")), CancellationToken.None);

            Assert.False(await service.DeleteAsync(tenantB, Guid.NewGuid(), upload.Id, CancellationToken.None));
            Assert.Single(await service.ListAsync(tenantA, CancellationToken.None));
            Assert.True(await service.DeleteAsync(tenantA, Guid.NewGuid(), upload.Id, CancellationToken.None));
            Assert.Empty(await service.ListAsync(tenantA, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static FormFile MakeFile(string name, byte[] bytes)
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, stream.Length, "file", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/octet-stream"
        };
    }

    private static LocalFileStorageService CreateService(AppDbContext db, string root)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["FILE_STORAGE_PATH"] = root })
            .Build();
        var environment = new FakeWebHostEnvironment(root);
        return new LocalFileStorageService(db, config, environment);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private sealed class FakeWebHostEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "EnterpriseSaaS.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string? WebRootPath { get; set; } = root;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}