using System.Security.Cryptography;

namespace AmanAI.Api.Features.Devices;

/// <summary>
/// Generates pairing codes. A six-digit code was guessable in a few thousand attempts, so
/// codes are now long, drawn from an unambiguous alphabet, and still human-typeable.
/// </summary>
public static class PairingCodes
{
    // Crockford-style alphabet: no I, L, O, 0 or 1 to misread off a label.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string Generate(int length = 10)
    {
        var size = Math.Clamp(length, 8, 32);
        return new string(RandomNumberGenerator.GetItems<char>(Alphabet, size));
    }

    /// <summary>Trims, upper-cases and strips separators so a typed code still matches.</summary>
    public static string Normalize(string code) =>
        new string((code ?? string.Empty)
            .Where(character => !char.IsWhiteSpace(character) && character != '-')
            .Select(char.ToUpperInvariant)
            .ToArray());
}
