using System.Globalization;
using Tetris.Common.Settings;
using Tetris.Common.Validation;
using Xunit;

namespace Tetris.Common.Tests;

/// <summary>Язык интерфейса: настройка, выбор по умолчанию и переключение текстов сообщений.</summary>
public class LocalizationTests
{
    // Меняет язык сообщений на время теста и возвращает прежний.
    private sealed class UiCulture : IDisposable
    {
        private readonly CultureInfo _previousUi = CultureInfo.CurrentUICulture;
        private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

        public UiCulture(string name)
        {
            CultureInfo.CurrentUICulture = new CultureInfo(name);
            CultureInfo.CurrentCulture = new CultureInfo(name);
        }

        public void Dispose()
        {
            CultureInfo.CurrentUICulture = _previousUi;
            CultureInfo.CurrentCulture = _previous;
        }
    }

    [Theory]
    [InlineData("ru-RU", "ru")]
    [InlineData("ru", "ru")]
    [InlineData("en-US", "en")]
    [InlineData("de-DE", "en")]   // неподдерживаемый язык системы -> английский
    public void Detect_PicksRussianOnlyForRussianSystems(string culture, string expected)
        => Assert.Equal(expected, LanguageNames.Detect(new CultureInfo(culture)));

    [Fact]
    public void Detect_InvariantCulture_IsEnglish()
        => Assert.Equal("en", LanguageNames.Detect(CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("ru", true)]
    [InlineData("EN", true)]
    [InlineData("de", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsKnown_AcceptsOnlySupportedLanguages(string? name, bool expected)
        => Assert.Equal(expected, LanguageNames.IsKnown(name));

    [Fact]
    public void UnknownLanguage_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Language = "klingon";
        Assert.False(SettingsValidator.Validate(s, _ => true).IsValid);
    }

    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public void SupportedLanguage_IsAccepted(string language)
    {
        var s = UserSettings.CreateDefault();
        s.Language = language;
        Assert.True(SettingsValidator.Validate(s, _ => true).IsValid);
    }

    [Fact]
    public void DefaultSettings_HaveSupportedLanguage()
        => Assert.True(LanguageNames.IsKnown(UserSettings.CreateDefault().Language));

    [Fact]
    public void Language_SurvivesSaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), "tetris-lang-" + Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            var store = new SettingsStore(path, _ => true);
            var settings = UserSettings.CreateDefault();
            settings.Language = "en";
            store.Save(settings);

            Assert.Equal("en", store.Load().Settings.Language);
        }
        finally
        {
            string? dir = Path.GetDirectoryName(path);
            if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void OldSettingsFile_WithoutLanguage_GetsSystemLanguage()
    {
        // Файл, записанный до появления настройки «Язык», остаётся действительным.
        var parsed = System.Text.Json.JsonSerializer.Deserialize<UserSettings>("{ \"Version\": 1, \"Theme\": \"Light\" }");
        Assert.NotNull(parsed);
        Assert.True(LanguageNames.IsKnown(parsed!.Language));
    }

    [Fact]
    public void NicknameError_IsRussian_WhenUiCultureIsRussian()
    {
        using var _ = new UiCulture("ru");
        Assert.Equal("Ник не может быть пустым.", NicknameValidator.Validate("").Errors[0]);
    }

    [Fact]
    public void NicknameError_IsEnglish_WhenUiCultureIsEnglish()
    {
        using var _ = new UiCulture("en");
        Assert.Equal("The nickname cannot be empty.", NicknameValidator.Validate("").Errors[0]);
    }

    [Fact]
    public void MessageArguments_AreSubstituted()
    {
        using var _ = new UiCulture("en");
        string error = NicknameValidator.Validate("ab").Errors[0];
        Assert.Contains(NicknameValidator.MinLength.ToString(), error);
        Assert.Contains(NicknameValidator.MaxLength.ToString(), error);
        Assert.DoesNotContain("{0}", error);
    }

    [Fact]
    public void SettingsErrors_FollowUiCulture()
    {
        var s = UserSettings.CreateDefault();
        s.Theme = "Neon";

        using (new UiCulture("ru"))
            Assert.Contains("Неизвестная тема", SettingsValidator.Validate(s, _ => true).Errors[0]);
        using (new UiCulture("en"))
            Assert.Contains("Unknown theme", SettingsValidator.Validate(s, _ => true).Errors[0]);
    }
}
