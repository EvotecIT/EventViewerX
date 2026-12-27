using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;

namespace EventViewerX.Forwarding;

/// <summary>HTTP delivery shared by Splunk and Sentinel.</summary>
internal sealed class EventForwardHttp : IDisposable {
    private const int MaximumErrorText = 500;
    private readonly HttpClient _client;
    private readonly string _targetDescription;

    internal EventForwardHttp(string targetDescription, string? certificateSha256 = null) {
        _targetDescription = targetDescription;
        var handler = new HttpClientHandler {
            // A redirect would send the token to an address that nobody configured.
            AllowAutoRedirect = false
        };
#if !NET8_0_OR_GREATER
        // Windows PowerShell can still default to TLS 1.0.
        handler.SslProtocols = SslProtocols.Tls12;
#endif
        if (certificateSha256 != null) {
            handler.ServerCertificateCustomValidationCallback = (_, certificate, _, errors) =>
                EventForwardCertificate.IsTrusted(certificate, errors, certificateSha256);
        }
        // Every request has its own time limit.
        _client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    }

    internal static Uri RequireAddress(Uri address, bool allowUnencrypted, string parameterName) {
        if (address == null) {
            throw new ArgumentNullException(parameterName);
        }
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) {
            throw new ArgumentException("An absolute https address is required.", parameterName);
        }
        if (address.UserInfo.Length > 0) {
            throw new ArgumentException("Credentials cannot be part of the address.", parameterName);
        }
        if (address.Scheme == Uri.UriSchemeHttp && !allowUnencrypted) {
            throw new ArgumentException(
                "An http address sends the token and the events unencrypted. Use https, or allow unencrypted delivery explicitly.",
                parameterName);
        }
        return address;
    }

    internal static HttpContent CreateJsonContent(MemoryStream body, bool compress) {
        ByteArrayContent content;
        if (compress) {
            var compressed = new MemoryStream(checked((int)body.Length / 4 + 64));
            using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) {
                gzip.Write(body.GetBuffer(), 0, checked((int)body.Length));
            }
            content = new ByteArrayContent(compressed.GetBuffer(), 0, checked((int)compressed.Length));
            content.Headers.ContentEncoding.Add("gzip");
        } else {
            content = new ByteArrayContent(body.GetBuffer(), 0, checked((int)body.Length));
        }
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    /// <summary>Sends a request and returns the response text. An answer outside 200-299 is an exception.</summary>
    internal async Task<string> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
        HttpResponseMessage response;
        try {
            response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
        } catch (HttpRequestException exception) {
            bool badCertificate = HasInner<AuthenticationException>(exception);
            string reason = (exception.InnerException ?? exception).Message;
            throw new EventForwardException(
                $"{_targetDescription} could not be reached: {reason}", !badCertificate, innerException: exception);
        }
        using (response) {
            string text;
            try {
                using var cancel = cancellationToken.Register(static state => ((HttpResponseMessage)state!).Dispose(), response);
                text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            } catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException) {
                throw new EventForwardException(
                    $"{_targetDescription} closed the connection before it answered: {exception.Message}",
                    isTransient: true, innerException: exception);
            } catch (InvalidOperationException) when (!cancellationToken.IsCancellationRequested) {
                // The answer names an unknown character set. Its status still says what happened.
                text = string.Empty;
            }
            if (response.IsSuccessStatusCode) {
                return text;
            }
            int status = (int)response.StatusCode;
            string detail = string.IsNullOrWhiteSpace(text)
                ? response.ReasonPhrase ?? string.Empty
                : text.Length > MaximumErrorText ? text.Substring(0, MaximumErrorText) + "..." : text.Trim();
            throw new EventForwardException(
                $"{_targetDescription} answered {status}: {detail}",
                isTransient: status is 408 or 429 or >= 500,
                status,
                GetRetryAfter(response.Headers.RetryAfter));
        }
    }

    private static TimeSpan? GetRetryAfter(RetryConditionHeaderValue? value) {
        TimeSpan? delay = value?.Delta ?? (value?.Date is DateTimeOffset date ? date - DateTimeOffset.UtcNow : null);
        return delay > TimeSpan.Zero ? delay : null;
    }

    private static bool HasInner<TException>(Exception exception) where TException : Exception {
        for (Exception? current = exception; current != null; current = current.InnerException) {
            if (current is TException) {
                return true;
            }
        }
        return false;
    }

    public void Dispose() => _client.Dispose();
}
