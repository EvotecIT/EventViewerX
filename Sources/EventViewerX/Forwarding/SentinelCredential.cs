using System.Net.Http;
using System.Text.Json;

namespace EventViewerX.Forwarding;

/// <summary>Azure cloud that holds the Log Analytics workspace.</summary>
public enum SentinelCloud {
    /// <summary>Azure public cloud.</summary>
    Public,
    /// <summary>Azure for US Government.</summary>
    USGovernment,
    /// <summary>Azure operated by 21Vianet in China.</summary>
    China
}

/// <summary>Supplies Microsoft Entra access tokens for Azure Monitor.</summary>
public sealed class SentinelCredential {
    private readonly Func<EventForwardHttp, CancellationToken, Task<(string Token, DateTime ExpiresUtc)>> _acquire;

    private SentinelCredential(Func<EventForwardHttp, CancellationToken, Task<(string, DateTime)>> acquire) =>
        _acquire = acquire;

    /// <summary>Signs in as an app registration with a client secret.</summary>
    public static SentinelCredential FromClientSecret(
        string tenantId, string clientId, string clientSecret, SentinelCloud cloud = SentinelCloud.Public) {

        if (string.IsNullOrWhiteSpace(tenantId)) throw new ArgumentException("A tenant is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(clientId)) throw new ArgumentException("A client ID is required.", nameof(clientId));
        if (string.IsNullOrWhiteSpace(clientSecret)) throw new ArgumentException("A client secret is required.", nameof(clientSecret));
        (string authority, string audience) = cloud switch {
            SentinelCloud.Public => ("https://login.microsoftonline.com", "https://monitor.azure.com"),
            SentinelCloud.USGovernment => ("https://login.microsoftonline.us", "https://monitor.azure.us"),
            SentinelCloud.China => ("https://login.partner.microsoftonline.cn", "https://monitor.azure.cn"),
            _ => throw new ArgumentOutOfRangeException(nameof(cloud))
        };
        return FromClientSecret(new Uri(authority), audience, tenantId, clientId, clientSecret);
    }

    internal static SentinelCredential FromClientSecret(
        Uri authority, string audience, string tenantId, string clientId, string clientSecret) {

        var address = new Uri(authority, "/" + Uri.EscapeDataString(tenantId.Trim()) + "/oauth2/v2.0/token");
        return new SentinelCredential(async (http, cancellationToken) => {
            using var request = new HttpRequestMessage(HttpMethod.Post, address) {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = clientId.Trim(),
                    ["client_secret"] = clientSecret,
                    // The audience ends with a slash, which leaves two in the scope.
                    ["scope"] = audience + "//.default"
                })
            };
            DateTime requestedUtc = DateTime.UtcNow;
            string response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            try {
                using JsonDocument document = JsonDocument.Parse(response);
                string token = document.RootElement.GetProperty("access_token").GetString()!;
                int seconds = document.RootElement.GetProperty("expires_in").GetInt32();
                return (token, requestedUtc.AddSeconds(seconds));
            } catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException) {
                // The response is not shown because it can contain a token.
                throw new EventForwardException(
                    $"{address.Host} returned an answer without an access token.", isTransient: false);
            }
        });
    }

    /// <summary>
    /// Uses tokens from the caller, for example from a managed identity. The function runs before every batch and should
    /// return a cached token while that is valid.
    /// </summary>
    public static SentinelCredential FromTokenProvider(Func<CancellationToken, Task<string>> getToken) {
        if (getToken == null) {
            throw new ArgumentNullException(nameof(getToken));
        }
        return new SentinelCredential(async (_, cancellationToken) => {
            string token = await getToken(cancellationToken).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(token)
                ? throw new EventForwardException("The token provider returned no access token.", isTransient: false)
                : (token, DateTime.MinValue);
        });
    }

    internal Task<(string Token, DateTime ExpiresUtc)> AcquireAsync(
        EventForwardHttp http, CancellationToken cancellationToken) => _acquire(http, cancellationToken);
}
