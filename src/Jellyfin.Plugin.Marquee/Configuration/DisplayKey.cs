using System;
using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.Marquee.Configuration;

/// <summary>Creates and checks the optional <c>?key=</c> that guards the display routes.</summary>
internal static class DisplayKey
{
    private const string Alphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Makes a 16-character key that is easy to type on a TV remote.</summary>
    public static string Generate()
    {
        Span<char> chars = stackalloc char[16];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>True when no key is required, or when <paramref name="supplied"/> matches the configured key.</summary>
    public static bool IsAllowed(bool required, string? configured, string? supplied)
    {
        if (!required)
        {
            return true;
        }

        if (string.IsNullOrEmpty(configured) || string.IsNullOrEmpty(supplied))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(configured), Encoding.UTF8.GetBytes(supplied));
    }
}
