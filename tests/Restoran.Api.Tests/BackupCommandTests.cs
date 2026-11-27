using System.Formats.Tar;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Restoran.Api.Features.System;

namespace Restoran.Api.Tests;

/// <summary>Windows gece yedeğinin kullandığı "Restoran.Api yedekle" komutu.</summary>
public class BackupCommandTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"restoran-yedek-test-{Guid.NewGuid():N}");
    private string Data => Path.Combine(_root, "data");
    private string Dest => Path.Combine(_root, "yedek");

    [Fact]
    public void Archive_contains_consistent_database_and_images_while_database_is_open()
    {
        Directory.CreateDirectory(Path.Combine(Data, "images"));
        File.WriteAllText(Path.Combine(Data, "images", "kebap.jpg"), "görsel");

        // Uygulama çalışırken olduğu gibi: WAL açık, bağlantı açık, son yazılanlar henüz ana dosyaya geçmemiş.
        using var live = new SqliteConnection($"Data Source={Path.Combine(Data, "restoran.db")};Pooling=False");
        live.Open();
        Exec(live, "PRAGMA journal_mode=WAL; CREATE TABLE t(x TEXT); INSERT INTO t VALUES ('adisyon-1');");

        var archive = BackupCommand.Create(Data, Dest, keep: 14, new DateTime(2026, 11, 27, 4, 30, 0));

        Assert.Equal("yedek-2026-11-27_043000.tar.gz", Path.GetFileName(archive));
        var extracted = Path.Combine(_root, "acilan");
        Directory.CreateDirectory(extracted);
        using (var file = File.OpenRead(archive))
        using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            TarFile.ExtractToDirectory(gzip, extracted, overwriteFiles: false);

        Assert.Equal("görsel", File.ReadAllText(Path.Combine(extracted, "images", "kebap.jpg")));
        using var copy = new SqliteConnection($"Data Source={Path.Combine(extracted, "restoran.db")};Mode=ReadOnly;Pooling=False");
        copy.Open();
        using var cmd = copy.CreateCommand();
        cmd.CommandText = "SELECT x FROM t";
        Assert.Equal("adisyon-1", cmd.ExecuteScalar());

        // Yarım kalan dosya ya da çalışma klasörü kalmaz.
        Assert.Equal(["yedek-2026-11-27_043000.tar.gz"], Directory.EnumerateFileSystemEntries(Dest).Select(Path.GetFileName));
    }

    [Fact]
    public void Keeps_only_the_newest_backups()
    {
        Directory.CreateDirectory(Data);
        for (var day = 1; day <= 4; day++)
        {
            var path = BackupCommand.Create(Data, Dest, keep: 2, new DateTime(2026, 11, day, 4, 30, 0));
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 11, day, 1, 30, 0, DateTimeKind.Utc));
        }

        Assert.Equal(["yedek-2026-11-03_043000.tar.gz", "yedek-2026-11-04_043000.tar.gz"],
            Directory.EnumerateFiles(Dest).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Run_reports_usage_errors()
    {
        var err = new StringWriter();
        Assert.Equal(2, BackupCommand.Run(["--veri", Data], TextWriter.Null, err));
        Assert.Contains("Kullanım", err.ToString());
    }

    private static void Exec(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
