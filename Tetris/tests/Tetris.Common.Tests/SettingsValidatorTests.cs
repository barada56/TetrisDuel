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
}
