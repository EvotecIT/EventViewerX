using ConsoleMonster;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;
using EventViewerX.Presentation;

namespace EventViewerX.Cli;

/// <summary>Keeps the totals and newest events of a watch on screen until it ends. The last state stays in the terminal.</summary>
internal sealed class EventWatchScreen : IDisposable {
    private const string Region = "events";
    private readonly EventLiveView _view;
    private readonly CancellationTokenSource _stop = new();
    private LiveSession? _session;
    private Task _drawing = Task.CompletedTask;
    private int _changed = 1;
    private int _disposed;

    internal EventWatchScreen(string what, string computer) =>
        _view = new EventLiveView($"Waiting for {what} on {computer}. Press Ctrl+C to stop.");

    /// <summary>Terminals that cannot update in place get JSON lines, as before.</summary>
    internal static bool IsSupported {
        get {
            TerminalProfile profile = Terminal.GetCurrentProfile();
            return profile.IsLive && !profile.IsOutputRedirected && !profile.IsContinuousIntegration;
        }
    }

    internal void Add(object record) {
        _view.Add(record);
        Interlocked.Exchange(ref _changed, 1);
    }

    internal void Start(Action cancelled) {
        _session = new LiveSession(new RegionWidget(Region), new LiveSessionOptions { Mode = LiveMode.Inline, PrintFinalState = true });
        _session.Start();
        _session.Cancellation.Register(cancelled);
        _drawing = DrawAsync(_stop.Token);
    }

    // A burst of events changes the screen a few times a second, not once per event.
    private async Task DrawAsync(CancellationToken token) {
        try {
            while (true) {
                Draw();
                await Task.Delay(250, token).ConfigureAwait(false);
            }
        } catch (OperationCanceledException) when (token.IsCancellationRequested) {
        }
    }

    private void Draw() {
        if (Interlocked.Exchange(ref _changed, 0) == 0) { return; }
        // Headings, totals and charts take about half of the screen.
        _session!.Region(Region).Set(_view.Build(Terminal.GetCurrentProfile().Height / 2));
    }

    public void Dispose() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }
        _stop.Cancel();
        _drawing.GetAwaiter().GetResult();
        if (_session != null) {
            Draw();
            _session.Stop();
            _session.Dispose();
        }
        _stop.Dispose();
    }
}
