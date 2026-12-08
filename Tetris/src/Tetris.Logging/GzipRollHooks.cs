using System.Text;
using Serilog.Debugging;
using Serilog.Sinks.File;
using Tetris.Common.LogFiles;

namespace Tetris.Logging;

/// <summary>
/// Сжимает завершённые лог-файлы. Serilog при достижении лимита размера или смене суток сам
/// переименовывает файл и создаёт новый; в момент создания нового файла этот хук сжимает
/// все предыдущие файлы (client-*.json → client-*.json.gz) и удаляет слишком старые архивы.
/// Подключается в appsettings.json: "hooks": "Tetris.Logging.GzipRollHooks::Instance, Tetris.Logging".
/// </summary>
public sealed class GzipRollHooks : FileLifecycleHooks
{
    /// <summary>Архивы старше этого срока удаляются.</summary>
    public static readonly TimeSpan ArchiveRetention = TimeSpan.FromDays(30);

    public static GzipRollHooks Instance { get; } = new();

    public override Stream OnFileOpened(string path, Stream underlyingStream, Encoding encoding)
    {
        try
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (directory != null)
            {
                LogArchiver.CompressClosedLogs(directory, path);
                LogArchiver.DeleteOldArchives(directory, path, ArchiveRetention);
            }
        }
        catch (Exception ex)
        {
            // Сбой архивации не должен мешать записи логов.
            SelfLog.WriteLine("Не удалось сжать старые лог-файлы: {0}", ex);
        }

        return underlyingStream;
    }
}
