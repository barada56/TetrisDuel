using Tetris.Common.Settings;
using Xunit;

namespace Tetris.Common.Tests;

public class SettingsValidatorTests
{
    // В тестах любая непустая клавиша, кроме "Banana", считается существующей.
    private static bool IsKnownKey(string key) => key != "Banana";

    [Fact]
    public void DefaultSettings_AreValid()
    {
        var result = SettingsValidator.Validate(UserSettings.CreateDefault(), IsKnownKey);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void UnknownTheme_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Theme = "Neon";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void ThemeName_IsCaseInsensitive()
    {
        var s = UserSettings.CreateDefault();
        s.Theme = "light";
        Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void DuplicateKey_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Controls[ControlActions.Hold] = "Left";    // Left уже занята под MoveLeft
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void DuplicateKey_IgnoresCase()
    {
        var s = UserSettings.CreateDefault();
        s.Controls[ControlActions.Hold] = "LEFT";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void ReservedEscape_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Controls[ControlActions.Hold] = "Escape";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void NonexistentKey_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Controls[ControlActions.Hold] = "Banana";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void MissingAction_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Controls.Remove(ControlActions.Pause);
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void UnknownAction_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Controls["Teleport"] = "T";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void WrongVersion_IsRejected()
    {
        var s = UserSettings.CreateDefault();
        s.Version = 99;
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void ServerUrl_MustBeAHttpAddress()
    {
        foreach (var good in new[] { "http://localhost:5000", "https://tetris.example.com", "http://192.168.0.10:5000" })
        {
            var s = UserSettings.CreateDefault();
            s.ServerUrl = good;
            Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);
        }

        foreach (var bad in new[] { "", "localhost:5000", "ftp://example.com", "not a url", "//example.com" })
        {
            var s = UserSettings.CreateDefault();
            s.ServerUrl = bad;
            Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
        }
    }

    [Fact]
    public void Nickname_IsOptional_ButMustBeValidWhenGiven()
    {
        var s = UserSettings.CreateDefault();
        s.Nickname = "";
        Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);

        s.Nickname = "Vitalii";
        Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);

        s.Nickname = "bad nick!";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void AlternateRotateKey_IsXByDefault_AndOptional()
    {
        var s = UserSettings.CreateDefault();
        Assert.Equal("X", s.Controls[ControlActions.RotateCWAlt]);
        Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);

        s.Controls[ControlActions.RotateCWAlt] = "";           // можно не назначать
        Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);

        s.Controls.Remove(ControlActions.RotateCWAlt);
        Assert.True(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }

    [Fact]
    public void AlternateRotateKey_FollowsTheSameRulesAsOthers()
    {
        var s = UserSettings.CreateDefault();
        s.Controls[ControlActions.RotateCWAlt] = "Left";        // занята движением
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);

        s.Controls[ControlActions.RotateCWAlt] = "Banana";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);

        s.Controls[ControlActions.RotateCWAlt] = "Escape";
        Assert.False(SettingsValidator.Validate(s, IsKnownKey).IsValid);
    }
}
