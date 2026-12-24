namespace EventViewerX.Native;

internal sealed class RegisteredManifestEventProvider :
    IManifestEventProvider,
    IDisposable {

    private readonly Guid _providerId;
    private readonly ReaderWriterLockSlim _lifetimeLock =
        new(LockRecursionPolicy.NoRecursion);
    private ulong _registrationHandle;
    private bool _disposed;

    internal RegisteredManifestEventProvider(Guid providerId) {
        _providerId = providerId;
        uint status = WindowsManifestEventProvider.Register(
            providerId,
            out _registrationHandle);
        if (status != 0) {
            throw new System.ComponentModel.Win32Exception(
                checked((int)status),
                $"Windows could not register event provider '{providerId}'.");
        }
    }

    public ManifestEventNativeResult Write(
        ManifestEventDefinition definition,
        IReadOnlyList<object?> payload,
        Guid? activityId,
        Guid? relatedActivityId) {

        _lifetimeLock.EnterReadLock();
        try {
            if (_disposed) {
                throw new ObjectDisposedException(
                    nameof(RegisteredManifestEventProvider));
            }
            if (definition.ProviderId != _providerId) {
                throw new ArgumentException(
                    "The event definition belongs to a different provider.",
                    nameof(definition));
            }
            return WindowsManifestEventProvider.WriteRegistered(
                _registrationHandle,
                definition,
                payload,
                activityId,
                relatedActivityId);
        } finally {
            _lifetimeLock.ExitReadLock();
        }
    }

    public void Dispose() {
        _lifetimeLock.EnterWriteLock();
        try {
            if (_disposed) {
                return;
            }
            _disposed = true;
            if (_registrationHandle != 0) {
                WindowsManifestEventProvider.Unregister(
                    _registrationHandle);
                _registrationHandle = 0;
            }
        } finally {
            _lifetimeLock.ExitWriteLock();
        }
    }
}
