using System;
using System.Security.Cryptography;
using System.Text;

namespace TexasApplicatorPortal.Infrastructure.Services.Payments;

public static class PaymentCardCrypto
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly byte[] DomainContext = Encoding.UTF8.GetBytes("TexasApplicatorPortal.PaymentCardEncryption.v1");

    public static byte[] ResolveKey(string? explicitEncryptionKey, string? jwtSigningKey)
    {
        if (!string.IsNullOrWhiteSpace(explicitEncryptionKey))
        {
            var trimmed = explicitEncryptionKey.Trim();
            var candidate = new byte[32];
            if (Convert.TryFromBase64String(trimmed, candidate, out var written) && written == 32)
                return candidate;

            return SHA256.HashData(Encoding.UTF8.GetBytes(trimmed));
        }

        if (!string.IsNullOrWhiteSpace(jwtSigningKey))
        {
            return HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwtSigningKey.Trim()), DomainContext);
        }

        throw new InvalidOperationException(
            "Payment card encryption key is not configured (set PaymentCards:EncryptionKey or Jwt:Key).");
    }

    public static (byte[] Ciphertext, byte[] Nonce, byte[] Tag) EncryptPan(string normalizedDigits, ReadOnlySpan<byte> key)
    {
        if (key.Length != 32)
            throw new ArgumentException("AES-256-GCM requires a 32-byte key.", nameof(key));

        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var plaintext = Encoding.UTF8.GetBytes(normalizedDigits);
        var ciphertext = new byte[plaintext.Length];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);
            return (ciphertext, nonce, tag);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static string DecryptPan(byte[] ciphertext, byte[] nonce, byte[] tag, ReadOnlySpan<byte> key)
    {
        if (key.Length != 32)
            throw new ArgumentException("AES-256-GCM requires a 32-byte key.", nameof(key));

        var plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static string NormalizeCardNumber(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Card number is required.");

        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (ch is ' ' or '-')
                continue;
            if (ch is < '0' or > '9')
                throw new ArgumentException("Card number must contain digits only.");
            sb.Append(ch);
        }

        if (sb.Length < 13 || sb.Length > 19)
            throw new ArgumentException("Card number must be between 13 and 19 digits.");

        return sb.ToString();
    }

    public static (string Month, string Year) NormalizeExpiry(string? monthRaw, string? yearRaw)
    {
        var monthText = (monthRaw ?? string.Empty).Trim();
        if (!int.TryParse(monthText, out var monthNum) || monthNum < 1 || monthNum > 12)
            throw new ArgumentException("Expiry month must be between 01 and 12.");

        var yearText = (yearRaw ?? string.Empty).Trim();
        if (yearText.Length == 4 && int.TryParse(yearText, out var fullYear) && fullYear is >= 2000 and <= 2099)
        {
            yearText = yearText[2..];
        }
        else if (yearText.Length != 2 || yearText[0] is < '0' or > '9' || yearText[1] is < '0' or > '9')
        {
            throw new ArgumentException("Expiry year must be a 2-digit (YY) or 4-digit (YYYY) year.");
        }

        return ($"{monthNum:D2}", yearText);
    }

    public static string DetectCardBrand(string normalizedDigits)
    {
        if (normalizedDigits.StartsWith('4'))
            return "Visa";
        if (normalizedDigits.StartsWith("34", StringComparison.Ordinal) || normalizedDigits.StartsWith("37", StringComparison.Ordinal))
            return "Amex";
        if (normalizedDigits.Length >= 2 && int.TryParse(normalizedDigits.AsSpan(0, 2), out var p2) && p2 is >= 51 and <= 55)
            return "Mastercard";
        if (normalizedDigits.Length >= 4 && int.TryParse(normalizedDigits.AsSpan(0, 4), out var p4) && p4 is >= 2221 and <= 2720)
            return "Mastercard";
        if (normalizedDigits.StartsWith("6011", StringComparison.Ordinal) || normalizedDigits.StartsWith("65", StringComparison.Ordinal))
            return "Discover";
        return "Card";
    }

    public static string FormatMaskedNumber(string last4, string? brand)
    {
        var cleanLast4 = string.IsNullOrWhiteSpace(last4) ? "0000" : last4.Trim();
        return string.Equals(brand, "Amex", StringComparison.OrdinalIgnoreCase)
            ? $"**** ****** *{cleanLast4}"
            : $"**** **** **** {cleanLast4}";
    }
}
