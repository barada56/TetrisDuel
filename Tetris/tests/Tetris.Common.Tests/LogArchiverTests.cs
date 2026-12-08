using System.IO.Compression;
using Tetris.Common.LogFiles;
using Xunit;

namespace Tetris.Common.Tests;

public class LogArchiverTests
{
    private static void WithTempDir(Action<string> action)
    {
        string dir = Path.Combine(Path.GetTempPath(), "tetris-logs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { action(dir); }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static string ReadGzip(string path)
    {
        using var input = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    [Fact]
    public void OldLogs_AreCompressed_CurrentAndForeignFilesAreUntouched()
    {
        WithTempDir(dir =>
        {
            string old1 = Path.Combine(dir, "client-20261201.json");
            string old2 = Path.Combine(dir, "client-20261202_001.json");
            string current = Path.Combine(dir, "client-20261202_002.json");
            string foreign = Path.Combine(dir, "audit-20261201.json");
            File.WriteAllText(old1, "{\"a\":1}\n");
            File.WriteAllText(old2, "{\"b\":2}\n");
            File.WriteAllText(current, "{\"c\":3}\n");
            File.WriteAllText(foreign, "{\"d\":4}\n");

            int count = LogArchiver.CompressClosedLogs(dir, current);

            Assert.Equal(2, count);
            Assert.False(File.Exists(old1));
            Assert.False(File.Exists(old2));
            Assert.Equal("{\"a\":1}\n", ReadGzip(old1 + ".gz"));
            Assert.Equal("{\"b\":2}\n", ReadGzip(old2 + ".gz"));
            Assert.True(File.Exists(current));
            Assert.True(File.Exists(foreign));
            Assert.False(File.Exists(foreign + ".gz"));
        });
    }

    [Fact]
    public void AlreadyCompressedFiles_AreNotCompressedAgain()
    {
        WithTempDir(dir =>
        {
            string current = Path.Combine(dir, "client-20261202.json");
            File.WriteAllText(current, "x");
            File.WriteAllText(Path.Combine(dir, "client-20261201.json.gz"), "not really gzip");

            Assert.Equal(0, LogArchiver.CompressClosedLogs(dir, current));
            Assert.False(File.Exists(Path.Combine(dir, "client-20261201.json.gz.gz")));
        });
    }

    [Fact]
    public void LockedFile_IsSkippedWithoutError()
    {
        WithTempDir(dir =>
        {
            string locked = Path.Combine(dir, "client-20261201.json");
            string current = Path.Combine(dir, "client-20261202.json");
            File.WriteAllText(locked, "busy");
            File.WriteAllText(current, "now");

            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Equal(0, LogArchiver.CompressClosedLogs(dir, current));
            }

            Assert.True(File.Exists(locked));
            Assert.False(File.Exists(locked + ".gz"));
            Assert.Equal(1, LogArchiver.CompressClosedLogs(dir, current));   // освободился — сжат
        });
    }

    [Fact]
    public void MissingDirectory_IsNotAnError()
    {
        string nowhere = Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(0, LogArchiver.CompressClosedLogs(nowhere, Path.Combine(nowhere, "client-1.json")));
        Assert.Equal(0, LogArchiver.DeleteOldArchives(nowhere, Path.Combine(nowhere, "client-1.json"), TimeSpan.FromDays(1)));
    }

    [Fact]
    public void OldArchives_AreDeleted_FreshOnesStay()
    {
        WithTempDir(dir =>
        {
            string current = Path.Combine(dir, "client-20261202.json");
            string oldArchive = Path.Combine(dir, "client-20260101.json.gz");
            string freshArchive = Path.Combine(dir, "client-20261201.json.gz");
            string foreignArchive = Path.Combine(dir, "audit-20260101.json.gz");
            File.WriteAllText(oldArchive, "x");
            File.WriteAllText(freshArchive, "x");
            File.WriteAllText(foreignArchive, "x");
            File.SetLastWriteTimeUtc(oldArchive, DateTime.UtcNow.AddDays(-60));
            File.SetLastWriteTimeUtc(foreignArchive, DateTime.UtcNow.AddDays(-60));

            int deleted = LogArchiver.DeleteOldArchives(dir, current, TimeSpan.FromDays(30));

            Assert.Equal(1, deleted);
            Assert.False(File.Exists(oldArchive));
            Assert.True(File.Exists(freshArchive));
            Assert.True(File.Exists(foreignArchive));      // чужое семейство не трогаем
        });
    }
}
