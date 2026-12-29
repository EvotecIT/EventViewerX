namespace EventViewerX.Cli;

/// <summary>Cancels the running command on Ctrl+C. Pressing it again ends the program at once.</summary>
internal sealed class ConsoleCancellation : IDisposable {
    private readonly CancellationTokenSource _source = new();
    private readonly object _gate = new();
    private bool _isListening;
    private bool _isDisposed;

    /// <summary>Listens from the first use on, so Ctrl+C still ends a command that never asks for it.</summary>
    internal CancellationToken Token {
        get {
            if (!_isListening) {
                _isListening = true;
                Console.CancelKeyPress += Cancel;
            }
            return _source.Token;
        }
    }

    private void Cancel(object? sender, ConsoleCancelEventArgs args) {
        lock (_gate) {
            if (!_isDisposed && !_source.IsCancellationRequested) {
                args.Cancel = true;
                _source.Cancel();
            }
        }
    }

    public void Dispose() {
        lock (_gate) {
            _isDisposed = true;
            Console.CancelKeyPress -= Cancel;
            _source.Dispose();
        }
    }
}
