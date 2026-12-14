using System.Security.Cryptography;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public interface ITemporaryPasswordService
{
    string Generate();

    /// <summary>Sets a fresh temporary password on <paramref name="user"/> and returns the plain text exactly once.</summary>
    string IssueTo(User user, DateTime nowUtc);

    /// <summary>
    /// Bulk "Giriş bilgisi gönder": a temporary password valid for <see cref="TemporaryPasswordService.SingleUseLifetime"/>
    /// that works for one sign-in only. Returns the plain text exactly once.
    /// </summary>
    string IssueSingleUseTo(User user, DateTime nowUtc);
}

public sealed class TemporaryPasswordService(IPasswordHasher hasher) : ITemporaryPasswordService
{
    public const int Length = 12;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);
    public static readonly TimeSpan SingleUseLifetime = TimeSpan.FromHours(48);

    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    // No "@", "=", "+" or "-": a CSV cell starting with them is read as a formula by Excel (bulk credential lists).
    private const string Symbols = "!#$%*?";
    private const string All = Upper + Lower + Digits + Symbols;

    public string Generate()
    {
        var chars = new char[Length];
        chars[0] = Pick(Upper);
        chars[1] = Pick(Lower);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Symbols);
        for (var i = 4; i < Length; i++)
        {
            chars[i] = Pick(All);
        }

        for (var i = Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    public string IssueTo(User user, DateTime nowUtc) => Issue(user, nowUtc, Lifetime, singleUse: false);

    public string IssueSingleUseTo(User user, DateTime nowUtc) => Issue(user, nowUtc, SingleUseLifetime, singleUse: true);

    private string Issue(User user, DateTime nowUtc, TimeSpan lifetime, bool singleUse)
    {
        var password = Generate();
        user.PasswordHash = hasher.Hash(password);
        user.MustChangePassword = true;
        user.TempPasswordExpiresAt = nowUtc.Add(lifetime);
        user.TempPasswordSingleUse = singleUse;
        user.TempPasswordUsedAt = null;
        user.SecurityStamp = SecurityStamps.New();
        return password;
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
