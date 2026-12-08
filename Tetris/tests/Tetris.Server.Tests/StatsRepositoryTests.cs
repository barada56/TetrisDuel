using Tetris.Server.Stats;
using Xunit;

namespace Tetris.Server.Tests;

public class StatsRepositoryTests
{
    private static void WithTempFile(Action<string> action)
    {
        string dir = Path.Combine(Path.GetTempPath(), "tetris-stats-" + Guid.NewGuid().ToString("N"));
        try { action(Path.Combine(dir, "stats.json")); }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void RecordsWinsLossesAndDraws_AndSortsTheLeaderboard()
    {
        WithTempFile(path =>
        {
            var repo = new JsonFileStatsRepository(path);
            repo.RecordAsync(new MatchRecord("Alice", "Bob", "Alice")).Wait();
            repo.RecordAsync(new MatchRecord("Alice", "Carol", "Alice")).Wait();
            repo.RecordAsync(new MatchRecord("Bob", "Carol", "Bob")).Wait();
            repo.RecordAsync(new MatchRecord("Bob", "Carol", null)).Wait();

            var top = repo.GetTopAsync(10).Result;
            Assert.Equal(3, top.Count);
            Assert.Equal("Alice", top[0].Nick);
            Assert.Equal(2, top[0].Wins);
            Assert.Equal("Bob", top[1].Nick);
            Assert.Equal(1, top[1].Wins);
            Assert.Equal(1, top[1].Losses);
            Assert.Equal(1, top[1].Draws);
            Assert.Equal("Carol", top[2].Nick);
            Assert.Equal(2, top[2].Losses);
        });
    }

    [Fact]
    public void Data_SurvivesARestart()
    {
        WithTempFile(path =>
        {
            new JsonFileStatsRepository(path).RecordAsync(new MatchRecord("Alice", "Bob", "Bob")).Wait();

            var reloaded = new JsonFileStatsRepository(path).GetTopAsync(10).Result;
            Assert.Equal("Bob", reloaded[0].Nick);
            Assert.Equal(1, reloaded[0].Wins);
        });
    }

    [Fact]
    public void NicknamesAreMatchedIgnoringCase()
    {
        WithTempFile(path =>
        {
            var repo = new JsonFileStatsRepository(path);
            repo.RecordAsync(new MatchRecord("Alice", "Bob", "Alice")).Wait();
            repo.RecordAsync(new MatchRecord("ALICE", "Bob", "ALICE")).Wait();
            Assert.Equal(2, repo.GetTopAsync(10).Result.First(e => e.Nick == "Alice").Wins);
        });
    }

    [Fact]
    public void CorruptedFile_StartsOverInsteadOfCrashing()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ not json");

            var repo = new JsonFileStatsRepository(path);
            Assert.Equal(0, repo.GetTopAsync(10).Result.Count);
            Assert.True(File.Exists(path + ".bad"));
        });
    }

    [Fact]
    public void TopCount_IsRespected()
    {
        WithTempFile(path =>
        {
            var repo = new JsonFileStatsRepository(path);
            for (int i = 0; i < 5; i++)
                repo.RecordAsync(new MatchRecord("P" + i, "Q" + i, "P" + i)).Wait();
            Assert.Equal(3, repo.GetTopAsync(3).Result.Count);
            Assert.Equal(0, repo.GetTopAsync(0).Result.Count);
        });
    }
}
