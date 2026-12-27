using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace EventViewerX.Forwarding;

/// <summary>Trusts one exact server certificate instead of the computer's certificate authorities.</summary>
internal static class EventForwardCertificate {
    internal static string? Normalize(string? sha256) {
        if (string.IsNullOrWhiteSpace(sha256)) {
            return null;
        }
        string value = sha256!.Replace(":", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();
        if (value.Length != 64 || !value.All(static character => character is >= '0' and <= '9' or >= 'A' and <= 'F')) {
            throw new ArgumentException("A server certificate SHA-256 fingerprint has 64 hexadecimal characters.");
        }
        return value;
    }

    internal static bool IsTrusted(X509Certificate? certificate, SslPolicyErrors errors, string? expectedSha256) {
        if (expectedSha256 == null) {
            return errors == SslPolicyErrors.None;
        }
        if (certificate == null) {
            return false;
        }
        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(certificate.GetRawCertData());
        return string.Equals(BitConverter.ToString(hash).Replace("-", string.Empty), expectedSha256, StringComparison.Ordinal);
    }
}
