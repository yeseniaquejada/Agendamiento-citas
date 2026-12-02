using System.Buffers.Text;
using System.Security.Cryptography;

namespace Agendamiento.Domain.ValueObjects;

/// <summary>
/// Secret link token for customers without an account.
/// The plain value (Base64Url, 43 chars) only travels in the e-mail link;
/// the database stores only its SHA-256 hash, so a copy of the database cannot be used to cancel appointments.
/// </summary>
public sealed class AppointmentToken
{
    public const int SecretBytes = 32;
    public const int HashBytes = 32;

    private AppointmentToken(string plainValue, byte[] hash)
    {
        PlainValue = plainValue;
        Hash = hash;
    }

    public string PlainValue { get; }

    public byte[] Hash { get; }

    public static AppointmentToken Generate()
    {
        var secret = RandomNumberGenerator.GetBytes(SecretBytes);
        return new AppointmentToken(Base64Url.EncodeToString(secret), SHA256.HashData(secret));
    }

    /// <summary>Hashes a token read from a URL. Returns false when the value is not a well-formed token.</summary>
    public static bool TryHash(string? plainValue, out byte[] hash)
    {
        hash = [];
        if (string.IsNullOrEmpty(plainValue) || plainValue.Length > 64)
        {
            return false;
        }

        Span<byte> secret = stackalloc byte[48];
        if (!Base64Url.IsValid(plainValue) ||
            Base64Url.DecodeFromChars(plainValue, secret, out _, out var written) != System.Buffers.OperationStatus.Done ||
            written != SecretBytes)
        {
            return false;
        }

        hash = SHA256.HashData(secret[..written]);
        return true;
    }
}
