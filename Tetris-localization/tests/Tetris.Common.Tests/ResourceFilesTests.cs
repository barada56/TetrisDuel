using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Tetris.Common.Settings;
using Xunit;

namespace Tetris.Common.Tests;

/// <summary>
/// Проверка файлов переводов. WPF-клиент собирается только на Windows и тестами не покрыт,
/// поэтому его .resx проверяются как обычные XML-файлы: ключи, подстановки {0}, использование в коде и XAML.
/// </summary>
public partial class ResourceFilesTests
{
    private static readonly Regex Placeholder = new(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.CultureInvariant);

    // ---------- Tetris.Common: Messages.resx / Messages.en.resx (через ResourceManager) ----------

    [Fact]
    public void CommonMessages_EnglishHasSameKeysAsRussian()
    {
        var manager = new ResourceManager("Tetris.Common.Resources.Messages", typeof(UserSettings).Assembly);
        var ru = ReadSet(manager, CultureInfo.InvariantCulture);
        var en = ReadSet(manager, new CultureInfo("en"));

        Assert.NotEmpty(ru);
        Assert.Empty(ru.Keys.Except(en.Keys));   // ключ без перевода
        Assert.Empty(en.Keys.Except(ru.Keys));   // лишний перевод
        foreach (var pair in ru)
            Assert.True(Placeholders(pair.Value).SequenceEqual(Placeholders(en[pair.Key])),
                $"В ключе {pair.Key} разные подстановки {{n}} в русском и английском тексте.");
    }

    private static Dictionary<string, string> ReadSet(ResourceManager manager, CultureInfo culture)
    {
        ResourceSet set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
                          ?? throw new InvalidOperationException("Нет ресурсов для " + culture);
        return set.Cast<System.Collections.DictionaryEntry>()
                  .ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    // ---------- Tetris.Client: Strings.resx / Strings.en.resx (через XML) ----------

    [Fact]
    public void ClientStrings_EnglishHasSameKeysAsRussian()
    {
        var ru = ReadResx("Strings.resx");
        var en = ReadResx("Strings.en.resx");

        Assert.Empty(ru.Keys.Except(en.Keys));   // ключ без перевода
        Assert.Empty(en.Keys.Except(ru.Keys));   // лишний перевод
    }

    [Fact]
    public void ClientStrings_PlaceholdersMatchInBothLanguages()
    {
        var ru = ReadResx("Strings.resx");
        var en = ReadResx("Strings.en.resx");

        foreach (var pair in ru)
        {
            if (!en.TryGetValue(pair.Key, out string? english)) continue;   // об отсутствии ключа сообщает другой тест
            Assert.True(Placeholders(pair.Value).SequenceEqual(Placeholders(english)),
                $"В ключе {pair.Key} разные подстановки {{n}} в русском и английском тексте.");
        }
    }

    [Fact]
    public void ClientStrings_HaveNoEmptyValues()
    {
        foreach (var file in new[] { "Strings.resx", "Strings.en.resx" })
            foreach (var pair in ReadResx(file))
                Assert.False(string.IsNullOrWhiteSpace(pair.Value), $"{file}: пустое значение у ключа {pair.Key}");
    }

    [Fact]
    public void ClientCode_UsesOnlyExistingKeys()
    {
        var known = ReadResx("Strings.resx").Keys.ToHashSet();
        foreach (var (file, key) in UsedKeys())
            Assert.True(known.Contains(key), $"{file}: ключа «{key}» нет в Strings.resx");
    }

    [Fact]
    public void ClientStrings_HaveNoUnusedKeys()
    {
        var used = UsedKeys().Select(u => u.Key).ToHashSet();

        // Ключи, которые собираются в коде из имени: «Action.<действие>» и «Settings.Theme.<тема>».
        foreach (string action in ControlActions.All) used.Add("Action." + action);
        foreach (string theme in ThemeNames.All) used.Add("Settings.Theme." + theme);

        var unused = ReadResx("Strings.resx").Keys.Where(k => !used.Contains(k)).ToList();
        Assert.True(unused.Count == 0, "Неиспользуемые ключи: " + string.Join(", ", unused));
    }

    [Fact]
    public void ClientStrings_HaveTextForEveryControlActionAndTheme()
    {
        var keys = ReadResx("Strings.resx").Keys.ToHashSet();
        foreach (string action in ControlActions.All) Assert.Contains("Action." + action, keys);
        foreach (string theme in ThemeNames.All) Assert.Contains("Settings.Theme." + theme, keys);
    }

    // ---------- вспомогательное ----------

    [GeneratedRegex(@"\{loc:Tr\s+([^\s}]+)\s*\}")]
    private static partial Regex XamlKey();

    // Ключ-литерал сразу после «(» и перед «,» или «)»; сборные ключи вида "Action." + имя сюда не попадают.
    [GeneratedRegex("Loc\\.(?:Get|Format)\\(\\s*\"([^\"]+)\"\\s*[,)]")]
    private static partial Regex CodeKey();

    private static IEnumerable<(string File, string Key)> UsedKeys()
    {
        string client = Path.Combine(RepoRoot(), "src", "Tetris.Client");
        foreach (string file in Directory.EnumerateFiles(client, "*.*", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                              && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            string text;
            if (file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            {
                text = File.ReadAllText(file);
                foreach (Match m in XamlKey().Matches(text)) yield return (Path.GetFileName(file), m.Groups[1].Value);
            }
            else if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                text = File.ReadAllText(file);
                foreach (Match m in CodeKey().Matches(text)) yield return (Path.GetFileName(file), m.Groups[1].Value);
            }
        }
    }

    private static Dictionary<string, string> ReadResx(string fileName)
    {
        string path = Path.Combine(RepoRoot(), "src", "Tetris.Client", "Resources", fileName);
        return XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!);
    }

    private static List<string> Placeholders(string text)
        => Placeholder.Matches(text).Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x).ToList();

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Tetris.Core.slnx")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("Не найден корень репозитория (Tetris.Core.slnx).");
    }
}
