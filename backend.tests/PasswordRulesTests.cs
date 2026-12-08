using SelcukSDS.Api.Common;

namespace SelcukSDS.Tests;

public class PasswordRulesTests
{
    [Theory]
    [InlineData("kisa1")]
    [InlineData("sadeceharf")]
    [InlineData("1234567890")]
    [InlineData("")]
    public void Validate_RejectsWeakPasswords(string password)
    {
        Assert.NotNull(PasswordRules.Validate(password));
    }

    [Fact]
    public void Validate_AcceptsStrongPassword()
    {
        Assert.Null(PasswordRules.Validate("GucluSifre2026"));
    }
}
