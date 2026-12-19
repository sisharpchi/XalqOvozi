using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace XalqOvozi.Application;

public static partial class Input
{
    public const string ConsentVersion = "demo-1";
    public const long AudioLimit = 15 * 1024 * 1024;
    public const long VideoLimit = 50 * 1024 * 1024;
    public const long RequestLimit = VideoLimit + 128 * 1024;

    public static string? Name(string? value)
    {
        value = value?.Trim().Normalize();
        return value is { Length: >= 2 and <= 120 } && NamePattern().IsMatch(value) ? value : null;
    }

    public static string? Phone(string? value)
    {
        if (value is null || value.Length > 40)
            return null;
        var digits = value.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "");
        if (digits.Length == 9)
            digits = "+998" + digits;
        if (digits.Length == 12 && digits.StartsWith("998", StringComparison.Ordinal))
            digits = "+" + digits;
        return PhonePattern().IsMatch(digits) ? digits : null;
    }

    public static string? SecretHash(string? secret)
    {
        if (secret is not { Length: >= 32 and <= 64 } || secret.Length % 2 != 0 || !secret.All(Uri.IsHexDigit))
            return null;
        return Convert.ToHexString(SHA256.HashData(Convert.FromHexString(secret)));
    }

    public static bool SameHash(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));

    [GeneratedRegex(@"\A\p{L}[\p{L}\p{M} ’ʻʼ‘'\-]*\z")]
    private static partial Regex NamePattern();
    [GeneratedRegex(@"\A\+998[0-9]{9}\z")]
    private static partial Regex PhonePattern();
}
