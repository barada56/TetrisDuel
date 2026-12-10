using System.Text;
using Serilog.Debugging;
using Serilog.Sinks.File;
using Tetris.Common.LogFiles;

namespace Tetris.Logging;

// Хук активируется при достижении условия завершённости файла
// Хук занимается архивацией старых логов в .gz и удалением слишком старых архивов
public sealed class GzipRollHooks : FileLifecycleHooks
{
    public static readonly TimeSpan ArchiveRetention = TimeSpan.FromDays(30); // 30 дней - слишком старый архив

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
            // Сбой архивации не должен мешать записи логов
            SelfLog.WriteLine("Не удалось сжать старые лог-файлы: {0}", ex);
        }

        return underlyingStream;
    }
}
