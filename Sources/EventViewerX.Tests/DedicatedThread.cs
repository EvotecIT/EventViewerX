namespace EventViewerX.Tests;

/// <summary>
/// Runs test work on its own thread. xUnit runs tests on pool threads, so a few blocking tests can occupy the whole
/// pool and work queued there may start only after a test's time limit has passed.
/// </summary>
internal static class DedicatedThread {
    internal static Task Run(Action work) => Task.Factory.StartNew(
        work,
        CancellationToken.None,
        TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach,
        TaskScheduler.Default);

    internal static Task<T> Run<T>(Func<T> work) => Task.Factory.StartNew(
        work,
        CancellationToken.None,
        TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach,
        TaskScheduler.Default);
}
