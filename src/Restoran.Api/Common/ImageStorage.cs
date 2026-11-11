namespace Restoran.Api.Common;

/// <summary>
/// Ürün görselleri veritabanının yanındaki klasörde (varsayılan data/images) dosya olarak saklanır
/// ve /images/... adresinden sunulur. Yedek alırken data klasörünü kopyalamak yeterli.
/// </summary>
public class ImageStorage
{
    public const string RequestPath = "/images";
    public const long MaxBytes = 3 * 1024 * 1024;

    private static readonly Dictionary<string, string> Extensions = new()
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
    };

    public ImageStorage(IConfiguration configuration)
    {
        Root = Path.GetFullPath(configuration["Storage:Images"] ?? "data/images");
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public static string UrlOf(string fileName) => $"{RequestPath}/{fileName}";

    public async Task<string> SaveAsync(IFormFile file, CancellationToken ct)
    {
        if (!Extensions.TryGetValue(file.ContentType, out var extension))
            throw new Domain.DomainException("Sadece JPG, PNG veya WEBP görsel yüklenebilir.");
        if (file.Length is 0 or > MaxBytes)
            throw new Domain.DomainException("Görsel en fazla 3 MB olabilir.");

        // Her yüklemede yeni ad: tarayıcı önbelleği eski görseli göstermez.
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await using var stream = File.Create(Path.Combine(Root, fileName));
        await file.CopyToAsync(stream, ct);
        return fileName;
    }

    public void Delete(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return;
        // Dosya adı her zaman bizim ürettiğimiz addır; yine de klasör dışına çıkılmasın.
        var path = Path.Combine(Root, Path.GetFileName(fileName));
        if (File.Exists(path))
            File.Delete(path);
    }
}
