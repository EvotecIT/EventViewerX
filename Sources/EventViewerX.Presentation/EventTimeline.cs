using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace EventViewerX.Presentation;

/// <summary>Events over time as bars: the serious ones at the bottom in their own color, with times below and what one bar covers.</summary>
/// <remarks>Heights stay true. A dot below the bar marks serious events that are too few to color a part of it.</remarks>
internal sealed class EventTimeline : IWidget {
    private static readonly long[] Steps = new[] { 1, 2, 5, 10, 15, 20, 30, 60, 120, 180, 300, 600, 900, 1200, 1800, 3600, 7200, 10800, 14400, 21600, 28800, 43200, 86400, 172800, 604800 }
        .Select(static seconds => seconds * TimeSpan.TicksPerSecond).ToArray();

    private static readonly ThemeToken[] Roles = { ThemeToken.Fail, ThemeToken.Warn, ThemeToken.Series1 };
    private readonly EventActivity _activity;
    private readonly string[] _names;
    private readonly int _rows;
    private readonly DateTime? _start;
    private readonly DateTime? _end;

    /// <param name="activity">Counts to draw.</param>
    /// <param name="names">What serious, warning and other events are called in the line below the chart.</param>
    /// <param name="rows">Height of the bars.</param>
    /// <param name="startUtc">Start of the chart when it is earlier than the first event.</param>
    /// <param name="endUtc">End of the chart when it is later than the last event, such as now.</param>
    internal EventTimeline(EventActivity activity, string[] names, int rows = 4, DateTime? startUtc = null, DateTime? endUtc = null) {
        _activity = activity;
        _names = names;
        _rows = rows;
        _start = startUtc;
        _end = endUtc;
    }

    internal static ThemeToken Role(EventWeight weight) => Roles[(int)weight];

    /// <inheritdoc />
    public Size Measure(Constraints constraints, RenderContext context) => new(constraints.MaxWidth, _rows + 3);

    /// <inheritdoc />
    public void Render(Region region, RenderContext context) {
        if (_activity.First == null || region.Height < 4 || region.Width < 20) { return; }
        int rows = Math.Min(_rows, region.Height - 3);
        DateTime first = _start < _activity.First ? _start.Value : _activity.First.Value;
        DateTime last = _end > _activity.Last ? _end.Value : _activity.Last!.Value;
        const int gutter = 6;
        int width = region.Width - gutter;
        TimeSpan offset = first.ToLocalTime() - first;
        (long step, int bars, int size) = Fit(first + offset, last + offset, width);
        // Bars start at round local times: 14:00, 14:10 and so on.
        long origin = (first + offset).Ticks / step * step;
        var start = new DateTime(origin - offset.Ticks, DateTimeKind.Utc);
        long[][] parts = _activity.Parts(start, step, bars);
        long[] totals = parts.Select(static counts => counts.Sum()).ToArray();
        long peak = Math.Max(1, totals.Max());
        Style muted = context.Style(ThemeToken.Muted);
        string top = Compact(peak);
        region.Write(Math.Max(0, gutter - 1 - top.Length), 0, top, muted);
        for (int bar = 0; bar < bars; bar++) {
            DrawBar(region, context, gutter + bar * size, size > 2 ? size - 1 : size, rows, parts[bar], totals[bar], peak);
        }
        DrawTimes(region.Sub(gutter, rows + 1, width, 1), start, step, bars, size, first.ToLocalTime(), last.ToLocalTime(), muted);
        int busiest = Array.IndexOf(totals, totals.Max());
        DrawCaption(region.Sub(gutter, rows + 2, width, 1), context, step, start.AddTicks(busiest * step).ToLocalTime(), totals[busiest]);
    }

