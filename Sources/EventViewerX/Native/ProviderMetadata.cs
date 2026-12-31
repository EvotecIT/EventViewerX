using System.Globalization;
using System.Runtime.InteropServices;
using static EventViewerX.Native.WindowsEventNativeMethods;

namespace EventViewerX.Native;

/// <summary>What an event provider declares: its logs, levels, tasks, opcodes, keywords and events.</summary>
internal sealed class ProviderMetadata : IDisposable {
    private const uint NoMessage = uint.MaxValue;

    private readonly EventLogSession _session;
    private readonly WindowsEventNativeMethods.EventHandle _handle;
    private readonly int _language;
    private WindowsEventNativeMethods.EventHandle? _handleInAnyLanguage;
    private ProviderMetadata? _windowsProvider;
    private IReadOnlyList<LogLink>? _logLinks;
    private readonly Dictionary<PublisherMetadataPropertyId, IReadOnlyList<NamedValue>> _windowsValues = new();

    /// <summary>A log the provider writes to.</summary>
    internal sealed class LogLink {
        internal LogLink(uint id, string? logName, string? displayName, bool isImported) {
            Id = id;
            LogName = logName;
            DisplayName = displayName;
            IsImported = isImported;
        }

        internal uint Id { get; }

        internal string? LogName { get; }

        internal string? DisplayName { get; }

        internal bool IsImported { get; }
    }

    /// <summary>A level, task, opcode or keyword.</summary>
    internal sealed class NamedValue {
        internal NamedValue(string? name, string? displayName, long value, Guid eventGuid) {
            Name = name;
            DisplayName = displayName;
            Value = value;
            EventGuid = eventGuid;
        }

        internal string? Name { get; }

        internal string? DisplayName { get; }

        internal long Value { get; }

        /// <summary>Only tasks have one.</summary>
        internal Guid EventGuid { get; }
    }

    /// <summary>One version of an event.</summary>
    internal sealed class EventDefinition {
        internal long Id { get; set; }

        internal byte Version { get; set; }

        internal byte ChannelId { get; set; }

        internal string? LogName { get; set; }

        internal byte Level { get; set; }

        internal byte Opcode { get; set; }

        internal ushort Task { get; set; }

        /// <summary>One value for each keyword, the highest first.</summary>
        internal long[] Keywords { get; set; } = Array.Empty<long>();

        internal string? Template { get; set; }

        internal string? Description { get; set; }
    }

    /// <param name="providerName">Registered name of the provider.</param>
    /// <param name="session">Computer that has the provider.</param>
    /// <param name="culture">
    /// Language of the texts, or null for the one Windows chooses. Windows also chooses it for texts the provider doesn't
    /// have in this language.
    /// </param>
    internal ProviderMetadata(string providerName, EventLogSession session, CultureInfo? culture = null) {
        Name = providerName;
        _session = session;
        int language = WindowsMessageLanguage.Number(culture);
        _language = language == WindowsMessageLanguage.NoNumber ? 0 : language;
        _handle = Open(providerName, _language);
    }

    // Without a name it is Windows itself.
    private ProviderMetadata(EventLogSession session, int language) {
        Name = null!;
        _session = session;
        _language = language;
        _handle = Open(null, language);
    }

    internal string Name { get; }

    internal Guid Id => Read(PublisherMetadataPropertyId.PublisherGuid) is Guid id ? id : Guid.Empty;

    internal string? MessageFilePath => Read(PublisherMetadataPropertyId.MessageFilePath) as string;

    internal string? ResourceFilePath => Read(PublisherMetadataPropertyId.ResourceFilePath) as string;

    internal string? ParameterFilePath => Read(PublisherMetadataPropertyId.ParameterFilePath) as string;

    internal Uri? HelpLink => Read(PublisherMetadataPropertyId.HelpLink) is string { Length: > 0 } link ? new Uri(link) : null;

