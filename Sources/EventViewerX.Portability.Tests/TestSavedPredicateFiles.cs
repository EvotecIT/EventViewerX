using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestSavedPredicateFiles {
    [Fact]
    public void SavingOnUnixKeepsTheLinkAndTheModeOfItsReadOnlyTarget() {
        if (OperatingSystem.IsWindows()) {
            return;
        }
        string folder = Directory.CreateTempSubdirectory("evx-predicate-").FullName;
        try {
            string target = Path.Combine(folder, "target.json");
            string link = Path.Combine(folder, "link.json");
            File.WriteAllText(target, "old");
            File.SetUnixFileMode(target, UnixFileMode.UserRead);
            File.CreateSymbolicLink(link, target);

            EventPredicate.Compare("Who", EventPredicateOperator.Equal, "alex").Save(link);

            Assert.Equal(target, new FileInfo(link).LinkTarget);
            Assert.Contains("alex", File.ReadAllText(target), StringComparison.Ordinal);
            Assert.Equal(UnixFileMode.UserRead, File.GetUnixFileMode(target));
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }
}
