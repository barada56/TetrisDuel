using System.IO.Compression;

namespace Tetris.Common.LogFiles;

/// <summary>
/// Сжатие завершённых лог-файлов и очистка старых архивов.
/// Не зависит от логгера, поэтому легко тестируется.
/// </summary>
public static class LogArchiver
{
    /// <summary>
    /// Сжимает в .gz все лог-файлы того же семейства, что и текущий (например, client-*.json), кроме самого текущего.
    /// Файлы, которые заняты другим процессом, пропускаются без ошибки.
    /// </summary>
    /// <returns>Сколько файлов сжато.</returns>
    public static int CompressClosedLogs(string directory, string currentFilePath)
    {
        if (!Directory.Exists(directory)) return 0;

        string currentName = Path.GetFileName(currentFilePath);
        string extension = Path.GetExtension(currentName);
        string prefix = GetFamilyPrefix(currentName);

        int compressed = 0;
        foreach (var file in Directory.EnumerateFiles(directory, prefix + "*" + extension).ToList())
        {
            if (string.Equals(Path.GetFileName(file), currentName, StringComparison.OrdinalIgnoreCase)) continue;
            if (TryCompress(file)) compressed++;
        }
        return compressed;
    }

    /// <summary>Удаляет архивы (.gz) этого семейства файлов, которым больше <paramref name="maxAge"/>.</summary>
    /// <returns>Сколько архивов удалено.</returns>
    public static int DeleteOldArchives(string directory, string currentFilePath, TimeSpan maxAge)
    {
        if (!Directory.Exists(directory)) return 0;

        string currentName = Path.GetFileName(currentFilePath);
        string pattern = GetFamilyPrefix(currentName) + "*" + Path.GetExtension(currentName) + ".gz";
        var threshold = DateTime.UtcNow - maxAge;

        int deleted = 0;
        foreach (var file in Directory.EnumerateFiles(directory, pattern).ToList())
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < threshold)
                {
                    File.Delete(file);
                    deleted++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Файл занят — удалим в следующий раз.
            }
        }
        return deleted;
    }

    // «client-20261202.json» -> «client-»; если дефиса нет, берём имя без расширения.
    private static string GetFamilyPrefix(string fileName)
    {
        int dash = fileName.IndexOf('-');
        return dash >= 0 ? fileName[..(dash + 1)] : Path.GetFileNameWithoutExtension(fileName);
    }

    private static bool TryCompress(string file)
    {
        string archive = file + ".gz";
        bool archiveCreated = false;
        try
        {
            // FileShare.None: если кто-то ещё держит файл открытым, получим IOException и пропустим его.
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            using (var output = new FileStream(archive, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                archiveCreated = true;
                using var gzip = new GZipStream(output, CompressionLevel.Optimal);
                input.CopyTo(gzip);
            }

            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Недописанный архив убираем; чужой уже готовый архив (если исходник был занят) не трогаем.
            if (archiveCreated)
            {
                try { File.Delete(archive); } catch (Exception) { /* ничего не поделать */ }
            }
            return false;
        }
    }
}
