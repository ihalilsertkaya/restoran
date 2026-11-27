using System.Formats.Tar;
using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace Restoran.Api.Features.System;

/// <summary>
/// Komut satırından yedek: <c>Restoran.Api yedekle --veri &lt;klasör&gt; --hedef &lt;klasör&gt; [--sakla 14]</c>.
/// Linux'taki yedekle.sh ile aynı arşivi üretir (yedek-&lt;tarih&gt;.tar.gz içinde restoran.db ve images/), ama
/// sqlite3 / tar programlarına ihtiyaç duymaz. Windows'ta gece yedeğini (yedekle.ps1) bu komut alır.
/// </summary>
public static class BackupCommand
{
    public const string Name = "yedekle";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? data = null, dest = null;
        var keep = 14;
        for (var i = 0; i < args.Length; i++)
        {
            var value = i + 1 < args.Length ? args[i + 1] : null;
            switch (args[i])
            {
                case "--veri": data = value; i++; break;
                case "--hedef": dest = value; i++; break;
                case "--sakla" when int.TryParse(value, out var n) && n > 0: keep = n; i++; break;
                default:
                    error.WriteLine($"Bilinmeyen seçenek: {args[i]}");
                    error.WriteLine("Kullanım: Restoran.Api yedekle --veri <veri klasörü> --hedef <yedek klasörü> [--sakla 14]");
                    return 2;
            }
        }
        if (data is null || dest is null)
        {
            error.WriteLine("Kullanım: Restoran.Api yedekle --veri <veri klasörü> --hedef <yedek klasörü> [--sakla 14]");
            return 2;
        }

        try
        {
            var archive = Create(data, dest, keep, DateTime.Now);
            output.WriteLine($"Yedek alındı: {archive}");
            return 0;
        }
        catch (Exception e)
        {
            error.WriteLine($"Yedek alınamadı: {e.Message}");
            return 1;
        }
    }

    /// <summary>Yedeği alır, en yeni <paramref name="keep"/> yedeği bırakıp eskileri siler, arşivin yolunu döner.</summary>
    public static string Create(string dataDir, string destDir, int keep, DateTime now)
    {
        Directory.CreateDirectory(destDir);
        var stamp = now.ToString("yyyy-MM-dd_HHmmss");
        var work = Path.Combine(destDir, $".hazirlaniyor.{Guid.NewGuid():N}");
        var archive = Path.Combine(destDir, $"yedek-{stamp}.tar.gz");
        var partial = Path.Combine(destDir, $".yedek-{stamp}.tar.gz.tmp");
        Directory.CreateDirectory(work);
        try
        {
            // Açık veritabanı düz kopyalanmaz (WAL); SQLite'ın çevrimiçi yedek API'si tutarlı bir kopya verir.
            var db = Path.Combine(dataDir, "restoran.db");
            if (File.Exists(db))
            {
                // Pooling=False: dosyalar hemen kapansın (Windows'ta açık dosya silinemez).
                using var source = new SqliteConnection($"Data Source={db};Mode=ReadWrite;Pooling=False");
                using var target = new SqliteConnection($"Data Source={Path.Combine(work, "restoran.db")};Pooling=False");
                source.Open();
                target.Open();
                source.BackupDatabase(target);
            }
            var images = Path.Combine(dataDir, "images");
            if (Directory.Exists(images))
                CopyDirectory(images, Path.Combine(work, "images"));

            // Önce geçici adla yazılır: yarım kalan arşiv "yedek-*.tar.gz" gibi görünüp son yedek sanılmasın.
            using (var file = File.Create(partial))
            using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
                TarFile.CreateFromDirectory(work, gzip, includeBaseDirectory: false);
            File.Move(partial, archive, overwrite: true);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
            File.Delete(partial);
        }

        foreach (var old in new DirectoryInfo(destDir).EnumerateFiles("yedek-*.tar.gz")
                     .OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name).Skip(keep))
            old.Delete();
        return archive;
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.EnumerateDirectories(from))
            CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
