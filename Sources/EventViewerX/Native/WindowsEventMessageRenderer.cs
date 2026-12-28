using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;

namespace EventViewerX.Native;

internal sealed class WindowsEventMessageRenderer : IDisposable {
    private const int MaximumProviderCacheEntries = 256;
    private readonly string? _filePath;
    private readonly IntPtr _session;
    private readonly int _locale;
    private readonly int _fallbackLocale;
    private readonly NativeEventBuffer _messageBuffer;
    private readonly WindowsEventBookmarkRenderer _bookmarkRenderer;
    private readonly WindowsEventLocalMessageText? _localText;
    private readonly WindowsEventSharedProviders _sharedProviders;
    private readonly WindowsEventSharedProviders _sharedLocalProviders;
    private readonly bool _ownsSharedProviders;
    private readonly BoundedDisposableCache<string, ProviderContext>
        _providers =
            new(
                MaximumProviderCacheEntries,
                StringComparer.OrdinalIgnoreCase);

    private readonly BoundedDisposableCache<string, ProviderContext>
        _localProviders =
            new(
                MaximumProviderCacheEntries,
                StringComparer.OrdinalIgnoreCase);

    internal WindowsEventMessageRenderer(
        IntPtr session,
        string? filePath,
        int locale = 0,
        int fallbackLocale = 0,
        bool preferLocalText = false)
        : this(
            session,
            filePath,
            locale == 0
                ? CultureInfo.CurrentUICulture.LCID
                : CultureInfo.GetCultureInfo(locale).LCID,
            fallbackLocale == 0
                ? 0
                : CultureInfo.GetCultureInfo(fallbackLocale).LCID,
            preferLocalText && session != IntPtr.Zero && filePath == null
                ? new WindowsEventLocalMessageText()
                : null,
            sharedWith: null) {
    }

