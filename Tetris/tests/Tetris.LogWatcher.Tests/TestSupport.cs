using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Tetris.LogWatcher.Tests;

internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class FakeMailSender : IMailSender
{
    public List<AlertMail> Sent { get; } = new();
    public bool Fail { get; set; }

    public Task SendAsync(AlertMail mail)
    {
        if (Fail) throw new IOException("SMTP недоступен");
        Sent.Add(mail);
        return Task.CompletedTask;
    }
}

internal sealed class TempLogs : IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "tetris-watch-" + Guid.NewGuid().ToString("N"));

    public TempLogs() => System.IO.Directory.CreateDirectory(Directory);

    public string Pattern => Path.Combine(Directory, "server-*.json");

    public string Path_(string name) => Path.Combine(Directory, name);

    public void Append(string name, params string[] lines)
        => File.AppendAllText(Path_(name), string.Concat(lines.Select(l => l + "\n")));

    public static string Line(string level, string message, string? exception = null)
    {
        string levelPart = level == "Information" ? "" : $",\"@l\":\"{level}\"";
        string exceptionPart = exception == null ? "" : $",\"@x\":\"{exception}\"";
        return $"{{\"@t\":\"2026-12-01T12:00:00Z\"{levelPart},\"@m\":\"{message}\"{exceptionPart}}}";
    }

    public void Dispose()
    {
        try { System.IO.Directory.Delete(Directory, recursive: true); } catch (IOException) { }
    }
}

/// <summary>Крошечный SMTP-сервер для проверки настоящей отправки: принимает одно письмо и запоминает его.</summary>
internal sealed class FakeSmtpServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task _loop;

    public FakeSmtpServer()
    {
        _listener.Start();
        _loop = Task.Run(AcceptAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public List<string> Recipients { get; } = new();
    public string? From { get; private set; }
    public string? RawMessage { get; private set; }
    public TaskCompletionSource Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task AcceptAsync()
    {
        try
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            using var writer = new StreamWriter(stream, new ASCIIEncoding()) { NewLine = "\r\n", AutoFlush = true };

            await writer.WriteLineAsync("220 fake-smtp ready");
            while (await reader.ReadLineAsync() is { } line)
            {
                string upper = line.ToUpperInvariant();
                if (upper.StartsWith("EHLO") || upper.StartsWith("HELO")) await writer.WriteLineAsync("250 fake-smtp");
                else if (upper.StartsWith("MAIL FROM")) { From = line; await writer.WriteLineAsync("250 OK"); }
                else if (upper.StartsWith("RCPT TO")) { Recipients.Add(line); await writer.WriteLineAsync("250 OK"); }
                else if (upper.StartsWith("DATA"))
                {
                    await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                    var message = new StringBuilder();
                    while (await reader.ReadLineAsync() is { } dataLine && dataLine != ".")
                        message.AppendLine(dataLine);
                    RawMessage = message.ToString();
                    await writer.WriteLineAsync("250 OK queued");
                    Received.TrySetResult();
                }
                else if (upper.StartsWith("QUIT")) { await writer.WriteLineAsync("221 bye"); break; }
                else await writer.WriteLineAsync("250 OK");
            }
        }
        catch (Exception) { /* тест закончился */ }
    }

    /// <summary>Достаёт из сырого письма заголовок Subject и тело (с учётом base64).</summary>
    public (string Subject, string Body) Decode()
    {
        string raw = RawMessage ?? "";
        int split = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (split < 0) split = raw.IndexOf("\n\n", StringComparison.Ordinal);
        string headers = raw[..split];
        string body = raw[split..].Trim();

        // Длинные заголовки разбиваются на несколько строк и на несколько закодированных частей — склеиваем их.
        string unfolded = headers.Replace("\r\n ", " ").Replace("\n ", " ").Replace("\r\n\t", " ");
        string subject = "";
        foreach (string header in unfolded.Split('\n'))
        {
            if (!header.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase)) continue;
            string value = header["Subject:".Length..].Trim();
            var parts = System.Text.RegularExpressions.Regex.Matches(value, @"=\?utf-8\?B\?(?<b>[^?]*)\?=", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            subject = parts.Count == 0
                ? value
                : string.Concat(parts.Select(m => Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups["b"].Value))));
        }

        if (headers.Contains("base64", StringComparison.OrdinalIgnoreCase))
            body = Encoding.UTF8.GetString(Convert.FromBase64String(body.Replace("\r", "").Replace("\n", "")));

        return (subject, body);
    }

    public void Dispose() => _listener.Stop();
}
