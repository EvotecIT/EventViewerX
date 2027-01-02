using System;
using System.IO;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestCheckpointReservation {
    [Fact]
    public void OneRunAtATimeHasAKey() {
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
        try {
            string path = Path.Combine(folder, "state.json");
            using (EventCheckpointStore.Reserve(path, "job")) {
                Assert.Contains("Another run", Assert.Throws<InvalidOperationException>(() => EventCheckpointStore.Reserve(path, "job")).Message);
                EventCheckpointStore.Reserve(path, "other").Dispose();
            }
            EventCheckpointStore.Reserve(path, "job").Dispose();
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AnotherProblemWithTheFileIsNotAnotherRun() {
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
        try {
            string path = Path.Combine(folder, "state.json");
            // A folder in its place can't be opened as a file.
            Directory.CreateDirectory(EventCheckpointStore.GetReservationPath(path, "job"));
            Assert.Throws<UnauthorizedAccessException>(() => EventCheckpointStore.Reserve(path, "job"));
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }
}
