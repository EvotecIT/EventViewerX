using System.Runtime.InteropServices;
using static EventViewerX.Native.WindowsEventNativeMethods;

namespace EventViewerX.Native;

/// <summary>Settings of one log. Changes apply after <see cref="SaveChanges"/>.</summary>
internal sealed unsafe class EventLogConfiguration : IDisposable {
    private readonly WindowsEventNativeMethods.EventHandle _handle;

    internal EventLogConfiguration(string logName, EventLogSession session) {
        LogName = logName;
        _handle = EvtOpenChannelConfig(session.Handle, logName, 0);
        if (_handle.IsInvalid) {
            int error = Marshal.GetLastWin32Error();
            _handle.Dispose();
            throw EventLogException.FromError(error);
        }
    }

    internal string LogName { get; }

    internal EventLogType LogType => (EventLogType)ReadNumber(ChannelConfigPropertyId.Type);

    internal EventLogIsolation LogIsolation => (EventLogIsolation)ReadNumber(ChannelConfigPropertyId.Isolation);

    internal bool IsClassicLog => ReadFlag(ChannelConfigPropertyId.ClassicEventLog);

    internal string? OwningProviderName => Read(ChannelConfigPropertyId.OwningPublisher) as string;

    internal IEnumerable<string> ProviderNames =>
        Read(ChannelConfigPropertyId.PublisherList) as string[] ?? Array.Empty<string>();

    internal int? ProviderLevel => (int?)(Read(ChannelConfigPropertyId.PublishingLevel) as uint?);

    internal long? ProviderKeywords => (long?)(Read(ChannelConfigPropertyId.PublishingKeywords) as ulong?);

    internal int? ProviderBufferSize => (int?)(Read(ChannelConfigPropertyId.PublishingBufferSize) as uint?);

    internal int? ProviderMinimumNumberOfBuffers => (int?)(Read(ChannelConfigPropertyId.PublishingMinimumBuffers) as uint?);

    internal int? ProviderMaximumNumberOfBuffers => (int?)(Read(ChannelConfigPropertyId.PublishingMaximumBuffers) as uint?);

    internal int? ProviderLatency => (int?)(Read(ChannelConfigPropertyId.PublishingLatency) as uint?);

    internal Guid? ProviderControlGuid => Read(ChannelConfigPropertyId.PublishingControlGuid) as Guid?;

    internal bool IsEnabled {
        get => ReadFlag(ChannelConfigPropertyId.Enabled);
        set => Write(ChannelConfigPropertyId.Enabled, value);
    }

    internal string? SecurityDescriptor {
        get => Read(ChannelConfigPropertyId.Access) as string;
        set => Write(ChannelConfigPropertyId.Access, value);
    }

    internal string? LogFilePath {
        get => Read(ChannelConfigPropertyId.LogFilePath) as string;
        set => Write(ChannelConfigPropertyId.LogFilePath, value);
    }

    internal long MaximumSizeInBytes {
        get => unchecked((long)WindowsEventPropertyValue.ReadUInt64(Reader(ChannelConfigPropertyId.MaximumSize)));
        set {
            var variant = new EventVariant { UInt64Value = checked((ulong)value), Type = (uint)VariantType.UInt64 };
            Write(ChannelConfigPropertyId.MaximumSize, &variant);
        }
    }

    internal EventLogMode LogMode {
        get => Read(ChannelConfigPropertyId.AutoBackup) is true
            ? EventLogMode.AutoBackup
            : Read(ChannelConfigPropertyId.Retention) is true
                ? EventLogMode.Retain
                : EventLogMode.Circular;
        set {
            if (value is not (EventLogMode.Circular or EventLogMode.AutoBackup or EventLogMode.Retain)) {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The log mode must be Circular, AutoBackup or Retain.");
            }
            Write(ChannelConfigPropertyId.AutoBackup, value == EventLogMode.AutoBackup);
            Write(ChannelConfigPropertyId.Retention, value != EventLogMode.Circular);
        }
    }

    internal void SaveChanges() {
        if (!EvtSaveChannelConfig(_handle, 0)) {
            throw EventLogException.FromError(Marshal.GetLastWin32Error());
        }
    }

    public void Dispose() => _handle.Dispose();

    private WindowsEventPropertyValue.Reader Reader(ChannelConfigPropertyId property) =>
        (int size, IntPtr buffer, out int used) => EvtGetChannelConfigProperty(_handle, property, 0, size, buffer, out used);

    private object? Read(ChannelConfigPropertyId property) => WindowsEventPropertyValue.Read(Reader(property));

    private uint ReadNumber(ChannelConfigPropertyId property) => WindowsEventPropertyValue.ReadUInt32(Reader(property));

    private bool ReadFlag(ChannelConfigPropertyId property) => Read(property) is true;

    private void Write(ChannelConfigPropertyId property, bool value) {
        var variant = new EventVariant { UInt32Value = value ? 1u : 0u, Type = (uint)VariantType.Boolean };
        Write(property, &variant);
    }

    private void Write(ChannelConfigPropertyId property, string? value) {
        fixed (char* text = value) {
            var variant = new EventVariant {
                PointerValue = (IntPtr)text,
                Type = (uint)(value == null ? VariantType.Null : VariantType.String)
            };
            Write(property, &variant);
        }
    }

    private void Write(ChannelConfigPropertyId property, EventVariant* value) {
        if (!EvtSetChannelConfigProperty(_handle, property, 0, value)) {
            throw EventLogException.FromError(Marshal.GetLastWin32Error());
        }
    }
}
