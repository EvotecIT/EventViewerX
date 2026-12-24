using System.Runtime.InteropServices;

namespace EventViewerX.Native;

internal sealed unsafe class WindowsManifestEventProvider :
    IManifestEventProvider {

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventDescriptor {
        internal ushort Id;
        internal byte Version;
        internal byte Channel;
        internal byte Level;
        internal byte Opcode;
        internal ushort Task;
        internal ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventDataDescriptor {
        internal ulong Pointer;
        internal uint Size;
        internal uint Reserved;
    }

    public ManifestEventNativeResult Write(
        ManifestEventDefinition definition,
        IReadOnlyList<object?> payload,
        Guid? activityId,
        Guid? relatedActivityId) {

        uint status = Register(
            definition.ProviderId,
            out ulong registrationHandle);
        if (status != 0) {
            return new ManifestEventNativeResult(status, hasListener: false);
        }

        try {
            return WriteRegistered(
                registrationHandle,
                definition,
                payload,
                activityId,
                relatedActivityId);
        } finally {
            Unregister(registrationHandle);
        }
    }

    internal static uint Register(
        Guid providerId,
        out ulong registrationHandle) {

        return EventRegister(
            ref providerId,
            IntPtr.Zero,
            IntPtr.Zero,
            out registrationHandle);
    }

    internal static void Unregister(ulong registrationHandle) {
        EventUnregister(registrationHandle);
    }

    internal static ManifestEventNativeResult WriteRegistered(
        ulong registrationHandle,
        ManifestEventDefinition definition,
        IReadOnlyList<object?> payload,
        Guid? activityId,
        Guid? relatedActivityId) {

        var descriptor = new EventDescriptor {
            Id = checked((ushort)definition.Id),
            Version = definition.Version,
            Channel = definition.Channel,
            Level = definition.Level,
            Opcode = definition.Opcode,
            Task = definition.Task,
            Keyword = unchecked((ulong)definition.Keywords)
        };
        using var buffer =
            new ManifestEventPayloadBuffer(definition, payload);
        // EventWriteTransfer reports success when no session collects the
        // event, so the enabled state has to be read separately.
        bool hasListener = EventEnabled(
            registrationHandle,
            ref descriptor);
        Guid activity = activityId.GetValueOrDefault();
        Guid relatedActivity = relatedActivityId.GetValueOrDefault();
        // A null activity keeps the calling thread's current activity ID,
        // which is also what EventWrite does.
        uint status = EventWriteTransfer(
            registrationHandle,
            ref descriptor,
            activityId.HasValue ? &activity : null,
            relatedActivityId.HasValue ? &relatedActivity : null,
            checked((uint)buffer.Descriptors.Length),
            buffer.Descriptors.Length == 0
                ? null
                : buffer.Descriptors);
        return new ManifestEventNativeResult(status, hasListener);
    }

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern uint EventRegister(
        ref Guid providerId,
        IntPtr enableCallback,
        IntPtr callbackContext,
        out ulong registrationHandle);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool EventEnabled(
        ulong registrationHandle,
        ref EventDescriptor eventDescriptor);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern uint EventWriteTransfer(
        ulong registrationHandle,
        ref EventDescriptor eventDescriptor,
        Guid* activityId,
        Guid* relatedActivityId,
        uint userDataCount,
        [In] EventDataDescriptor[]? userData);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern uint EventUnregister(
        ulong registrationHandle);
}