    internal string? DisplayName => ReadText(
        _handle,
        WindowsEventPropertyValue.ReadUInt32(Reader(PublisherMetadataPropertyId.PublisherMessageId)));

    internal IReadOnlyList<LogLink> LogLinks => _logLinks ??= ReadLogLinks();

    internal IReadOnlyList<NamedValue> Levels => ReadValues(PublisherMetadataPropertyId.Levels);

    internal IReadOnlyList<NamedValue> Tasks => ReadValues(PublisherMetadataPropertyId.Tasks);

    internal IReadOnlyList<NamedValue> Opcodes => ReadValues(PublisherMetadataPropertyId.Opcodes);

    internal IReadOnlyList<NamedValue> Keywords => ReadValues(PublisherMetadataPropertyId.Keywords);

    internal IReadOnlyList<EventDefinition> Events => ReadEvents();

    public void Dispose() {
        _windowsProvider?.Dispose();
        _handleInAnyLanguage?.Dispose();
        _handle.Dispose();
    }

    private WindowsEventNativeMethods.EventHandle HandleInAnyLanguage => _handleInAnyLanguage ??= Open(Name, 0);

    // Windows itself defines the standard levels, opcodes, tasks and keywords, and the texts of its first logs.
    private ProviderMetadata WindowsProvider => _windowsProvider ??= new ProviderMetadata(_session, _language);

    private WindowsEventNativeMethods.EventHandle Open(string? providerName, int language) {
        WindowsEventNativeMethods.EventHandle handle = EvtOpenPublisherMetadata(
            _session.Handle,
            providerName,
            null,
            language,
            0);
        if (!handle.IsInvalid) {
            return handle;
        }
        int error = Marshal.GetLastWin32Error();
        handle.Dispose();
        throw EventLogException.FromError(error);
    }

    private WindowsEventPropertyValue.Reader Reader(PublisherMetadataPropertyId property) => Reader(_handle, property);

    private static WindowsEventPropertyValue.Reader Reader(
        WindowsEventNativeMethods.EventHandle provider,
        PublisherMetadataPropertyId property) =>
        (int size, IntPtr buffer, out int used) => EvtGetPublisherMetadataProperty(provider, property, 0, size, buffer, out used);

    private object? Read(PublisherMetadataPropertyId property) => WindowsEventPropertyValue.Read(Reader(property));

    private IReadOnlyList<LogLink> ReadLogLinks() {
        using WindowsEventNativeMethods.EventHandle list =
            WindowsEventPropertyValue.ReadHandle(Reader(PublisherMetadataPropertyId.ChannelReferences));
        int count = ReadCount(list);
        var links = new List<LogLink>(count);
        for (int index = 0; index < count; index++) {
            string? logName = ReadItem(list, index, PublisherMetadataPropertyId.ChannelReferencePath) as string;
            uint id = ReadItemNumber(list, index, PublisherMetadataPropertyId.ChannelReferenceId);
            bool isImported = ReadItemNumber(list, index, PublisherMetadataPropertyId.ChannelReferenceFlags) == 1;
            string? displayName = ReadText(
                _handle,
                ReadItemNumber(list, index, PublisherMetadataPropertyId.ChannelReferenceMessageId));
            if (displayName == null && isImported) {
                uint message = logName?.ToUpperInvariant() switch {
                    "APPLICATION" => 256,
                    "SECURITY" => 257,
                    "SYSTEM" => 258,
                    _ => NoMessage
                };
                displayName = message == NoMessage ? null : WindowsProvider.ReadText(WindowsProvider._handle, message);
            }
            links.Add(new LogLink(id, logName, displayName, isImported));
        }
        return links;
    }

    private IReadOnlyList<NamedValue> ReadValues(PublisherMetadataPropertyId listProperty) {
        try {
            return ReadValues(_handle, listProperty);
        } catch (EventLogException) when (_language != 0) {
            // The tasks of classic providers are texts themselves, which this language may not have.
            return ReadValues(HandleInAnyLanguage, listProperty);
        }
    }

