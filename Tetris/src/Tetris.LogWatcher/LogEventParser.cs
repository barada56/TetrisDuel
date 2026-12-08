using System.Text.Json;

namespace Tetris.LogWatcher;

/// <summary>Событие из лога (формат Serilog Compact JSON).</summary>
public sealed record LogEvent(string File, string Time, string Level, string Message, string? Exception);

/// <summary>
/// Разбор одной строки лога. Формат Serilog Compact: @t — время, @l — уровень (для Information его нет),
/// @m — готовое сообщение, @mt — шаблон сообщения, @x — исключение.
/// </summary>
public static class LogEventParser
{
    /// <returns>Событие или null, если строка не является корректной записью лога.</returns>
    public static LogEvent? Parse(string file, string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            string level = Read(root, "@l") ?? "Information";
            string message = Read(root, "@m") ?? Read(root, "@mt") ?? "(без сообщения)";
            return new LogEvent(file, Read(root, "@t") ?? "", level, message, Read(root, "@x"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Read(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
