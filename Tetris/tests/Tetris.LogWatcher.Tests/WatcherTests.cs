using Xunit;

namespace Tetris.LogWatcher.Tests;

public class ParserTests
{
    [Fact]
    public void ErrorLine_IsParsed()
    {
        var e = LogEventParser.Parse("server-1.json", TempLogs.Line("Error", "Сломалось", "System.Exception: boom"));
        Assert.NotNull(e);
        Assert.Equal("Error", e!.Level);
        Assert.Equal("Сломалось", e.Message);
        Assert.Equal("System.Exception: boom", e.Exception);
    }

    [Fact]
    public void LineWithoutLevel_IsInformation()
        => Assert.Equal("Information", LogEventParser.Parse("f", TempLogs.Line("Information", "ok"))!.Level);

    [Fact]
    public void TemplateIsUsedWhenThereIsNoRenderedMessage()
        => Assert.Equal("Игрок {Nick} вошёл",
            LogEventParser.Parse("f", "{\"@t\":\"x\",\"@mt\":\"Игрок {Nick} вошёл\"}")!.Message);

    [Fact]
    public void Garbage_IsIgnored()
    {
        Assert.Null(LogEventParser.Parse("f", ""));
        Assert.Null(LogEventParser.Parse("f", "not json"));
        Assert.Null(LogEventParser.Parse("f", "[1,2,3]"));
        Assert.Null(LogEventParser.Parse("f", "{\"@t\": "));
    }
}

public class TailerTests
{
    [Fact]
    public void OnlyNewLinesAreReturned_AfterStartup()
    {
        using var logs = new TempLogs();
        logs.Append("server-1.json", "old1", "old2");

        var tailer = new LogTailer(new[] { logs.Pattern }, readFromStart: false);
        Assert.Equal(0, tailer.ReadNewLines().Count);                     // старое не пересылаем

        logs.Append("server-1.json", "new1", "new2");
        var lines = tailer.ReadNewLines();
        Assert.Equal(2, lines.Count);
        Assert.Equal("new1", lines[0].Text);
        Assert.Equal(0, tailer.ReadNewLines().Count);                     // повторно ничего
    }

    [Fact]
    public void ReadFromStart_ReturnsExistingContent()
    {
        using var logs = new TempLogs();
        logs.Append("server-1.json", "a", "b");
        Assert.Equal(2, new LogTailer(new[] { logs.Pattern }, readFromStart: true).ReadNewLines().Count);
    }

    [Fact]
    public void PartialLine_WaitsForItsEnd()
    {
        using var logs = new TempLogs();
        var tailer = new LogTailer(new[] { logs.Pattern }, readFromStart: false);
        tailer.ReadNewLines();

        File.AppendAllText(logs.Path_("server-1.json"), "{\"half\":");
        Assert.Equal(0, tailer.ReadNewLines().Count);

        File.AppendAllText(logs.Path_("server-1.json"), "1}\n");
        var lines = tailer.ReadNewLines();
        Assert.Equal(1, lines.Count);
        Assert.Equal("{\"half\":1}", lines[0].Text);
    }

    [Fact]
    public void RotatedFiles_NewFileIsReadFromTheStart_OldOneIsForgotten()
    {
        using var logs = new TempLogs();
        logs.Append("server-1.json", "x");
        var tailer = new LogTailer(new[] { logs.Pattern }, readFromStart: false);
        tailer.ReadNewLines();

        // Ротация: старый файл сжат (исчез из-под маски), появился новый.
        File.Delete(logs.Path_("server-1.json"));
        logs.Append("server-2.json", "fresh1", "fresh2");

        var lines = tailer.ReadNewLines();
        Assert.Equal(2, lines.Count);
        Assert.Equal("fresh1", lines[0].Text);
    }

    [Fact]
    public void TruncatedFile_IsReadAgainFromTheBeginning()
    {
        using var logs = new TempLogs();
        logs.Append("server-1.json", "aaaaaaaaaaaaaaaaaaaa");
        var tailer = new LogTailer(new[] { logs.Pattern }, readFromStart: false);
        tailer.ReadNewLines();

        File.WriteAllText(logs.Path_("server-1.json"), "b\n");
        Assert.Equal("b", tailer.ReadNewLines().Single().Text);
    }

