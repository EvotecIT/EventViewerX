using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace EventViewerX.Native;

/// <summary>Refuses computers whose event log service port is blocked before a session is opened to them.</summary>
/// <remarks>
/// Windows opens remote event log sessions one at a time in each process. A computer that answers on port 135 but blocks the port
/// of its event log service holds that place for about 42 seconds, and every other computer waits for it. Giving up on the
/// session doesn't release it.
/// </remarks>
internal static class EventLogPortCheck {
    private const int ConnectTimeoutMilliseconds = 1500;
    private static readonly TimeSpan OpenAnswerLifetime = TimeSpan.FromMinutes(2);
    private static readonly ConcurrentDictionary<string, Answer> Answers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Throws when the port of the computer's event log service is known and doesn't accept connections.</summary>
    /// <remarks>Without a known port the session decides, as when another port than the endpoint mapper's stands for reachability.</remarks>
    /// <exception cref="EventLogPortBlockedException">The port is blocked.</exception>
    /// <exception cref="TimeoutException">The answer takes longer than the caller can wait. The next caller can still use it.</exception>
    internal static void EnsureOpen(
        string machineName,
        int rpcEndpointPort,
        int timeoutMilliseconds,
        CancellationToken cancellationToken,
        Func<string, int?>? findPort = null,
        Func<string, int, bool>? connects = null) {

        if (rpcEndpointPort != RpcEndpointMapper.Port ||
            Settings.RpcProbePort != RpcEndpointMapper.Port) {
            return;
        }
        Answer answer = Answers.AddOrUpdate(
            machineName,
            name => new Answer(name, findPort, connects),
            (name, known) => known.IsCurrent
                ? known
                : new Answer(name, findPort, connects));
        Task<int?> check = answer.BlockedPort.Value;
        if (!check.Wait(timeoutMilliseconds, cancellationToken)) {
            throw new TimeoutException(
                $"Timed out checking the event log service port on '{machineName}' after {timeoutMilliseconds} ms.");
        }
        if (check.Result is { } port) {
            throw new EventLogPortBlockedException(machineName, port);
        }
    }

    internal static void Forget(string machineName) => Answers.TryRemove(machineName, out _);

    internal static void ForgetAll() => Answers.Clear();

    private sealed class Answer {
        private readonly Stopwatch _age = new();

        internal Answer(
            string machineName,
            Func<string, int?>? findPort,
            Func<string, int, bool>? connects) {

            findPort ??= RpcEndpointMapper.FindEventLogPort;
            connects ??= AcceptsConnection;
            // On its own thread, so blocked computers don't use up the pool the connections need to complete.
            BlockedPort = new Lazy<Task<int?>>(() => Task.Factory.StartNew(
                () => {
                    int? port = findPort(machineName);
                    bool open = port is not { } known ||
                                connects(machineName, known) ||
                                connects(machineName, known);
                    _age.Start();
                    return open ? null : port;
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default));
        }

        /// <summary>The port when it is blocked, otherwise null.</summary>
        internal Lazy<Task<int?>> BlockedPort { get; }

        internal bool IsCurrent {
            get {
                if (!BlockedPort.IsValueCreated || !BlockedPort.Value.IsCompleted) {
                    return true;
                }
                if (BlockedPort.Value.Status != TaskStatus.RanToCompletion) {
                    return false;
                }
                return _age.Elapsed < (BlockedPort.Value.Result == null
                    ? OpenAnswerLifetime
                    : TimeSpan.FromSeconds(Settings.NegativeCacheTtlSeconds));
            }
        }
    }

    private static bool AcceptsConnection(string machineName, int port) =>
        RpcEndpointProbe.Probe(
            machineName,
            port,
            ConnectTimeoutMilliseconds,
            CancellationToken.None) == RpcEndpointProbeStatus.Connected;
}
