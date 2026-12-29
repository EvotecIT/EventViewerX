namespace EventViewerX;

/// <summary>Changes for event forwarding on one computer or subscription. Nothing changes until <see cref="Apply"/> is called.</summary>
public sealed class EventForwardingPlan {
    private readonly List<(string? Text, Action<CancellationToken> Run)> _steps = new();
    private readonly List<string?> _replaced = new();
    private Func<EventForwardingPlan>? _create;

    internal EventForwardingPlan(string target) => Target = target;

    /// <summary>Creates a plan that is made again when it is applied, so that it never acts on settings that are gone.</summary>
    internal static EventForwardingPlan Create(Func<EventForwardingPlan> create) {
        EventForwardingPlan plan = create();
        plan._create = create;
        return plan;
    }

    /// <summary>Computer or subscription that the changes are for.</summary>
    public string Target { get; }

    /// <summary>The changes in plain words, in the order in which they are made.</summary>
    public IReadOnlyList<string> Changes => _steps.Where(static step => step.Text != null).Select(static step => step.Text!).ToArray();

    /// <summary>Whether anything has to change.</summary>
    public bool HasChanges => _steps.Any(static step => step.Text != null);

    /// <summary>Whether commands say nothing about this plan, because it only checks something.</summary>
    internal bool IsSilent { get; set; }

    /// <summary>Adds a change.</summary>
    /// <param name="text">What it does.</param>
    /// <param name="run">Makes the change.</param>
    /// <param name="replaced">The value that it replaces. The plan is refused when that is another one by then.</param>
    internal void Add(string text, Action<CancellationToken> run, string? replaced = null) {
        _steps.Add((text, run));
        _replaced.Add(replaced);
    }

    /// <summary>Adds a note that EventViewerX keeps for itself. It is not a change to announce.</summary>
    internal void AddNote(Action run, bool first = false) => _steps.Insert(first ? 0 : _steps.Count, (null, _ => run()));

    /// <summary>
    /// Makes the changes in order. A failure names the change that could not be made and those already made. When the
    /// settings have changed since the plan was made and need something else now, nothing is changed.
    /// </summary>
    public void Apply(CancellationToken cancellationToken = default) {
        EventForwardingPlan current = _create?.Invoke() ?? this;
        if (current.Target != Target || !current.Changes.SequenceEqual(Changes) || !current._replaced.SequenceEqual(_replaced)) {
            throw new InvalidOperationException($"The settings of {Target} have changed in the meantime, so nothing was changed. Run the command again.");
        }
        var done = new List<string>();
        foreach ((string? text, Action<CancellationToken> run) in current._steps) {
            cancellationToken.ThrowIfCancellationRequested();
            try {
                run(cancellationToken);
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                string before = done.Count == 0 ? string.Empty : " Already done: " + string.Join("; ", done) + ".";
                string failed = text ?? "Remember what was changed";
                throw new InvalidOperationException($"Could not {char.ToLowerInvariant(failed[0])}{failed.Substring(1)}. {exception.Message.TrimEnd('.', ' ', '\r', '\n')}.{before}", exception);
            }
            if (text != null) { done.Add(text); }
        }
    }
}