    [Fact]
    public void CompressedArchives_AreNotRead()
    {
        using var logs = new TempLogs();
        var tailer = new LogTailer(new[] { logs.Pattern }, readFromStart: true);
        File.WriteAllText(logs.Path_("server-1.json.gz"), "binary\n");
        Assert.Equal(0, tailer.ReadNewLines().Count);
    }

    [Fact]
    public void MissingDirectory_IsNotAnError()
        => Assert.Equal(0, new LogTailer(new[] { "/no/such/dir/server-*.json" }, true).ReadNewLines().Count);
}

public class BatcherTests
{
    private static LogEvent Event(string level = "Error", string file = "server-1.json") => new(file, "t", level, "m", null);

    [Fact]
    public void IsDue_OnlyAfterTheThrottleWindow()
    {
        var batcher = new AlertBatcher();
        var t0 = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        Assert.False(batcher.IsDue(t0, TimeSpan.Zero));                   // пусто — отправлять нечего

        batcher.Add(Event(), t0);
        Assert.False(batcher.IsDue(t0.AddSeconds(30), TimeSpan.FromSeconds(60)));
        Assert.True(batcher.IsDue(t0.AddSeconds(60), TimeSpan.FromSeconds(60)));
    }

    [Fact]
    public void Mail_SummarizesCountsAndSources()
    {
        var batcher = new AlertBatcher();
        var now = DateTimeOffset.UtcNow;
        batcher.Add(Event("Error", "server-20261201.json"), now);
        batcher.Add(Event("Fatal", "client-20261201.json"), now);

        var mail = batcher.Build(10)!;
        Assert.True(mail.Subject.Contains("2"));
        Assert.True(mail.Subject.Contains("критических: 1"));
        Assert.True(mail.Subject.Contains("server") && mail.Subject.Contains("client"));
        Assert.True(mail.Body.Contains("FATAL"));
    }

    [Fact]
    public void Body_IsLimited_ButCountIsHonest()
    {
        var batcher = new AlertBatcher();
        for (int i = 0; i < 30; i++) batcher.Add(Event(), DateTimeOffset.UtcNow);

        var mail = batcher.Build(5)!;
        Assert.True(mail.Subject.Contains("30"));
        Assert.True(mail.Body.Contains("ещё 25"));
    }

    [Fact]
    public void Buffer_DoesNotGrowForever()
    {
        var batcher = new AlertBatcher();
        for (int i = 0; i < 5000; i++) batcher.Add(Event(), DateTimeOffset.UtcNow);
        Assert.True(batcher.Count <= 1000);
    }

    [Fact]
    public void Build_OnEmpty_ReturnsNull() => Assert.Null(new AlertBatcher().Build(5));
}

public class ServiceTests
{
    private sealed class Fixture : IDisposable
    {
        public TempLogs Logs = new();
        public ManualTime Time = new();
        public FakeMailSender Mail = new();
        public WatcherOptions Options = new() { ThrottleSeconds = 60, Levels = new() { "Error", "Fatal" } };
        public LogWatcherService Service;
        public List<string> Messages = new();

        public Fixture()
        {
            Options.Files = new() { Logs.Pattern };
            Service = new LogWatcherService(Options, new LogTailer(Options.Files, false), Mail, Time, Messages.Add);
            Service.PollOnceAsync().GetAwaiter().GetResult();             // «первое чтение» при запуске
        }

        public void Dispose() => Logs.Dispose();
    }

    [Fact]
    public async Task InformationAndWarnings_DoNotTriggerMail()
    {
        using var f = new Fixture();
        f.Logs.Append("server-1.json", TempLogs.Line("Information", "ok"), TempLogs.Line("Warning", "hmm"));
        await f.Service.PollOnceAsync();
        f.Time.Advance(TimeSpan.FromMinutes(5));
        await f.Service.PollOnceAsync();
        Assert.Equal(0, f.Mail.Sent.Count);
    }

