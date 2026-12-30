using System;
using System.Collections.Generic;
using System.Threading;

namespace EventViewerX.Native;

/// <summary>The opened metadata of one provider in the requested culture. The fallback culture opens when a text is missing.</summary>
internal sealed class WindowsEventProviderHandles : IDisposable {
    private readonly Lazy<WindowsEventProviderHandles>? _fallback;

    internal WindowsEventProviderHandles(
        WindowsEventNativeMethods.EventHandle handle,
        int openErrorCode,
        string cultureName,
        Func<WindowsEventProviderHandles>? openFallback = null) {

        Handle = handle;
        OpenErrorCode = openErrorCode;
        CultureName = cultureName;
        _fallback = openFallback == null ? null : new Lazy<WindowsEventProviderHandles>(openFallback, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    internal WindowsEventNativeMethods.EventHandle Handle { get; }
    internal int OpenErrorCode { get; }
    internal string CultureName { get; }

    /// <summary>The provider in the fallback culture. Opening it takes time, on another computer above all.</summary>
    internal WindowsEventProviderHandles? Fallback => _fallback?.Value;

    public void Dispose() {
        if (_fallback?.IsValueCreated == true) {
            _fallback.Value.Dispose();
        }
        Handle.Dispose();
    }
}

/// <summary>
/// Opens every provider once for all threads that render one query. Opening one can take 10 ms, and Windows opens them
/// one after the other. The handles stay open until the query ends, so no thread can lose one that it uses.
/// </summary>
internal sealed class WindowsEventSharedProviders : IDisposable {
    private readonly int _capacity;
    private readonly Dictionary<string, Lazy<WindowsEventProviderHandles>> _providers =
        new(StringComparer.OrdinalIgnoreCase);

    internal WindowsEventSharedProviders(int capacity) {
        _capacity = capacity;
    }

    /// <summary>Returns the shared handles, or null when enough providers are open and the caller needs its own.</summary>
    internal WindowsEventProviderHandles? GetOrOpen(string name, Func<WindowsEventProviderHandles> open) {
        Lazy<WindowsEventProviderHandles>? provider;
        lock (_providers) {
            if (!_providers.TryGetValue(name, out provider)) {
                if (_providers.Count >= _capacity) {
                    return null;
                }
                provider = new Lazy<WindowsEventProviderHandles>(open, LazyThreadSafetyMode.ExecutionAndPublication);
                _providers.Add(name, provider);
            }
        }
        return provider.Value;
    }

    public void Dispose() {
        lock (_providers) {
            foreach (Lazy<WindowsEventProviderHandles> provider in _providers.Values) {
                if (provider.IsValueCreated) {
                    provider.Value.Dispose();
                }
            }
            _providers.Clear();
        }
    }
}
