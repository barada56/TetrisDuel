using Tetris.Common.Settings;
using Xunit;

namespace Tetris.Common.Tests;

public class SettingsStoreTests
{
    private static bool IsKnownKey(string key) => key != "Banana";

    /// <summary>Выполняет действие во временной папке и удаляет её после.</summary>
    private static void WithTempFile(Action<string> action)
    {
        string dir = Path.Combine(Path.GetTempPath(), "tetris-tests-" + Guid.NewGuid().ToString("N"));
        try { action(Path.Combine(dir, "settings.json")); }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void MissingFile_CreatesDefaults()
    {
        WithTempFile(path =>
        {
            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.CreatedDefault, result.Status);
            Assert.True(File.Exists(path));
            Assert.Equal("Dark", result.Settings.Theme);
        });
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        WithTempFile(path =>
        {
            var store = new SettingsStore(path, IsKnownKey);
            var settings = UserSettings.CreateDefault();
            settings.Theme = "Light";
            settings.Controls[ControlActions.Hold] = "V";
            settings.ServerUrl = "http://example.org:6000";
            settings.Nickname = "Vitalii";
            store.Save(settings);

            var loaded = store.Load();
            Assert.Equal(SettingsLoadStatus.Loaded, loaded.Status);
            Assert.Equal("Light", loaded.Settings.Theme);
            Assert.Equal("V", loaded.Settings.Controls[ControlActions.Hold]);
            Assert.Equal("http://example.org:6000", loaded.Settings.ServerUrl);
            Assert.Equal("Vitalii", loaded.Settings.Nickname);
        });
    }

    [Fact]
    public void BrokenJson_FallsBackToDefaults_AndKeepsTheFile()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ this is not json");

            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.CorruptedUsingDefaults, result.Status);
            Assert.Equal("Dark", result.Settings.Theme);
            Assert.True(result.Errors.Count > 0);
            Assert.Equal("{ this is not json", File.ReadAllText(path));   // файл пользователя не затираем
        });
    }

    [Fact]
    public void InvalidValues_FallBackToDefaults()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ \"Version\": 1, \"Theme\": \"Neon\" }");

            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.InvalidUsingDefaults, result.Status);
            Assert.Equal("Dark", result.Settings.Theme);
            Assert.True(result.Errors.Count > 0);
        });
    }

    [Fact]
    public void MissingControls_AreFilledWithDefaults()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ \"Version\": 1, \"Theme\": \"Light\", \"Controls\": { \"MoveLeft\": \"A\" } }");

            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
            Assert.Equal("A", result.Settings.Controls[ControlActions.MoveLeft]);
            Assert.Equal("C", result.Settings.Controls[ControlActions.Hold]);
        });
    }

    [Fact]
    public void CommentsAndTrailingCommas_AreAllowed()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{\n // тема\n \"Version\": 1,\n \"Theme\": \"Light\",\n}");

            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
            Assert.Equal("Light", result.Settings.Theme);
        });
    }

    [Fact]
    public void SavingInvalidSettings_Throws()
    {
        WithTempFile(path =>
        {
            var settings = UserSettings.CreateDefault();
            settings.Theme = "Neon";
            Assert.Throws<InvalidOperationException>(() => new SettingsStore(path, IsKnownKey).Save(settings));
        });
    }

    [Fact]
    public void OldSettingsFile_GetsTheNewXRotationKey()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Файл, созданный до появления дополнительной клавиши поворота.
            File.WriteAllText(path, "{ \"Version\": 1, \"Theme\": \"Dark\", \"Controls\": { \"MoveLeft\": \"Left\", \"MoveRight\": \"Right\", "
                + "\"SoftDrop\": \"Down\", \"HardDrop\": \"Space\", \"RotateCW\": \"Up\", \"RotateCCW\": \"Z\", \"Hold\": \"C\", \"Pause\": \"P\" } }");

            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
            Assert.Equal("X", result.Settings.Controls[ControlActions.RotateCWAlt]);
        });
    }

    [Fact]
    public void OldSettingsFile_WhereXIsAlreadyTaken_KeepsTheUsersChoice()
    {
        WithTempFile(path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ \"Version\": 1, \"Theme\": \"Dark\", \"Controls\": { \"MoveLeft\": \"Left\", \"MoveRight\": \"Right\", "
                + "\"SoftDrop\": \"Down\", \"HardDrop\": \"Space\", \"RotateCW\": \"Up\", \"RotateCCW\": \"Z\", \"Hold\": \"X\", \"Pause\": \"P\" } }");

            var result = new SettingsStore(path, IsKnownKey).Load();
            Assert.Equal(SettingsLoadStatus.Loaded, result.Status);              // файл не отвергнут из-за конфликта
            Assert.Equal("X", result.Settings.Controls[ControlActions.Hold]);    // выбор пользователя сохранён
            Assert.Equal("", result.Settings.Controls[ControlActions.RotateCWAlt]);
        });
    }
}
