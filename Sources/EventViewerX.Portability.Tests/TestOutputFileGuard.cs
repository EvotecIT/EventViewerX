using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestOutputFileGuard : IDisposable {
    private readonly string _folder = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "evx-output-" + Guid.NewGuid().ToString("N"))).FullName;

    private string Existing => Path.Combine(_folder, "events.evtx");

    public TestOutputFileGuard() => File.WriteAllText(Existing, "original");

    public static TheoryData<string> Spellings => ["same", "relative", "parent", "quoted", "uri", "case", "linked file", "linked folder"];

    [Theory]
    [MemberData(nameof(Spellings))]
    public void OutputIsRefusedHoweverTheInputIsSpelled(string spelling) {
        if (Respell(Existing, spelling) is not string output) { return; }

        ArgumentException error = Assert.Throws<ArgumentException>(
            () => new OutputFileGuard().Input("--path", Existing).Output("--html", output).Validate());

        Assert.Contains("--html", error.Message);
        Assert.Contains("--path", error.Message);
    }

    [Theory]
    [MemberData(nameof(Spellings))]
    public void TwoNewOutputsCannotShareAFile(string spelling) {
        string first = Path.Combine(_folder, "new.json");
        if (Respell(first, spelling) is not string second) { return; }

        Assert.Throws<ArgumentException>(
            () => new OutputFileGuard().Output("--jsonl", first).Output("--summary-file", second).Validate());
        Assert.False(File.Exists(first));
    }

    [Theory]
    [InlineData("*.evtx")]
    [InlineData("")]
    public void WildcardsAndFoldersProtectTheFilesTheyContain(string pattern) {
        var guard = new OutputFileGuard().Input("--path", Path.Combine(_folder, pattern));

        Assert.Throws<ArgumentException>(() => guard.Output("--csv", Existing).Validate());
        new OutputFileGuard().Input("--path", Path.Combine(_folder, pattern))
            .Output("--csv", Path.Combine(_folder, "new.csv")).Validate();
    }

    [Fact]
    public void CsvReportsReserveTheirMetadataFile() =>
        Assert.Throws<ArgumentException>(() => new OutputFileGuard()
            .Input("--path", Existing + ".csv.metadata.json").CsvOutput("--csv", Existing + ".csv").Validate());

    [Fact]
    public void AStoreMayBeReadAndUpdatedButNotReplaced() {
        OutputFileGuard Stores() => new OutputFileGuard().Store("--store", Existing).Store("--write-findings-store", Existing);

        Stores().Validate();
        Assert.Throws<ArgumentException>(() => Stores().Output("--jsonl", Existing).Validate());
        Assert.Throws<ArgumentException>(() => Stores().Input("--path", Existing).Validate());
    }

    [Fact]
    public void NamesThatDifferOnlyInLetterCaseFollowTheFolder() {
        Exception? error = Record.Exception(() => new OutputFileGuard()
            .Output("--jsonl", Path.Combine(_folder, "new.json"))
            .Output("--trace-jsonl", Path.Combine(_folder, "NEW.json")).Validate());

        Assert.Equal(FileSystemPathIdentity.IsCaseSensitive(_folder), error == null);
    }

    [Fact]
    public void ASpaceIsPartOfTheNameWhereTheSystemAllowsIt() {
        if (OperatingSystem.IsWindows()) { return; }
        string spaced = File.CreateSymbolicLink(Path.Combine(_folder, "alias.html "), Existing).FullName;

        Assert.Throws<ArgumentException>(
            () => new OutputFileGuard().Input("--path", Existing).Output("--html", spaced).Validate());
        Assert.False(FileSystemPathIdentity.IsSameFile(Existing, Existing + " "));
    }

    [Fact]
    public void AFileThatCannotBeCheckedStopsTheCommand() {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess) { return; }
        string locked = Directory.CreateDirectory(Path.Combine(_folder, "locked")).FullName;
        string input = Path.Combine(locked, "events.evtx");
        File.WriteAllText(input, "original");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try {
            Assert.Throws<UnauthorizedAccessException>(
                () => new OutputFileGuard().Input("--path", input).Output("--html", Existing).Validate());
        } finally {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void AnInputOnAMissingShareDoesNotStopTheOtherInputs() {
        if (!OperatingSystem.IsWindows()) { return; }
        OutputFileGuard Inputs() => new OutputFileGuard().Input("--path", @"\\localhost\evx-missing-share\events.evtx", Existing);

        Inputs().Output("--html", Path.Combine(_folder, "new.html")).Validate();
        Assert.Throws<ArgumentException>(() => Inputs().Output("--html", Existing).Validate());
    }

    /// <summary>Returns another name for the file, or nothing where this system has none.</summary>
    private string? Respell(string path, string spelling) {
        string name = Path.GetFileName(path);
        switch (spelling) {
            case "same": return path;
            case "relative": return Path.GetRelativePath(Environment.CurrentDirectory, path);
            case "parent": return Path.Combine(_folder, "missing", "..", name);
            case "quoted": return "\"" + path + "\"";
            case "uri": return new Uri(path).AbsoluteUri;
            case "case": return FileSystemPathIdentity.IsCaseSensitive(path) ? null : Path.Combine(_folder, name.ToUpperInvariant());
        }
        // Creating links needs extra rights on Windows. The command tests cover hard links and junctions there.
        if (OperatingSystem.IsWindows()) { return null; }
        if (spelling == "linked file") {
            return File.CreateSymbolicLink(Path.Combine(_folder, "link"), path).FullName;
        }
        string folder = _folder + "-link";
        Directory.CreateSymbolicLink(folder, _folder);
        return Path.Combine(folder, name);
    }

    public void Dispose() {
        if (Directory.Exists(_folder + "-link")) { Directory.Delete(_folder + "-link"); }
        Directory.Delete(_folder, recursive: true);
    }
}
