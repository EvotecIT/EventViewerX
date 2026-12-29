using EventViewerX.Sigma;

namespace EventViewerX.Cli;

internal static partial class Program {
    /// <summary>Refuses a command line that would write over one of its inputs or use one file for two outputs.</summary>
    private static void ValidateFilePaths(CliArguments options) {
        var files = new OutputFileGuard();
        OutputFileGuard Input(string name) => files.Input("--" + name, options.Get(name));
        OutputFileGuard Inputs(string name) => files.Input("--" + name, options.GetMany(name));
        OutputFileGuard Store(string name) => files.Store("--" + name, options.Get(name));
        OutputFileGuard Output(string name) => files.Output("--" + name, options.Get(name));

        switch (options.Command) {
            case "query":
            case "report":
            case "measure":
                Inputs("path");
                Input("definition");
                Input("portable-evtx-executable");
                Input("privacy-key-file");
                if (options.Get("where") is string predicate && File.Exists(predicate)) { Input("where"); }
                AddMailProfileStores(files, options);
                Store("store");
                Store("write-store");
                Store("context-store");
                Output("html");
                Output("excel");
                files.CsvOutput("--csv", options.Get("csv"));
                Output("email-html");
                if (options.Get("email-html") is string email) {
                    files.Output("--email-html (text copy)", Path.ChangeExtension(email, ".txt"));
                }
                Output("bundle");
                Output("summary-file");
                break;
            case "detect":
                Inputs("path");
                files.Input("--sigma", SigmaRuleFiles.Resolve(options.GetMany("sigma")));
                Inputs("pack");
                Input("tuning");
                Input("coverage");
                Input("secret-file");
                Input("portable-evtx-executable");
                Store("store");
                Store("write-findings-store");
                Output("jsonl");
                Output("trace-jsonl");
                Output("sigma-skipped-jsonl");
                Output("report-html");
                files.CsvOutput("--report-csv", options.Get("report-csv"));
                Output("report-excel");
                break;
            case "watch":
                Input("definition");
                AddMailProfileStores(files, options);
                Store("checkpoint-store");
                Output("outbox");
                Output("jsonl");
                Output("ready-file");
                Output("summary-file");
                break;
            case "forward":
                Inputs("path");
                Input("secret-file");
                Store("checkpoint-store");
                Output("summary-file");
                break;
            case "diagnostics":
                Input("path");
                Store("checkpoint");
                break;
            case "investigation":
                foreach (string name in new[] { "log", "dsreg", "facts", "registry", "attachment" }) { Inputs(name); }
                Output("html");
                break;
            case "provider":
                Input("definition");
                Input("baseline");
                Output("output");
                break;
            case "store":
                Input("backup");
                Store("path");
                Output("output");
                break;
        }
        files.Validate();
    }

    /// <summary>Replaces folders and patterns in --path with the saved files in them. Other names stay as they were typed.</summary>
    private static void ExpandPaths(CliArguments options) {
        if (options.Command is not ("query" or "report" or "measure" or "detect" or "forward") || !options.Has("path")) {
            return;
        }
        options.Set("path", options.GetMany("path")
            .SelectMany(static path => {
                bool isPattern = path.IndexOfAny(['*', '?']) >= 0 && !File.Exists(path);
                if (!isPattern && !Directory.Exists(path)) {
                    return [path];
                }
                string[] files = EventQueryPlanner.ExpandFilePaths([path]);
                return files.Length > 0 ? files : throw new FileNotFoundException(isPattern
                    ? $"No file matches --path '{path}'."
                    : $"The folder '{path}' has no .evtx files.");
            })
            .DistinctBy(static path => Path.GetFullPath(path), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .ToArray());
    }

    private static void AddMailProfileStores(OutputFileGuard files, CliArguments options) {
        files.Input("--mail-profile-store", options.Get("mail-profile-store"));
        if (options.Get("mail-profile") != null) {
            files.Input("the mail profile store", EventNotificationMailDelivery.ResolveStorePaths(options.Get("mail-profile-store")));
        }
    }
}
