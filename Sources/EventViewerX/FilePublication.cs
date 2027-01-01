using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace EventViewerX;

/// <summary>Owns file replacement and recovery across cooperating processes.</summary>
internal static class FilePublication {
    internal static IDisposable AcquireOwnership(string destination, CancellationToken cancellationToken = default) {
        string identity = FileSystemPathIdentity.GetIdentity(destination);
        string hash;
        using (var algorithm = SHA256.Create()) {
            hash = BitConverter.ToString(algorithm.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", string.Empty);
        }
        string name = (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? @"Global\" : string.Empty) + "EventViewerX.FilePublication." + hash;
        var mutex = new Mutex(false, name);
        try {
            var elapsed = Stopwatch.StartNew();
            while (true) {
                cancellationToken.ThrowIfCancellationRequested();
                bool acquired;
                try {
                    acquired = mutex.WaitOne(50);
                } catch (AbandonedMutexException) {
                    // The prior process exited. Its staged recovery files remain for inspection.
                    acquired = true;
                }
                if (acquired) {
                    return new Ownership(mutex);
                }
                if (elapsed.Elapsed >= TimeSpan.FromSeconds(30)) {
                    throw new TimeoutException($"Timed out waiting to publish '{destination}'.");
                }
            }
        } catch {
            mutex.Dispose();
            throw;
        }
    }

    /// <summary>Moves a finished file to its destination.</summary>
    /// <param name="temporaryPath">Finished file in the folder of the destination.</param>
    /// <param name="destination">File to create or replace.</param>
    /// <param name="overwrite">Replace an existing file.</param>
    /// <param name="previous">Optional path that receives the replaced file. The caller deletes it.</param>
    /// <param name="isOwned">The caller makes sure that nothing else writes the file, so it isn't reserved for the whole computer.</param>
    internal static void Promote(string temporaryPath, string destination, bool overwrite, string? previous = null, bool isOwned = false) {
        using (isOwned ? null : AcquireOwnership(destination)) {
            if (!overwrite) {
                File.Move(temporaryPath, destination);
                return;
            }
            if (!File.Exists(destination)) {
                try {
                    File.Move(temporaryPath, destination);
                    return;
                } catch (IOException) when (File.Exists(destination)) {
                    // A non-cooperating writer can create the destination after the check.
                }
            }
            string backup = previous ?? temporaryPath + ".recovery";
            try {
                // A native backup prevents ERROR_UNABLE_TO_MOVE_REPLACEMENT from
                // discarding the old file. It also retains metadata needed for recovery.
                File.Replace(temporaryPath, destination, backup);
            } catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException) {
                RestoreFailedReplacement(destination, backup, failure);
                throw;
            }
            if (previous == null) {
                DeleteBestEffort(backup);
            }
        }
    }

    /// <summary>
    /// Replaces two files that belong together. When the second one can't be replaced, the first one is put back. The
    /// first file stays owned until then, so that this can't undo what another writer published in the meantime.
    /// </summary>
    internal static void PromotePair(string temporaryPath, string destination, string secondTemporaryPath, string secondDestination) {
        string previous = temporaryPath + ".previous";
        using IDisposable ownership = AcquireOwnership(destination);
        Promote(temporaryPath, destination, overwrite: true, previous);
        try {
            Promote(secondTemporaryPath, secondDestination, overwrite: true);
        } catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or TimeoutException) {
            try {
                if (File.Exists(previous)) {
                    Promote(previous, destination, overwrite: true);
                } else {
                    File.Delete(destination);
                }
            } catch (Exception recoveryFailure) when (recoveryFailure is IOException or UnauthorizedAccessException or TimeoutException) {
                throw new FilePublicationRecoveryException(destination, previous, failure, recoveryFailure);
            }
            throw;
        }
        DeleteBestEffort(previous);
    }

    /// <summary>Writes a complete UTF-8 file. A failure leaves an existing file as it was.</summary>
    internal static void WriteText(string path, string contents, bool overwrite = true, bool isOwned = false) {
        string destination = Path.GetFullPath(path);
#if NET
        // The file behind a link is replaced, and not the link.
        if (new FileInfo(destination).LinkTarget != null) {
            destination = File.ResolveLinkTarget(destination, returnFinalTarget: true)?.FullName ?? destination;
        }
#endif
        string temporaryPath = Path.Combine(Path.GetDirectoryName(destination)!, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            // The file stays open, because the copied permissions can forbid to open it for writing again.
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))) {
                CopyAccess(destination, temporaryPath);
                writer.Write(contents);
            }
            Promote(temporaryPath, destination, overwrite, isOwned: isOwned);
        } finally {
            DeleteBestEffort(temporaryPath);
        }
    }

    /// <summary>Recovers the documented partial native replacement state without overwriting an unknown destination.</summary>
    internal static void RestoreFailedReplacement(string destination, string backup, Exception failure) {
        if (!File.Exists(backup)) {
            return;
        }
        try {
            // Error 1177 may have moved the old destination to the native backup.
            // A failed recovery must leave that backup intact, including its streams/ACLs.
            File.Move(backup, destination);
        } catch (Exception recoveryFailure) when (recoveryFailure is IOException || recoveryFailure is UnauthorizedAccessException) {
            throw new FilePublicationRecoveryException(destination, backup, failure, recoveryFailure);
        }
    }

    /// <summary>Whoever can't read the existing file must not be able to read its replacement either.</summary>
    private static void CopyAccess(string source, string destination) {
        if (!File.Exists(source)) {
            return;
        }
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            var access = new System.Security.AccessControl.FileSecurity();
            access.SetSecurityDescriptorBinaryForm(
                new FileInfo(source).GetAccessControl(System.Security.AccessControl.AccessControlSections.Access).GetSecurityDescriptorBinaryForm(),
                System.Security.AccessControl.AccessControlSections.Access);
            new FileInfo(destination).SetAccessControl(access);
            return;
        }
#if NET
        File.SetUnixFileMode(destination, File.GetUnixFileMode(source));
#endif
    }

    private static void DeleteBestEffort(string path) {
        try {
            File.Delete(path);
        } catch (IOException) {
        } catch (UnauthorizedAccessException) {
        }
    }

    private sealed class Ownership : IDisposable {
        private Mutex? mutex;
        internal Ownership(Mutex mutex) => this.mutex = mutex;
        public void Dispose() {
            Mutex? owned = mutex;
            if (owned != null) {
                mutex = null;
                owned.ReleaseMutex();
                owned.Dispose();
            }
        }
    }
}

/// <summary>Reports retained recovery data when a failed file replacement cannot be restored.</summary>
internal sealed class FilePublicationRecoveryException : IOException {
    internal FilePublicationRecoveryException(string destination, string backup, Exception failure, Exception recoveryFailure)
        : base($"Publication of '{destination}' failed and the original could not be restored. Recovery data remains at '{backup}'.",
            new AggregateException(failure, recoveryFailure)) { }
}
