namespace EventViewerX;

/// <summary>Changes for event forwarding on one computer. Nothing changes until <see cref="Apply"/> is called.</summary>
public sealed class EventForwardingPlan {
    private readonly List<(string Text, Action<CancellationToken> Run)> _steps = new();

    internal EventForwardingPlan(string target) => Target = target;

    /// <summary>Computer or subscription that the changes are for.</summary>
    public string Target { get; }

    /// <summary>The changes in plain words, in the order in which they are made.</summary>
    public IReadOnlyList<string> Changes => _steps.Select(static step => step.Text).ToArray();

    /// <summary>Whether anything has to change.</summary>
    public bool HasChanges => _steps.Count > 0;

    internal void Add(string text, Action<CancellationToken> run) => _steps.Add((text, run));

    /// <summary>Makes the changes in order. A failure names the change that could not be made and those already made.</summary>
    public void Apply(CancellationToken cancellationToken = default) {
        var done = new List<string>();
        foreach ((string text, Action<CancellationToken> run) in _steps) {
            cancellationToken.ThrowIfCancellationRequested();
            try {
                run(cancellationToken);
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                string before = done.Count == 0 ? string.Empty : " Already done: " + string.Join("; ", done) + ".";
                throw new InvalidOperationException($"Could not {char.ToLowerInvariant(text[0])}{text.Substring(1)}. {exception.Message.TrimEnd('.', ' ', '\r', '\n')}.{before}", exception);
            }
            done.Add(text);
        }
    }
}
