using System;
using System.Security.Cryptography;
using System.Text;

namespace Avalon.Core;






public static class PasswordHasher
{
    public static string Hash(string password)
    {
        if (password == null) throw new ArgumentNullException(nameof(password));
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    
    
    
    public static bool Verify(string? input, string? stored)
    {
        if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(stored)) return false;

        string inputHash = Hash(input);
        if (string.Equals(inputHash, stored, StringComparison.OrdinalIgnoreCase))
            return true;

        
        return string.Equals(input, stored, StringComparison.Ordinal);
    }

    
    public static bool NeedsRehash(string? stored) =>
        !string.IsNullOrEmpty(stored) && stored.Length != 64;
}
