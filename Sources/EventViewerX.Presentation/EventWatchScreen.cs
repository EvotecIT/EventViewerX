using ConsoleMonster;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>Fills the screen with what a watch sees until it ends. A summary stays in the terminal.</summary>
public sealed class EventWatchScreen : IDisposable {
    private const string Region = "events";
    private readonly bool _handleCancelKey;
    private readonly CancellationTokenSource _stop = new();
    private LiveSession? _session;
    private Task _drawing = Task.CompletedTask;
    private readonly object _closing = new();
    private bool _closed;

    /// <summary>Creates a screen that is not shown yet.</summary>
    /// <param name="view">What the screen shows.</param>
    /// <param name="handleCancelKey">Whether Ctrl+C goes to the screen. A host that stops its own commands passes false.</param>
    public EventWatchScreen(EventLiveView view, bool handleCancelKey = true) {
        View = view ?? throw new ArgumentNullException(nameof(view));
        _handleCancelKey = handleCancelKey;
    }

    /// <summary>Whether this terminal can update a screen in place.</summary>
    public static bool IsSupported {
        get {
            TerminalProfile profile = Terminal.GetCurrentProfile();
            return profile.IsLive && !profile.IsOutputRedirected && !profile.IsContinuousIntegration;
        }
    }

    /// <summary>What the screen shows.</summary>
    public EventLiveView View { get; }

    /// <summary>Shows the screen.</summary>
    /// <param name="cancelled">Called when the user ends the screen.</param>
    public void Start(Action? cancelled = null) {
        _session = new LiveSession(new RegionWidget(Region), new LiveSessionOptions { PrintFinalState = false, HandleCancelKey = _handleCancelKey });
        _session.Start();
        if (cancelled != null) { _session.Cancellation.Register(cancelled); }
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
        _session!.Region(Region).Set(View.Screen(profile.Width, profile.Height));
    }

    /// <summary>Closes the screen and writes the summary in its place.</summary>
    /// <remarks>A second caller waits until the first one is done.</remarks>
    public void Dispose() {
        lock (_closing) {
            if (_closed) { return; }
            _closed = true;
            _stop.Cancel();
            _drawing.GetAwaiter().GetResult();
            if (_session != null) {
                _session.Stop();
                _session.Dispose();
                Terminal.Write(View.Summary(Terminal.GetCurrentProfile().Height / 2));
            }
            _stop.Dispose();
        }
    }
}