    private WindowsEventMessageRenderer(
        IntPtr session,
        string? filePath,
        int locale,
        int fallbackLocale,
        WindowsEventLocalMessageText? localText,
        WindowsEventMessageRenderer? sharedWith) {

        _session = session;
        _filePath = filePath;
        _locale = locale;
        _fallbackLocale = fallbackLocale;
        _localText = localText;
        _ownsSharedProviders = sharedWith == null;
        _sharedProviders = sharedWith?._sharedProviders ??
            new WindowsEventSharedProviders(MaximumProviderCacheEntries);
        _sharedLocalProviders = sharedWith?._sharedLocalProviders ??
            new WindowsEventSharedProviders(MaximumProviderCacheEntries);
        NativeEventBuffer? messageBuffer = null;
        WindowsEventBookmarkRenderer? bookmarkRenderer = null;
        try {
            messageBuffer = new NativeEventBuffer();
            bookmarkRenderer = new WindowsEventBookmarkRenderer();
            _messageBuffer = messageBuffer;
            _bookmarkRenderer = bookmarkRenderer;
        } catch {
            bookmarkRenderer?.Dispose();
            messageBuffer?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a renderer for <see cref="Prepare"/> on another thread. It shares the opened providers with this
    /// instance, which has to be disposed last, and uses the culture that this instance started with.
    /// </summary>
    internal WindowsEventMessageRenderer CreateForPreparation() =>
        new(_session, _filePath, _locale, _fallbackLocale, _localText, sharedWith: this);

    /// <summary>
    /// Formats the message that <see cref="Render(IntPtr, NativeEventMetadata, bool, PreparedMessage)"/> will most likely use.
    /// </summary>
    internal PreparedMessage Prepare(
        IntPtr eventHandle,
        NativeEventMetadata metadata,
        bool includeBookmark) {

        bool local = _localText != null && _localText.MayUse(metadata);
        ProviderContext provider = local
            ? GetLocalProvider(metadata.ProviderName)
            : GetProvider(metadata.ProviderName);
        return new PreparedMessage(
            Format(provider, eventHandle, WindowsEventNativeMethods.FormatMessageFlags.Event),
            local,
            includeBookmark ? _bookmarkRenderer.Render(eventHandle) : null);
    }

    internal NativeEventMessage Render(
        IntPtr eventHandle,
        NativeEventMetadata metadata,
        bool includeBookmark = false) =>
        Render(eventHandle, metadata, includeBookmark, default);

    /// <summary>
    /// Renders an event whose message another thread has already formatted. The provider's names, and the choice between
    /// local and remote text, are made here because they depend on the events before this one.
    /// </summary>
    internal NativeEventMessage Render(
        IntPtr eventHandle,
        NativeEventMetadata metadata,
        bool includeBookmark,
        PreparedMessage prepared) {
        ProviderContext provider = GetProvider(metadata.ProviderName);
        FormatResult message = FormatEvent(provider, eventHandle, metadata, prepared);
        string level = provider.GetLevel(
            metadata.Level,
            () => Format(provider, eventHandle, WindowsEventNativeMethods.FormatMessageFlags.Level).Text);
        string task = provider.GetTask(
            metadata.Task,
            () => Format(provider, eventHandle, WindowsEventNativeMethods.FormatMessageFlags.Task).Text);
        string opcode = provider.GetOpcode(
            metadata.Task,
            metadata.Opcode,
            () => Format(provider, eventHandle, WindowsEventNativeMethods.FormatMessageFlags.Opcode).Text);
        IReadOnlyList<string> keywords = provider.GetKeywords(
            metadata.Keywords,
            () => SplitKeywords(Format(
                provider,
                eventHandle,
                WindowsEventNativeMethods.FormatMessageFlags.Keyword).Text));

        if (string.IsNullOrEmpty(level)) {
            level = metadata.Level switch {
                1 => "Critical",
                2 => "Error",
                3 => "Warning",
                4 => "Information",
                5 => "Verbose",
                _ => metadata.Level?.ToString() ?? string.Empty
            };
        }

        return new NativeEventMessage(
            metadata,
            message.Text,
            level,
            task,
            opcode,
            keywords,
            includeBookmark ? prepared.Bookmark ?? _bookmarkRenderer.Render(eventHandle) : null,
            message.CultureName,
            GetRenderStatus(provider, message.ErrorCode),
            message.ErrorCode);
    }

    private FormatResult FormatEvent(
        ProviderContext provider,
        IntPtr eventHandle,
        NativeEventMetadata metadata,
        PreparedMessage prepared) {

        const WindowsEventNativeMethods.FormatMessageFlags flags = WindowsEventNativeMethods.FormatMessageFlags.Event;
        if (_localText == null || !_localText.MayUse(metadata)) {
            return prepared.TryGet(local: false, out FormatResult known)
                ? known
                : Format(provider, eventHandle, flags);
        }

        if (!prepared.TryGet(local: true, out FormatResult local)) {
            local = Format(GetLocalProvider(metadata.ProviderName), eventHandle, flags);
        }
        if (!_localText.NeedsComparison(metadata) && WindowsEventLocalMessageText.IsComplete(local.Text)) {
            return local;
        }
        FormatResult remote = Format(provider, eventHandle, flags);
        return _localText.Compare(metadata, local.Text, remote.Text) ? local : remote;
    }

    private ProviderContext GetLocalProvider(string providerName) {
        return _localProviders.GetOrAdd(
            providerName,
            () => CreateProviderContext(
                providerName,
                IntPtr.Zero));
    }

    private ProviderContext GetProvider(string providerName) {
        return _providers.GetOrAdd(
            providerName,
            () => CreateProviderContext(
                providerName,
                _session));
    }

    private ProviderContext CreateProviderContext(
        string providerName,
        IntPtr session) {

        bool local = session == IntPtr.Zero && _session != IntPtr.Zero;
        WindowsEventProviderHandles? shared = (local ? _sharedLocalProviders : _sharedProviders).GetOrOpen(
            providerName,
            () => OpenProviderHandles(providerName, session));
        return shared != null
            ? new ProviderContext(shared, ownsHandles: false)
            : new ProviderContext(OpenProviderHandles(providerName, session), ownsHandles: true);
    }

    private WindowsEventProviderHandles OpenProviderHandles(
        string providerName,
        IntPtr session) {

        WindowsEventNativeMethods.EventHandle primary =
            OpenProvider(providerName, _locale, session);
        int primaryError =
            primary.IsInvalid
                ? Marshal.GetLastWin32Error()
                : 0;
        WindowsEventNativeMethods.EventHandle? fallback = null;
        int fallbackError = 0;
        string fallbackCultureName = string.Empty;
        if (_fallbackLocale != 0 &&
            _fallbackLocale != _locale) {
            fallback = OpenProvider(
                providerName,
                _fallbackLocale,
                session);
            fallbackError = fallback.IsInvalid
                ? Marshal.GetLastWin32Error()
                : 0;
            fallbackCultureName =
                CultureInfo.GetCultureInfo(
                    _fallbackLocale).Name;
        }

        return new WindowsEventProviderHandles(
            primary,
            primaryError,
            CultureInfo.GetCultureInfo(_locale).Name,
            fallback,
            fallbackError,
            fallbackCultureName);
    }

    private WindowsEventNativeMethods.EventHandle OpenProvider(
        string providerName,
        int locale,
        IntPtr session) {

        WindowsEventNativeMethods.EventHandle handle =
            WindowsEventNativeMethods.EvtOpenPublisherMetadata(
                session,
                providerName,
                _filePath,
                locale,
                0);
        if (!handle.IsInvalid || _filePath == null) {
            return handle;
        }
        handle.Dispose();
        return WindowsEventNativeMethods.EvtOpenPublisherMetadata(
            session,
            providerName,
            null,
            locale,
            0);
    }

    private unsafe FormatResult Format(
        ProviderContext provider,
        IntPtr eventHandle,
        WindowsEventNativeMethods.FormatMessageFlags flags) {

        FormatResult result = FormatHandle(
            provider.Handles.Handle,
            provider.Handles.OpenErrorCode,
            provider.Handles.CultureName,
            eventHandle,
            flags);
        if (!ShouldTryFallback(result.ErrorCode) ||
            provider.Handles.FallbackHandle == null) {
            return result;
        }

        return FormatHandle(
            provider.Handles.FallbackHandle,
            provider.Handles.FallbackOpenErrorCode,
            provider.Handles.FallbackCultureName,
            eventHandle,
            flags);
    }

    private unsafe FormatResult FormatHandle(
        WindowsEventNativeMethods.EventHandle handle,
        int openErrorCode,
        string cultureName,
        IntPtr eventHandle,
        WindowsEventNativeMethods.FormatMessageFlags flags) {

        if (handle.IsInvalid) {
            return new FormatResult(
                string.Empty,
                openErrorCode,
                cultureName);
        }

        IntPtr publisherHandle = handle.DangerousGetHandle();
        if (!WindowsEventNativeMethods.EvtFormatMessage(
                publisherHandle,
                eventHandle,
                0,
                0,
                IntPtr.Zero,
                flags,
                _messageBuffer.Capacity / sizeof(char),
                _messageBuffer.Pointer,
                out int bufferUsed)) {

            int error = Marshal.GetLastWin32Error();
            if (error != WindowsEventNativeMethods.ErrorInsufficientBuffer) {
                return new FormatResult(
                    string.Empty,
                    error,
                    cultureName);
            }

            _messageBuffer.EnsureCapacity(checked(bufferUsed * sizeof(char)));
            if (!WindowsEventNativeMethods.EvtFormatMessage(
                    publisherHandle,
                    eventHandle,
                    0,
                    0,
                    IntPtr.Zero,
                    flags,
                    _messageBuffer.Capacity / sizeof(char),
                    _messageBuffer.Pointer,
                    out bufferUsed)) {
                return new FormatResult(
                    string.Empty,
                    Marshal.GetLastWin32Error(),
                    cultureName);
            }
        }

        if (bufferUsed <= 0) {
            return new FormatResult(
                string.Empty,
                0,
                cultureName);
        }

        var characters = (char*)_messageBuffer.Pointer;
        while (bufferUsed > 0 &&
               characters[bufferUsed - 1] == '\0') {
            bufferUsed--;
        }
        return new FormatResult(
            bufferUsed == 0
                ? string.Empty
                : new string(characters, 0, bufferUsed),
            0,
            cultureName);
    }

    private static bool ShouldTryFallback(int errorCode) {
        return errorCode ==
                   WindowsEventNativeMethods
                       .ErrorEvtPublisherMetadataNotFound ||
               errorCode ==
                   WindowsEventNativeMethods
                       .ErrorEvtMessageNotFound ||
               errorCode ==
                   WindowsEventNativeMethods
                       .ErrorEvtMessageIdNotFound ||
               errorCode ==
                   WindowsEventNativeMethods
                       .ErrorEvtMessageLocaleNotFound;
    }

    private static EventMessageRenderStatus GetRenderStatus(
        ProviderContext provider,
        int errorCode) {

        if (errorCode == 0) {
            return EventMessageRenderStatus.Rendered;
        }
        if ((provider.Handles.Handle.IsInvalid &&
             (provider.Handles.FallbackHandle == null ||
              provider.Handles.FallbackHandle.IsInvalid)) ||
            errorCode == WindowsEventNativeMethods.ErrorEvtPublisherMetadataNotFound) {
            return EventMessageRenderStatus.ProviderMetadataUnavailable;
        }
        if (errorCode == WindowsEventNativeMethods.ErrorEvtMessageNotFound ||
            errorCode == WindowsEventNativeMethods.ErrorEvtMessageIdNotFound ||
            errorCode == WindowsEventNativeMethods.ErrorEvtMessageLocaleNotFound) {
            return EventMessageRenderStatus.MessageResourceUnavailable;
        }
        return EventMessageRenderStatus.Failed;
    }

    private static IReadOnlyList<string> SplitKeywords(string formattedKeywords) {
        if (string.IsNullOrEmpty(formattedKeywords)) {
            return Array.Empty<string>();
        }

        return formattedKeywords.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
    }

    public void Dispose() {
        _providers.Dispose();
        _localProviders.Dispose();
        if (_ownsSharedProviders) {
            _sharedProviders.Dispose();
            _sharedLocalProviders.Dispose();
        }
        _messageBuffer.Dispose();
        _bookmarkRenderer.Dispose();
    }

    /// <summary>A message formatted ahead of its turn, or nothing for the default value.</summary>
    internal readonly struct PreparedMessage {
        private readonly FormatResult _message;
        private readonly bool _available;
        private readonly bool _local;

        internal PreparedMessage(FormatResult message, bool local, EventBookmark? bookmark) {
            _message = message;
            _available = true;
            _local = local;
            Bookmark = bookmark;
        }

        internal EventBookmark? Bookmark { get; }

        internal bool TryGet(bool local, out FormatResult message) {
            message = _message;
            return _available && _local == local;
        }
    }

    internal readonly struct FormatResult {
        internal FormatResult(
            string text,
            int errorCode,
            string cultureName) {

            Text = text;
            ErrorCode = errorCode;
            CultureName = cultureName;
        }

        internal string Text { get; }
        internal int ErrorCode { get; }
        internal string CultureName { get; }
    }

    private sealed class ProviderContext : IDisposable {
        private readonly Dictionary<byte, string> _levels = new();
        private readonly Dictionary<int, string> _tasks = new();
        private readonly Dictionary<long, string> _opcodes = new();
        private readonly Dictionary<long, IReadOnlyList<string>> _keywords = new();
        private readonly bool _ownsHandles;

        internal ProviderContext(WindowsEventProviderHandles handles, bool ownsHandles) {
            Handles = handles;
            _ownsHandles = ownsHandles;
        }

        internal WindowsEventProviderHandles Handles { get; }

        internal string GetLevel(byte? value, Func<string> factory) {
            return value.HasValue ? GetOrAdd(_levels, value.Value, factory) : string.Empty;
        }

        internal string GetTask(int? value, Func<string> factory) {
            return value.HasValue ? GetOrAdd(_tasks, value.Value, factory) : string.Empty;
        }

        internal string GetOpcode(int? task, short? opcode, Func<string> factory) {
            if (!opcode.HasValue) {
                return string.Empty;
            }
            long key = ((long)(task ?? 0) << 32) | (uint)(ushort)opcode.Value;
            return GetOrAdd(_opcodes, key, factory);
        }

        internal IReadOnlyList<string> GetKeywords(long? value, Func<IReadOnlyList<string>> factory) {
            return value.HasValue ? GetOrAdd(_keywords, value.Value, factory) : Array.Empty<string>();
        }

        private static TValue GetOrAdd<TKey, TValue>(
            Dictionary<TKey, TValue> cache,
            TKey key,
            Func<TValue> factory)
            where TKey : notnull {

            if (cache.TryGetValue(key, out TValue? value)) {
                return value;
            }
            value = factory();
            cache.Add(key, value);
            return value;
        }

        public void Dispose() {
            if (_ownsHandles) {
                Handles.Dispose();
            }
        }
    }
}