    [Fact]
    public async Task Errors_AreSentAsOneMailAfterTheThrottleWindow()
    {
        using var f = new Fixture();
        f.Logs.Append("server-1.json", TempLogs.Line("Error", "первая"), TempLogs.Line("Information", "шум"));
        await f.Service.PollOnceAsync();
        Assert.Equal(0, f.Mail.Sent.Count);                               // пока копим

        f.Time.Advance(TimeSpan.FromSeconds(20));
        f.Logs.Append("server-1.json", TempLogs.Line("Fatal", "вторая"));
        await f.Service.PollOnceAsync();
        Assert.Equal(0, f.Mail.Sent.Count);

        f.Time.Advance(TimeSpan.FromSeconds(45));                         // прошло 65 секунд с первой ошибки
        await f.Service.PollOnceAsync();

        var mail = f.Mail.Sent.Single();
        Assert.True(mail.Body.Contains("первая") && mail.Body.Contains("вторая"));
        Assert.False(mail.Body.Contains("шум"));
        Assert.Equal(0, f.Service.Pending);

        await f.Service.PollOnceAsync();                                  // повторно ничего не уходит
        Assert.Equal(1, f.Mail.Sent.Count);
    }

    [Fact]
    public async Task FailedSend_KeepsEventsAndRetriesLater()
    {
        using var f = new Fixture();
        f.Mail.Fail = true;
        f.Logs.Append("server-1.json", TempLogs.Line("Error", "важная"));
        await f.Service.PollOnceAsync();
        f.Time.Advance(TimeSpan.FromSeconds(61));
        await f.Service.PollOnceAsync();                                  // попытка неудачна

        Assert.Equal(0, f.Mail.Sent.Count);
        Assert.Equal(1, f.Service.Pending);
        Assert.True(f.Messages.Any(m => m.Contains("Не удалось отправить")));

        f.Mail.Fail = false;
        await f.Service.PollOnceAsync();                                  // ещё рано повторять (пауза 30 секунд)
        Assert.Equal(0, f.Mail.Sent.Count);

        f.Time.Advance(TimeSpan.FromSeconds(31));
        await f.Service.PollOnceAsync();
        Assert.Equal(1, f.Mail.Sent.Count);
        Assert.Equal(0, f.Service.Pending);
    }

    [Fact]
    public async Task RunAsync_StopsOnCancellation()
    {
        using var f = new Fixture();
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(300);
        await f.Service.RunAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));
    }
}

public class SmtpTests
{
    [Fact]
    public async Task RealSmtpSender_DeliversTheMail()
    {
        using var smtp = new FakeSmtpServer();
        var sender = new SmtpMailSender(new SmtpOptions
        {
            Host = "127.0.0.1",
            Port = smtp.Port,
            From = "watcher@example.com",
            To = new() { "dev1@example.com", "dev2@example.com" },
        });

        await sender.SendAsync(new AlertMail("[Tetris] Ошибки в логах: 1 — server", "Событий: 1\n[12:00] ERROR: что-то сломалось"));
        await smtp.Received.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(smtp.From!.Contains("watcher@example.com"));
        Assert.Equal(2, smtp.Recipients.Count);
        Assert.True(smtp.Recipients[0].Contains("dev1@example.com"));

        var (subject, body) = smtp.Decode();
        Assert.Equal("[Tetris] Ошибки в логах: 1 — server", subject);
        Assert.True(body.Contains("что-то сломалось"));
    }

    [Fact]
    public async Task UnreachableServer_ThrowsSoTheServiceCanRetry()
    {
        var sender = new SmtpMailSender(new SmtpOptions { Host = "127.0.0.1", Port = 1, To = new() { "x@example.com" } });
        bool failed = false;
        try { await sender.SendAsync(new AlertMail("s", "b")); }
        catch (Exception) { failed = true; }
        Assert.True(failed);
    }
}
