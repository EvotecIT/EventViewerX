using System.IO.Compression;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Loopback HTTP server that records requests and answers with the given function.</summary>
internal sealed class LoopbackHttpServer : IDisposable {
    private readonly HttpListener _listener;
    private readonly Func<Request, (int Status, string Body)> _answer;

    internal LoopbackHttpServer(Func<Request, (int, string)> answer) {
        _answer = answer;
        for (int attempt = 1; ; attempt++) {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{port}/");
            try {
                _listener.Start();
                Address = new Uri($"http://localhost:{port}");
                break;
            } catch (HttpListenerException) when (attempt < 5) {
                // Another program took the port.
                _listener.Close();
            }
        }
        _ = RunAsync();
    }

    internal Uri Address { get; }

    internal List<Request> Requests { get; } = new();

    /// <summary>Headers of every answer that reports a failure.</summary>
    internal Dictionary<string, string> FailureHeaders { get; } = new();

    private async Task RunAsync() {
        try {
            while (true) {
                HttpListenerContext context = await _listener.GetContextAsync();
                using var body = new MemoryStream();
                bool compressed = context.Request.Headers["Content-Encoding"] == "gzip";
                Stream input = compressed
                    ? new GZipStream(context.Request.InputStream, CompressionMode.Decompress)
                    : context.Request.InputStream;
                await input.CopyToAsync(body);
                var request = new Request(
                    context.Request.Url!.PathAndQuery,
                    context.Request.Headers["Authorization"],
                    context.Request.Headers["X-Splunk-Request-Channel"],
                    Encoding.UTF8.GetString(body.ToArray()));
                lock (Requests) {
                    Requests.Add(request);
                }
                (int status, string text) = _answer(request);
                context.Response.StatusCode = status;
                foreach (KeyValuePair<string, string> header in FailureHeaders) {
                    if (status >= 400) {
                        context.Response.Headers[header.Key] = header.Value;
                    }
                }
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        } catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException) {
        }
    }

    public void Dispose() => _listener.Close();

    internal sealed record Request(string Path, string? Authorization, string? Channel, string Body);
}

/// <summary>Loopback syslog server for octet-counted messages, with optional TLS.</summary>
internal sealed class LoopbackSyslogServer : IDisposable {
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2? _certificate;
    private readonly int _messagesPerConnection;
    private readonly SemaphoreSlim _arrived = new(0);
    private readonly List<string> _messages = new();

    internal LoopbackSyslogServer(X509Certificate2? certificate = null, int messagesPerConnection = int.MaxValue) {
        _certificate = certificate;
        _messagesPerConnection = messagesPerConnection;
        _listener.Start();
        _ = RunAsync();
    }

    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    internal int Connections { get; private set; }

    /// <summary>Waits for this many more messages and returns all that arrived.</summary>
    internal async Task<string[]> ReceiveAsync(int count) {
        for (int index = 0; index < count; index++) {
            Assert.True(await _arrived.WaitAsync(TimeSpan.FromSeconds(30)), $"Only {index} of {count} messages arrived.");
        }
        lock (_messages) {
            return _messages.ToArray();
        }
    }

    private async Task RunAsync() {
        while (true) {
            try {
                using TcpClient client = await _listener.AcceptTcpClientAsync();
                Connections++;
                Stream stream = client.GetStream();
                if (_certificate != null) {
                    var tls = new SslStream(stream);
                    await tls.AuthenticateAsServerAsync(_certificate);
                    stream = tls;
                }
                for (int index = 0; index < _messagesPerConnection; index++) {
                    string? message = await ReadMessageAsync(stream);
                    if (message == null) {
                        break;
                    }
                    lock (_messages) {
                        _messages.Add(message);
                    }
                    _arrived.Release();
                }
                if (stream is SslStream closing) {
                    await closing.ShutdownAsync();
                }
            } catch (Exception exception) when (exception is IOException or System.Security.Authentication.AuthenticationException) {
                // The client ended this connection. The next one can still work.
            } catch (Exception exception) when (exception is SocketException or ObjectDisposedException) {
                return;
            }
        }
    }

    private static async Task<string?> ReadMessageAsync(Stream stream) {
        int length = 0;
        var digit = new byte[1];
        while (true) {
            if (await stream.ReadAsync(digit) == 0) {
                return null;
            }
            if (digit[0] == ' ') {
                break;
            }
            length = length * 10 + (digit[0] - '0');
        }
        var message = new byte[length];
        await stream.ReadExactlyAsync(message);
        return Encoding.UTF8.GetString(message);
    }

    public void Dispose() {
        _listener.Stop();
        _arrived.Dispose();
    }
}

internal static class ForwardingTestCertificate {
    /// <summary>Creates a certificate that no computer trusts and that no certificate store holds.</summary>
    internal static X509Certificate2 Create() {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 temporary = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Windows cannot use the first key object for a TLS server.
        byte[] exported = temporary.Export(X509ContentType.Pfx);
#if NET9_0_OR_GREATER
        return X509CertificateLoader.LoadPkcs12(exported, null);
#else
        return new X509Certificate2(exported);
#endif
    }
}
