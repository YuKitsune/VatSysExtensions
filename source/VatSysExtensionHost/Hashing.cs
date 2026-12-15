using System.Security.Cryptography;
using System.Text;

namespace VatSysExtensionHost;

static class Hashing
{
    /// <summary>
    /// The SHA-256 hash of the bytes as lowercase hexadecimal. The cache uses it to name its files.
    /// </summary>
    public static string Sha256(byte[] bytes)
    {
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(bytes);
        var text = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
            text.Append(b.ToString("x2"));

        return text.ToString();
    }

    public static string Sha256(string text) => Sha256(Encoding.UTF8.GetBytes(text));
}
