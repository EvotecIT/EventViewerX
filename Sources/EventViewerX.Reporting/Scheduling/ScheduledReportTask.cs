using System.Globalization;
using System.Xml;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Describes a task for the Task Scheduler of Windows.</summary>
internal static class ScheduledReportTask {
    private const string Namespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const string LocalSystem = "S-1-5-18";

    /// <summary>Creates the definition that Windows registers.</summary>
    /// <param name="plan">Setup of the report.</param>
    /// <param name="modulePath">Full path of the module file.</param>
    /// <param name="testNew">Tests the setup that is waiting, and has no schedule.</param>
    /// <param name="now">Current local time.</param>
    internal static string CreateXml(ScheduledReportPlan plan, string modulePath, bool testNew, DateTime now) {
        var text = new StringBuilder();
        using (var xml = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true })) {
            xml.WriteStartElement("Task", Namespace);
            xml.WriteAttributeString("version", "1.2");
            xml.WriteStartElement("RegistrationInfo");
            Element(xml, "Author", "EventViewerX");
            Element(xml, "Description", testNew
                ? $"Tests the event report '{plan.Name}' once. Register-EVXReport deletes this task afterwards."
                : $"Creates the event report '{plan.Name}'. Change it with Register-EVXReport and remove it with Unregister-EVXReport.");
            xml.WriteEndElement();
            xml.WriteStartElement("Triggers");
            if (!testNew) { WriteTrigger(xml, plan.Trigger, now); }
            xml.WriteEndElement();
            xml.WriteStartElement("Principals");
            xml.WriteStartElement("Principal");
            xml.WriteAttributeString("id", "Author");
            Element(xml, "UserId", plan.RunAs ?? LocalSystem);
            // Windows gets the password of a group managed service account from the domain by itself.
            if (plan.RunAs != null) { Element(xml, "LogonType", "Password"); }
            Element(xml, "RunLevel", "HighestAvailable");
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteStartElement("Settings");
            Element(xml, "MultipleInstancesPolicy", "IgnoreNew");
            Element(xml, "DisallowStartIfOnBatteries", "false");
            Element(xml, "StopIfGoingOnBatteries", "false");
            Element(xml, "AllowHardTerminate", "true");
            Element(xml, "StartWhenAvailable", testNew ? "false" : "true");
            Element(xml, "ExecutionTimeLimit", "PT4H");
            xml.WriteEndElement();
            xml.WriteStartElement("Actions");
            xml.WriteAttributeString("Context", "Author");
            xml.WriteStartElement("Exec");
            Element(xml, "Command", Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"));
            Element(xml, "Arguments", CreateArguments(plan.Name, modulePath, testNew));
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        return text.ToString();
    }

    internal static string CreateArguments(string name, string modulePath, bool testNew) {
        string script = $"try {{ Import-Module -Name {Quote(modulePath)} -ErrorAction Stop; Invoke-EVXReport -Name {Quote(ScheduledReportPlanValidator.RequireName(name))}" +
            (testNew ? " -Test -NewSetup" : " -Scheduled") + " -ErrorAction Stop | Out-Null; exit 0 } catch { exit 1 }";
        return $"-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -Command \"{script}\"";
    }

    /// <summary>Returns the next time that a schedule applies to.</summary>
    internal static DateTime GetFirstRun(ScheduledReportTrigger trigger, DateTime now) {
        DateTime next = now.Date + trigger.At;
        while (next <= now || trigger.Days.Count > 0 && !trigger.Days.Contains(next.DayOfWeek)) { next = next.AddDays(1); }
        return next;
    }

    private static void WriteTrigger(XmlWriter xml, ScheduledReportTrigger trigger, DateTime now) {
        xml.WriteStartElement("CalendarTrigger");
        Element(xml, "StartBoundary", GetFirstRun(trigger, now).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
        Element(xml, "Enabled", "true");
        if (trigger.Days.Count == 0) {
            xml.WriteStartElement("ScheduleByDay");
            Element(xml, "DaysInterval", "1");
        } else {
            xml.WriteStartElement("ScheduleByWeek");
            Element(xml, "WeeksInterval", "1");
            xml.WriteStartElement("DaysOfWeek");
            foreach (DayOfWeek day in trigger.Days.OrderBy(static day => day)) { Element(xml, day.ToString(), string.Empty); }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void Element(XmlWriter xml, string name, string value) => xml.WriteElementString(name, Namespace, value);

    // PowerShell also ends a string at the typographic quotes. A path of Windows can't have a double quote.
    private static string Quote(string value) {
        if (value.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0) { throw new ArgumentException($"'{value}' can't be used in a scheduled task."); }
        return "'" + string.Concat(value.Select(static item => item is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B' ? new string(item, 2) : item.ToString())) + "'";
    }
}
