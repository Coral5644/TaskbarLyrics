namespace TaskbarLyrics.App;

// The Widgets button stays owned by Explorer. Reserve its existing rectangle,
// extending right only into unoccupied space before the next shell control.
internal static class WeatherSlotLayout
{
    internal static bool IsWidgetButton(string? automationId, string? className) =>
        IsWidgetsId(automationId) || IsWidgetsId(className);

    private static bool IsWidgetsId(string? value) =>
        value is "WidgetsButton" or "Widgets" or "WidgetButton" or "AugmentedEntryPointButton" ||
        value?.EndsWith(".AugmentedEntryPointButton", StringComparison.OrdinalIgnoreCase) == true ||
        value?.EndsWith(".WidgetsButton", StringComparison.OrdinalIgnoreCase) == true;

    internal static bool TryPlace(double length, double requested,
        IReadOnlyList<TaskbarInterval>? occupied, out TaskbarInterval placement)
    {
        placement = default;
        if (occupied is not { Count: > 0 } || !double.IsFinite(length) || length <= 0 ||
            !double.IsFinite(requested) || requested <= 0) return false;
        double weatherEnd = 0, limit = length;
        foreach (var item in occupied)
        {
            if (!double.IsFinite(item.Start) || !double.IsFinite(item.End)) return false;
            if (item.End <= 0 || item.Start >= length || item.End <= item.Start) continue;
            if (item.IsWidgets && item.Start < 48 && item.End <= 250)
                weatherEnd = Math.Max(weatherEnd, item.End);
            else
                limit = Math.Min(limit, item.Start);
        }

        // Never put lyrics over Start, pinned apps, or the overflow arrow.
        // With many apps open, keep the widget width and drop the extra gap.
        if (limit < weatherEnd) return false;
        double right = Math.Max(weatherEnd, Math.Min(limit - 6, requested));
        if (right < 100) return false;
        placement = new TaskbarInterval(0, right) { IsWidgets = weatherEnd > 0 };
        return true;
    }
}