    /// <summary>The shortest bar length, which shows the most, unless it leaves a good part of the width empty.</summary>
    private static (long Step, int Bars, int Size) Fit(DateTime first, DateTime last, int width) {
        (long Step, int Bars, int Size) best = default;
        long step = Steps[0];
        for (int index = 0; index < Steps.Length || best.Bars == 0; index++) {
            step = index < Steps.Length ? Steps[index] : step * 2;
            long bars = last.Ticks / step - first.Ticks / step + 1;
            if (bars > width) { continue; }
            int size = Math.Min(8, (int)(width / bars));
            if (best.Bars == 0 || best.Bars * best.Size < width * 0.85 && bars * size > best.Bars * best.Size) { best = (step, (int)bars, size); }
        }
        return best;
    }

    private static void DrawBar(Region region, RenderContext context, int x, int width, int rows, long[] counts, long total, long peak) {
        if (total == 0) {
            region.HorizontalLine(x, rows - 1, width, context.Glyphs.VerticalRamp[0], context.Style(ThemeToken.Border));
            return;
        }
        int eighths = Math.Max(1, (int)Math.Round((double)total / peak * rows * 8));
        bool seen = false;
        for (int row = 0; row < rows && eighths > row * 8; row++) {
            // The color of a cell is the group in its middle.
            double middle = (row * 8 + Math.Min(8, eighths - row * 8) / 2.0) / eighths * total;
            int weight = middle < counts[0] ? 0 : middle < counts[0] + counts[1] ? 1 : 2;
            seen |= weight == 0 || weight == 1 && counts[0] == 0;
            int fill = Math.Min(8, eighths - row * 8);
            string glyph = !context.HasColor && weight == 0 ? "x" : !context.HasColor && weight == 1 ? "!"
                : fill == 8 ? context.Glyphs.Get(Glyph.BlockFull) : context.Glyphs.VerticalFill(fill);
            // Many terminals have no block for the lowest heights. A period with one event must still differ from one without.
            for (int higher = fill + 1; row == 0 && glyph.Length == 0 && higher <= 8; higher++) { glyph = context.Glyphs.VerticalFill(higher); }
            if (glyph.Length > 0) { region.HorizontalLine(x, rows - 1 - row, width, glyph, context.Style(Roles[weight])); }
        }
        if (!seen && counts[0] + counts[1] > 0) {
            int weight = counts[0] > 0 ? 0 : 1;
            region.Put(x + (width - 1) / 2, rows, context.HasColor ? context.Glyphs.Get(Glyph.Bullet) : weight == 0 ? "x" : "!", context.Style(Roles[weight]));
        }
    }

    private static void DrawTimes(Region region, DateTime start, long step, int bars, int size, DateTime first, DateTime last, Style style) {
        string format = Format(step, first, last);
        int free = 0;
        for (int bar = 0; bar < bars; bar++) {
            int x = bar * size;
            if (x < free) { continue; }
            string text = start.AddTicks(bar * step).ToLocalTime().ToString(format, CultureInfo.InvariantCulture);
            if (x + text.Length > region.Width) { break; }
            region.Write(x, 0, text, style);
            // The same distance between all times is easier to read than as many as possible.
            int every = Math.Max(1, (int)Math.Ceiling((text.Length + 6) / (double)size));
            free = x + every * size;
        }
    }

    private static string Format(long step, DateTime first, DateTime last) => step >= TimeSpan.TicksPerDay || (last - first).TotalDays > 7 ? "yyyy-MM-dd"
        : first.Date != last.Date ? "MM-dd HH:mm" : step < TimeSpan.TicksPerMinute ? "HH:mm:ss" : "HH:mm";

