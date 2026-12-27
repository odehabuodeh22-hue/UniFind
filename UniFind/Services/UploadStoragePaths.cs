namespace UniFind.Services;

/// <summary>One configured upload root shared by all application replicas in production.</summary>
public sealed class UploadStoragePaths
{
    public const string RequestPath = "/upload";
    public string Root { get; }

    public UploadStoragePaths(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var configured = configuration["Storage:UploadsPath"];
        Root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"), "upload")
            : configured);
        Directory.CreateDirectory(Root);
    }

    public string PublicUrl(string fileName) => $"{RequestPath}/{fileName}";
}
