using ConsoleMonster;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;
using EventViewerX.Presentation;

namespace EventViewerX.Cli;

/// <summary>Fills the screen with what a watch sees until it ends. A summary stays in the terminal.</summary>
internal sealed class EventWatchScreen : IDisposable {
    private const string Region = "events";
    private readonly EventLiveView _view;
    private readonly CancellationTokenSource _stop = new();
    private LiveSession? _session;
    private Task _drawing = Task.CompletedTask;
    private int _disposed;

    internal EventWatchScreen(string what, string computer) =>
        _view = new EventLiveView(what, computer);

    /// <summary>Terminals that cannot update in place get JSON lines, as before.</summary>
    internal static bool IsSupported {
        get {
            TerminalProfile profile = Terminal.GetCurrentProfile();
            return profile.IsLive && !profile.IsOutputRedirected && !profile.IsContinuousIntegration;
        }
    }

    internal void Add(object record) => _view.Add(record);

    internal void Start(Action cancelled) {
        _session = new LiveSession(new RegionWidget(Region), new LiveSessionOptions { PrintFinalState = false });
        _session.Start();
        _session.Cancellation.Register(cancelled);
        _drawing = DrawAsync(_stop.Token);
    }

    // A burst of events changes the screen a few times a second, not once per event. The chart also moves without events.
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
        TerminalProfile profile = Terminal.GetCurrentProfile();
        _session!.Region(Region).Set(_view.Screen(profile.Width, profile.Height));
    }

    public void Dispose() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }
        _stop.Cancel();
        _drawing.GetAwaiter().GetResult();
        if (_session != null) {
            _session.Stop();
            _session.Dispose();
            Terminal.Write(_view.Summary(Terminal.GetCurrentProfile().Height / 2));
        }
        _stop.Dispose();
    }
}
