using OfficeIMO;
using OfficeIMO.Excel;

namespace EventViewerX.Reporting;

/// <summary>Fonts, colours, and fills shared by the Excel reports.</summary>
internal static class EventReportWorkbook {
    // Readers and templates built around these reports expect Calibri and the Office accent colours,
    // which also drive the table style and chart series.
    private static readonly OfficeTheme Theme = CreateTheme();

    internal static ExcelDocument Create(string path) =>
        ExcelDocument.Create(path, new ExcelCreateOptions { Theme = Theme });

    /// <summary>Adds a worksheet whose light heading and label fills keep the dark cell text readable.</summary>
    internal static ExcelReportBuilder AddReportSheet(ExcelDocument document, string name) =>
        document.AddSheet(name).Report(new ExcelReportOptions {
            Theme = Theme,
            SectionHeaderFill = OfficeColor.Parse("#D9E1F2"),
            KeyFill = OfficeColor.Parse("#F2F2F2")
        });

    private static OfficeTheme CreateTheme() {
        var calibri = new OfficeThemeFont("Calibri", new[] { "Carlito", "Arial", "sans-serif" });
        OfficeTheme theme = OfficeTheme.Default;
        return theme
            .WithName("EventViewerX")
            .WithFonts(new OfficeThemeFonts(new OfficeThemeFont("Cambria", new[] { "Caladea", "serif" }), calibri))
            .WithPalette(theme.Palette.With(
                text: OfficeColor.Parse("#000000"),
                accent1: OfficeColor.Parse("#4F81BD"),
                accent2: OfficeColor.Parse("#C0504D"),
                accent3: OfficeColor.Parse("#9BBB59"),
                accent4: OfficeColor.Parse("#8064A2"),
                accent5: OfficeColor.Parse("#4BACC6"),
                accent6: OfficeColor.Parse("#F79646")))
            .WithChartStyle(theme.ChartStyle.With(axisFont: calibri, titleFont: calibri));
    }
}
