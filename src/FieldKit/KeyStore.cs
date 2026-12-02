using System.Security.Cryptography;
using System.Text;

namespace FieldKit;

/// <summary>The regiment link key, encrypted for this Windows account (DPAPI), so other
/// accounts on the PC and copied files can't use it.</summary>
static class KeyStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DrewDidIt.FieldKit.RegimentLink");

    public static string? Load(string path)
    {
        try { return File.Exists(path) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser)) : null; }
        catch (CryptographicException) { return null; }
    }

    public static void Save(string path, string? key)
    {
        if (key is null) { if (File.Exists(path)) File.Delete(path); return; }
        File.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser));
    }
}
