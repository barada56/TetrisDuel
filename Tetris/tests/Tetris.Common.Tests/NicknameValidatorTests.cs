using Tetris.Common.Validation;
using Xunit;

namespace Tetris.Common.Tests;

public class NicknameValidatorTests
{
    [Fact]
    public void ValidNicknames_Pass()
    {
        foreach (var nick in new[] { "Vitalii", "Игрок_1", "a-b", "Abc", "User123", "Ёжик" })
            Assert.True(NicknameValidator.Validate(nick).IsValid);
    }

    [Fact]
    public void EmptyNicknames_Fail()
    {
        Assert.False(NicknameValidator.Validate(null).IsValid);
        Assert.False(NicknameValidator.Validate("").IsValid);
        Assert.False(NicknameValidator.Validate("   ").IsValid);
    }

    [Fact]
    public void TooShortOrTooLong_Fail()
    {
        Assert.False(NicknameValidator.Validate("ab").IsValid);
        Assert.True(NicknameValidator.Validate(new string('a', 16)).IsValid);
        Assert.False(NicknameValidator.Validate(new string('a', 17)).IsValid);
    }

    [Fact]
    public void ForbiddenCharacters_Fail()
    {
        foreach (var nick in new[] { "bad nick", "name!", "a@b.c", "ник😀", "tab\there", "line\nbreak" })
            Assert.False(NicknameValidator.Validate(nick).IsValid);
    }

    [Fact]
    public void MustStartAndEndWithLetterOrDigit()
    {
        Assert.False(NicknameValidator.Validate("-abc").IsValid);
        Assert.False(NicknameValidator.Validate("abc_").IsValid);
        Assert.False(NicknameValidator.Validate("_abc").IsValid);
        Assert.True(NicknameValidator.Validate("a_b-c").IsValid);
    }

    [Fact]
    public void Errors_AreDescriptive()
    {
        var result = NicknameValidator.Validate("a b");
        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count >= 1);
        Assert.True(result.ToString().Length > 0);
    }
}
