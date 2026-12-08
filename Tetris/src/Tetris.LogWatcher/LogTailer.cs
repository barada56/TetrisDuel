using System.Text;

namespace Tetris.LogWatcher;

/// <summary>Новая строка из лог-файла.</summary>
public sealed record TailedLine(string File, string Text);

/// <summary>
/// Читает только новые строки лог-файлов (как «tail -f»). Переживает ротацию: новые файлы читаются с начала,
/// удалённые или сжатые забываются, укоротившийся файл читается заново. Неполная последняя строка
/// дожидается своего перевода строки.
/// </summary>
public sealed class LogTailer
{
    private readonly List<string> _patterns;
    private readonly bool _readFromStart;
    private readonly Dictionary<string, long> _offsets = new(StringComparer.OrdinalIgnoreCase);
    private bool _firstScan = true;

    public LogTailer(IEnumerable<string> patterns, bool readFromStart)
    {
        _patterns = patterns.ToList();
        _readFromStart = readFromStart;
    }

    public IReadOnlyList<TailedLine> ReadNewLines()
    {
        var result = new List<TailedLine>();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string file in FindFiles())
        {
            present.Add(file);

            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

                if (!_offsets.TryGetValue(file, out long offset))
                {
                    // Файл, который уже был при запуске, читаем только с конца; появившийся позже — с начала.
                    offset = _firstScan && !_readFromStart ? stream.Length : 0;
                }
                if (stream.Length < offset) offset = 0;          // файл перезаписан или усечён

                stream.Seek(offset, SeekOrigin.Begin);
                var buffer = new byte[stream.Length - offset];
                int read = stream.Read(buffer, 0, buffer.Length);

                // Берём только законченные строки.
                int lastNewLine = Array.LastIndexOf(buffer, (byte)'\n', read - 1);
                if (read == 0 || lastNewLine < 0)
                {
                    _offsets[file] = offset;
                    continue;
                }

                string text = Encoding.UTF8.GetString(buffer, 0, lastNewLine + 1);
                foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    result.Add(new TailedLine(file, line.TrimEnd('\r')));

                _offsets[file] = offset + lastNewLine + 1;
            }
            catch (IOException)
            {
                // Файл занят или только что удалён — попробуем в следующий раз.
            }
        }

        // Забываем файлы, которых больше нет (удалены по сроку хранения или сжаты в .gz).
        foreach (string gone in _offsets.Keys.Where(f => !present.Contains(f)).ToList())
            _offsets.Remove(gone);

        _firstScan = false;
        return result;
    }

    private IEnumerable<string> FindFiles()
    {
        foreach (string pattern in _patterns)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(pattern)) ?? ".";
            if (!Directory.Exists(directory)) continue;

            foreach (string file in Directory.EnumerateFiles(directory, Path.GetFileName(pattern)))
                yield return file;
        }
    }
}