    private IReadOnlyList<NamedValue> ReadValues(
        WindowsEventNativeMethods.EventHandle provider,
        PublisherMetadataPropertyId listProperty) {

        // Name, value and message of a list follow it. A task has its event GUID between name and value.
        bool isTask = listProperty == PublisherMetadataPropertyId.Tasks;
        PublisherMetadataPropertyId nameProperty = listProperty + 1;
        PublisherMetadataPropertyId valueProperty = listProperty + (isTask ? 3 : 2);
        PublisherMetadataPropertyId messageProperty = valueProperty + 1;
        using WindowsEventNativeMethods.EventHandle list = WindowsEventPropertyValue.ReadHandle(Reader(provider, listProperty));
        int count = ReadCount(list);
        var values = new List<NamedValue>(count);
        for (int index = 0; index < count; index++) {
            string? name = ReadItem(list, index, nameProperty) as string;
            WindowsEventPropertyValue.Reader readValue = ItemReader(list, index, valueProperty);
            long value = listProperty switch {
                PublisherMetadataPropertyId.Keywords => unchecked((long)WindowsEventPropertyValue.ReadUInt64(readValue)),
                // The low half is the task the opcode belongs to.
                PublisherMetadataPropertyId.Opcodes => WindowsEventPropertyValue.ReadUInt32(readValue) >> 16,
                _ => unchecked((int)WindowsEventPropertyValue.ReadUInt32(readValue))
            };
            uint message = ReadItemNumber(list, index, messageProperty);
            string? displayName = message != NoMessage
                ? ReadText(provider, message)
                : Name == null
                    ? null
                    : FindWindowsText(listProperty, name, value);
            Guid eventGuid = isTask && ReadItem(list, index, PublisherMetadataPropertyId.TaskEventGuid) is Guid guid
                ? guid
                : Guid.Empty;
            values.Add(new NamedValue(name, displayName, value, eventGuid));
        }
        return values;
    }

    private string? FindWindowsText(PublisherMetadataPropertyId listProperty, string? name, long value) {
        if (!_windowsValues.TryGetValue(listProperty, out IReadOnlyList<NamedValue>? standard)) {
            standard = WindowsProvider.ReadValues(listProperty);
            _windowsValues[listProperty] = standard;
        }
        return standard.FirstOrDefault(item => item.Name == name && item.Value == value)?.DisplayName;
    }

    private IReadOnlyList<EventDefinition> ReadEvents() {
        using WindowsEventNativeMethods.EventHandle list = EvtOpenEventMetadataEnum(_handle, 0);
        if (list.IsInvalid) {
            throw EventLogException.FromError(Marshal.GetLastWin32Error());
        }
        var definitions = new List<EventDefinition>();
        while (true) {
            using WindowsEventNativeMethods.EventHandle item = EvtNextEventMetadata(list, 0);
            if (item.IsInvalid) {
                int error = Marshal.GetLastWin32Error();
                return error == ErrorNoMoreItems ? definitions : throw EventLogException.FromError(error);
            }
            WindowsEventPropertyValue.Reader ReadProperty(EventMetadataPropertyId property) =>
                (int size, IntPtr buffer, out int used) => EvtGetEventMetadataProperty(item, property, 0, size, buffer, out used);
            uint ReadNumber(EventMetadataPropertyId property) => WindowsEventPropertyValue.ReadUInt32(ReadProperty(property));
            byte channelId = unchecked((byte)ReadNumber(EventMetadataPropertyId.Channel));
            definitions.Add(new EventDefinition {
                Id = ReadNumber(EventMetadataPropertyId.EventId),
                Version = unchecked((byte)ReadNumber(EventMetadataPropertyId.Version)),
                ChannelId = channelId,
                LogName = LogLinks.FirstOrDefault(link => link.Id == channelId)?.LogName,
                Level = unchecked((byte)ReadNumber(EventMetadataPropertyId.Level)),
                Opcode = unchecked((byte)ReadNumber(EventMetadataPropertyId.Opcode)),
                Task = unchecked((ushort)ReadNumber(EventMetadataPropertyId.Task)),
                Keywords = SplitKeywords(WindowsEventPropertyValue.ReadUInt64(ReadProperty(EventMetadataPropertyId.Keyword))),
                Template = WindowsEventPropertyValue.Read(ReadProperty(EventMetadataPropertyId.Template)) as string,
                Description = ReadText(_handle, ReadNumber(EventMetadataPropertyId.MessageId))
            });
        }
    }

