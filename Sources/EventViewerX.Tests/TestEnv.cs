using System.Security.Principal;

namespace EventViewerX.Tests;

internal static class TestEnv
{
    internal static bool IsAdmin()
    {
        try
        {
            using WindowsIdentity id = WindowsIdentity.GetCurrent();
            WindowsPrincipal principal = new(id);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    internal static bool CanReadLog(string logName)
    {
        try
        {
            return EventLogSession.Local.ReadEventTime(logName, newest: true, timeoutMilliseconds: 250) != null;
        }
        catch
        {
            return false;
        }
    }
}
