using OfficeIMO;
using OfficeIMO.Excel;

namespace EventViewerX.Reporting;

internal static class EventReportWorkbook {
    /// <summary>Adds a worksheet whose light heading and label fills keep the dark cell text readable.</summary>
    internal static ExcelReportBuilder AddReportSheet(ExcelDocument document, string name) =>
        document.AddSheet(name).Report(new ExcelReportOptions {
            SectionHeaderFill = OfficeColor.Parse("#D9E1F2"),
            KeyFill = OfficeColor.Parse("#F2F2F2")
        });
}