    private void DrawCaption(Region region, RenderContext context, long step, DateTime busiest, long most) {
        Style muted = context.Style(ThemeToken.Muted);
        int x = 0;
        if (_names.Where((_, weight) => _activity.Total((EventWeight)weight) > 0).Skip(1).Any()) {
            for (int weight = 0; weight < EventActivity.Weights; weight++) {
                long count = _activity.Total((EventWeight)weight);
                if (count == 0) { continue; }
                string mark = context.HasColor ? context.Glyphs.Get(Glyph.BlockFull) : weight == 0 ? "x" : weight == 1 ? "!" : context.Glyphs.Get(Glyph.BlockFull);
                x = region.Write(x, 0, mark, context.Style(Roles[weight]));
                x = region.Write(x, 0, " " + _names[weight] + " " + count.ToString("N0", CultureInfo.CurrentCulture) + "   ", muted);
            }
        }
        string length = "one bar is " + Length(step);
        string note = length + ", busiest at " + busiest.ToString(step >= TimeSpan.TicksPerDay ? "yyyy-MM-dd" : step < TimeSpan.TicksPerMinute ? "HH:mm:ss" : "MM-dd HH:mm", CultureInfo.InvariantCulture) +
            " with " + most.ToString("N0", CultureInfo.CurrentCulture);
        // A narrow window gets the part that explains the chart instead of a sentence cut in the middle.
        if (x + note.Length > region.Width) { note = length; }
        if (x + note.Length <= region.Width) { region.Write(x, 0, note, muted); }
    }

    private static string Length(long step) {
        var span = TimeSpan.FromTicks(step);
        return span.TotalDays >= 1 ? Unit(span.TotalDays, "day") : span.TotalHours >= 1 ? Unit(span.TotalHours, "hour")
            : span.TotalMinutes >= 1 ? Unit(span.TotalMinutes, "minute") : Unit(span.TotalSeconds, "second");
    }

    private static string Unit(double value, string noun) => value == 1 ? "a" + (noun == "hour" ? "n " : " ") + noun : value.ToString("N0", CultureInfo.CurrentCulture) + " " + noun + "s";

    private static string Compact(long value) => value < 10000 ? value.ToString(CultureInfo.InvariantCulture)
        : value < 1000000 ? (value / 1000).ToString(CultureInfo.InvariantCulture) + "k" : (value / 1000000).ToString(CultureInfo.InvariantCulture) + "M";
}

/// <summary>A row's events over the period that all rows share, one character for each part.</summary>
internal sealed class EventStrip {
    private readonly Cell[] _cells;

    private EventStrip(Cell[] cells) => _cells = cells;

    /// <summary>Bars relative to the row's own busiest part.</summary>
    internal static EventStrip Bars(double[] values, ThemeToken role) {
        double peak = Math.Max(1, values.Max());
        return new EventStrip(values.Select(value => new Cell(value / peak, role, null)).ToArray());
    }

    /// <summary>Puts a sign in place of a bar.</summary>
    internal void Mark(int part, ThemeToken role, Glyph glyph) => _cells[part] = new Cell(1, role, glyph);

    private readonly struct Cell {
        internal Cell(double share, ThemeToken role, Glyph? mark) {
            Share = share;
            Role = role;
            Mark = mark;
        }

        internal double Share { get; }
        internal ThemeToken Role { get; }
        internal Glyph? Mark { get; }
    }

    /// <summary>Draws strips in a table column.</summary>
    internal sealed class Presenter : ICellPresenter {
        /// <inheritdoc />
        public PresentedValue Present(object? value, PresenterContext context) {
            if (value is not EventStrip strip) { return PresentedValue.Empty; }
            IReadOnlyList<string> ramp = context.Render.Glyphs.VerticalRamp;
            return new PresentedValue(new StyledLine(strip._cells.Select(cell => cell.Mark is Glyph mark
                ? new TextSpan(context.Render.Glyphs.Get(mark), context.Render.Style(cell.Role))
                : cell.Share <= 0 ? new TextSpan(context.Render.Glyphs.Get(Glyph.Dot), context.Render.Style(ThemeToken.Border))
                : new TextSpan(ramp[Math.Max(1, (int)Math.Round(cell.Share * (ramp.Count - 1)))], context.Render.Style(cell.Role)))));
        }
    }
}