    private static long[] SplitKeywords(ulong mask) {
        var keywords = new List<long>();
        for (int bit = 63; bit >= 0; bit--) {
            ulong keyword = 1UL << bit;
            if ((mask & keyword) != 0) {
                keywords.Add(unchecked((long)keyword));
            }
        }
        return keywords.ToArray();
    }

    private static int ReadCount(WindowsEventNativeMethods.EventHandle list) =>
        EvtGetObjectArraySize(list, out int count)
            ? count
            : throw EventLogException.FromError(Marshal.GetLastWin32Error());

    private static WindowsEventPropertyValue.Reader ItemReader(
        WindowsEventNativeMethods.EventHandle list,
        int index,
        PublisherMetadataPropertyId property) =>
        (int size, IntPtr buffer, out int used) => EvtGetObjectArrayProperty(list, property, index, 0, size, buffer, out used);

    private static object? ReadItem(WindowsEventNativeMethods.EventHandle list, int index, PublisherMetadataPropertyId property) =>
        WindowsEventPropertyValue.Read(ItemReader(list, index, property));

    private static uint ReadItemNumber(WindowsEventNativeMethods.EventHandle list, int index, PublisherMetadataPropertyId property) =>
        WindowsEventPropertyValue.ReadUInt32(ItemReader(list, index, property));

    /// <summary>Returns a text of the provider with its inserts, such as %1, left in, or null when there is none.</summary>
    private string? ReadText(WindowsEventNativeMethods.EventHandle provider, uint messageId) {
        if (messageId == NoMessage) {
            return null;
        }
        string? text = FormatMessage(provider, messageId, out int error);
        if (text == null && _language != 0 && ReferenceEquals(provider, _handle)) {
            text = FormatMessage(HandleInAnyLanguage, messageId, out error);
        }
        return text != null ||
               error is ErrorEvtMessageNotFound or ErrorEvtMessageIdNotFound or ErrorEvtMessageLocaleNotFound or
                   ErrorResourceLanguageNotFound or ErrorMuiFileNotFound or ErrorResourceTypeNotFound
            ? text
            : throw EventLogException.FromError(error);
    }

    private static string? FormatMessage(WindowsEventNativeMethods.EventHandle provider, uint messageId, out int error) {
        using var buffer = new NativeEventBuffer();
        while (true) {
            error = EvtFormatMessage(
                provider.DangerousGetHandle(),
                IntPtr.Zero,
                unchecked((int)messageId),
                0,
                IntPtr.Zero,
                FormatMessageFlags.Id,
                buffer.Capacity / sizeof(char),
                buffer.Pointer,
                out int used) ? 0 : Marshal.GetLastWin32Error();
            int size = used * sizeof(char);
            bool isText = error is 0 or
                // Windows reports that the inserts have no values, but writes the text anyway.
                ErrorEvtUnresolvedValueInsert or ErrorEvtUnresolvedParameterInsert or ErrorEvtMaximumInsertsReached;
            if (isText && size <= buffer.Capacity) {
                // Some lengths count a second null character.
                return Marshal.PtrToStringUni(buffer.Pointer, used).TrimEnd('\0');
            }
            if ((isText || error == ErrorInsufficientBuffer) && size > buffer.Capacity) {
                buffer.EnsureCapacity(size);
                continue;
            }
            return null;
        }
    }
}
