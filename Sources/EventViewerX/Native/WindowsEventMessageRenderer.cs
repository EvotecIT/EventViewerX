using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;

namespace EventViewerX.Native;

internal sealed class WindowsEventMessageRenderer : IDisposable {
    private const int MaximumProviderCacheEntries = 256;
    private const int SystemChoice = 0;
    private readonly string? _filePath;
    private readonly IntPtr _session;
    private readonly int _locale;
    private readonly int? _fallbackLocale;
    private readonly NativeEventBuffer _messageBuffer;
    private readonly WindowsEventBookmarkRenderer _bookmarkRenderer;
    private readonly WindowsEventLocalMessageText? _localText;
    private readonly EventMessageFile? _messageFile;
    private WindowsEventXmlRenderer? _xmlRenderer;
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
        bool preferLocalText = false,
        EventMessageFile? messageFile = null)
        : this(
            session,
            filePath,
            locale switch {
                0 => WindowsMessageLanguage.Number(CultureInfo.CurrentUICulture) is var own and not WindowsMessageLanguage.NoNumber ? own : 0,
                WindowsMessageLanguage.NoNumber => throw new CultureNotFoundException("Windows has no event messages in the chosen language."),
                _ => CultureInfo.GetCultureInfo(locale).LCID
            },
            // Without any choice, take what the computer has. A language chosen without a fallback never returns another one.
            fallbackLocale switch {
                0 => locale == 0 ? SystemChoice : null,
                WindowsMessageLanguage.NoNumber => SystemChoice,
                _ => CultureInfo.GetCultureInfo(fallbackLocale).LCID
            },
            preferLocalText && session != IntPtr.Zero && filePath == null
                ? new WindowsEventLocalMessageText()
                : null,
            messageFile,
            sharedWith: null) {
    }

    private WindowsEventMessageRenderer(
        IntPtr session,
        string? filePath,
        int locale,
        int? fallbackLocale,
        WindowsEventLocalMessageText? localText,
        EventMessageFile? messageFile,
        WindowsEventMessageRenderer? sharedWith) {

        _session = session;
        _filePath = filePath;
        _locale = locale;
        _fallbackLocale = fallbackLocale;
        _localText = localText;
        _messageFile = messageFile;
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
        new(_session, _filePath, _locale, _fallbackLocale, _localText, _messageFile, sharedWith: this);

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
            FormatEvent(provider, eventHandle, metadata),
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
            () => GetName(WindowsEventNativeMethods.FormatMessageFlags.Task, metadata.Task ?? 0));
        string opcode = provider.GetOpcode(
            metadata.Task,
            metadata.Opcode,
            // The opcodes that Windows defines, such as Start and Stop, mean the same for every task.
            () => GetName(WindowsEventNativeMethods.FormatMessageFlags.Opcode, metadata.Opcode is >= 10 and < 240
                ? ((long)(metadata.Task ?? 0) << 32) | (uint)(ushort)metadata.Opcode.Value : metadata.Opcode ?? 0));
        IReadOnlyList<string> keywords = provider.GetKeywords(
            metadata.Keywords,
            () => SplitKeywords(Format(
                provider,
                eventHandle,
                WindowsEventNativeMethods.FormatMessageFlags.Keyword).Text));

        string GetName(WindowsEventNativeMethods.FormatMessageFlags kind, long value) => provider.Handles.GetName(
            kind == WindowsEventNativeMethods.FormatMessageFlags.Task,
            value,
            () => Format(provider, eventHandle, kind).Text,
            () => {
                using WindowsEventProviderHandles own = OpenProviderHandles(metadata.ProviderName, _session);
                FormatResult name = Format(own, eventHandle, kind, out _);
                return name.ErrorCode == 0 || IsMissingText(name.ErrorCode) ? name.Text : null;
            });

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

        if (_localText == null || !_localText.MayUse(metadata)) {
            return prepared.TryGet(local: false, out FormatResult known)
                ? known
                : FormatEvent(provider, eventHandle, metadata);
        }

        if (!prepared.TryGet(local: true, out FormatResult local)) {
            local = FormatEvent(GetLocalProvider(metadata.ProviderName), eventHandle, metadata);
        }
        if (!_localText.NeedsComparison(metadata) && WindowsEventLocalMessageText.IsComplete(local.Text)) {
            return local;
        }
        FormatResult remote = FormatEvent(provider, eventHandle, metadata);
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

        return Open(_locale, _fallbackLocale switch {
            null => null,
            SystemChoice => OpenSystemChoice,
            // A message in any language is better than none.
            { } fallback => fallback == _locale ? OpenSystemChoice : () => Open(fallback, OpenSystemChoice)
        });

        WindowsEventProviderHandles OpenSystemChoice() => Open(SystemChoice, null);

        WindowsEventProviderHandles Open(int locale, Func<WindowsEventProviderHandles>? openFallback) {
            WindowsEventNativeMethods.EventHandle handle = OpenProvider(providerName, locale, session);
            return new WindowsEventProviderHandles(
                handle,
                handle.IsInvalid ? Marshal.GetLastWin32Error() : 0,
                // Windows doesn't say which language it chose.
                locale == SystemChoice ? string.Empty : CultureInfo.GetCultureInfo(locale).Name,
                openFallback);
        }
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

    /// <summary>Formats the message, starting with the language that had the text of the same event before.</summary>
    private FormatResult FormatEvent(ProviderContext provider, IntPtr eventHandle, NativeEventMetadata metadata) {
        FormatResult result = FormatFromWindows(provider, eventHandle, metadata);
        if (_messageFile == null) { return result; }
        // Windows formats every kind of value itself, so its text is the better one, unless it is in another language.
        string? wanted = _locale == SystemChoice ? null : CultureInfo.GetCultureInfo(_locale).Name;
        if (result.ErrorCode == 0 && (wanted == null || EventMessageFile.SameLanguage(result.CultureName, wanted))) { return result; }
        return FormatFromFile(eventHandle, metadata) is { } saved
            && (result.ErrorCode != 0 || EventMessageFile.SameLanguage(saved.CultureName, wanted!)) ? saved : result;
    }

    private FormatResult? FormatFromFile(IntPtr eventHandle, NativeEventMetadata metadata) {
        string language = _locale == SystemChoice ? string.Empty : CultureInfo.GetCultureInfo(_locale).Name;
        string? fallback = _fallbackLocale is { } locale && locale > 0 ? CultureInfo.GetCultureInfo(locale).Name : null;
        if (_messageFile!.Find(metadata.ProviderName, metadata.ProviderId, metadata.MachineName, language, fallback, metadata.Id, metadata.Version, metadata.Qualifiers) is not { } messages || !messages.Has(metadata.Id, metadata.Version, metadata.Qualifiers)) {
            return null;
        }
        string xml = (_xmlRenderer ??= new WindowsEventXmlRenderer()).Render(eventHandle);
        string? text = messages.Format(metadata.Id, metadata.Version, metadata.Qualifiers, EventMessageFile.ReadValues(xml));
        return text == null ? null : new FormatResult(text, 0, messages.Culture);
    }

    private FormatResult FormatFromWindows(ProviderContext provider, IntPtr eventHandle, NativeEventMetadata metadata) {
        const WindowsEventNativeMethods.FormatMessageFlags flags = WindowsEventNativeMethods.FormatMessageFlags.Event;
        var key = (metadata.Id, metadata.Qualifiers, metadata.Version);
        if (!provider.EventHandles.TryGetValue(key, out WindowsEventProviderHandles? first)) { first = provider.Handles; }
        FormatResult result = Format(first, eventHandle, flags, out WindowsEventProviderHandles used);
        if (result.ErrorCode == 0 && !ReferenceEquals(used, first)) { provider.EventHandles[key] = used; }
        return result;
    }

    private FormatResult Format(ProviderContext provider, IntPtr eventHandle, WindowsEventNativeMethods.FormatMessageFlags flags) =>
        Format(provider.Handles, eventHandle, flags, out _);

    /// <summary>Tries the languages in their order until one has the text.</summary>
    private FormatResult Format(
        WindowsEventProviderHandles handles,
        IntPtr eventHandle,
        WindowsEventNativeMethods.FormatMessageFlags flags,
        out WindowsEventProviderHandles used) {

        used = handles;
        FormatResult result = FormatHandle(used, eventHandle, flags);
        while (ShouldTryFallback(result.ErrorCode) && used.Fallback is { } next) {
            used = next;
            result = FormatHandle(used, eventHandle, flags);
        }
        return result;
    }

    private unsafe FormatResult FormatHandle(
        WindowsEventProviderHandles provider,
        IntPtr eventHandle,
        WindowsEventNativeMethods.FormatMessageFlags flags) {

        WindowsEventNativeMethods.EventHandle handle = provider.Handle;
        string cultureName = provider.CultureName;
        if (handle.IsInvalid) {
            return new FormatResult(
                string.Empty,
                Win32Code(provider.OpenErrorCode),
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

            int error = Win32Code(Marshal.GetLastWin32Error());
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
                    Win32Code(Marshal.GetLastWin32Error()),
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

    private static bool ShouldTryFallback(int errorCode) =>
        errorCode == WindowsEventNativeMethods.ErrorEvtPublisherMetadataNotFound || IsMissingText(errorCode);

    /// <summary>Whether the provider has no text for the event, or none in the language.</summary>
    internal static bool IsMissingText(int errorCode) => errorCode is
        WindowsEventNativeMethods.ErrorEvtMessageNotFound or
        WindowsEventNativeMethods.ErrorEvtMessageIdNotFound or
        WindowsEventNativeMethods.ErrorEvtMessageLocaleNotFound or
        WindowsEventNativeMethods.ErrorResourceLanguageNotFound or
        WindowsEventNativeMethods.ErrorMuiFileNotFound or
        WindowsEventNativeMethods.ErrorMuiFileNotLoaded;

    /// <summary>Windows returns some errors, such as those about languages, as 0x8007 followed by the code.</summary>
    internal static int Win32Code(int error) => (error & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? error & 0xFFFF : error;

    private static EventMessageRenderStatus GetRenderStatus(
        ProviderContext provider,
        int errorCode) {

        if (errorCode == 0) {
            return EventMessageRenderStatus.Rendered;
        }
        if (!HasMetadata(provider.Handles) ||
            errorCode == WindowsEventNativeMethods.ErrorEvtPublisherMetadataNotFound) {
            return EventMessageRenderStatus.ProviderMetadataUnavailable;
        }
        if (IsMissingText(errorCode)) {
            return EventMessageRenderStatus.MessageResourceUnavailable;
        }
        return EventMessageRenderStatus.Failed;
    }

    private static bool HasMetadata(WindowsEventProviderHandles handles) =>
        !handles.Handle.IsInvalid || handles.Fallback is { } fallback && HasMetadata(fallback);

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
        _xmlRenderer?.Dispose();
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

        /// <summary>The handles for events that have no text in the first language.</summary>
        internal Dictionary<(int Id, ushort? Qualifiers, byte? Version), WindowsEventProviderHandles> EventHandles { get; } = new();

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
