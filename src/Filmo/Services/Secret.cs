using System.Security.Cryptography;
using System.Text;

namespace Filmo;

/// <summary>Criptografia por usuário do Windows (DPAPI) e hash de PIN.</summary>
public static class Secret
{
    public static string Hide(string plain) => string.IsNullOrEmpty(plain) ? "" :
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    public static string Reveal(string hidden)
    {
        if (string.IsNullOrEmpty(hidden)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(hidden), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }

    public static string HashPin(string pin, string salt) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(salt + ":" + pin)));
}
