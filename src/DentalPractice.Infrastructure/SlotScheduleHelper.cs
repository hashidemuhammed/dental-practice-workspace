using System.Globalization;
using System.Text.Json;
using DentalPractice.Domain;

namespace DentalPractice.Infrastructure;

public sealed record GeneratedSlotWindow(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    DateTimeOffset LocalStart,
    DateTimeOffset LocalEnd);

public static class SlotScheduleHelper
{
    public static TimeZoneInfo ResolveTimeZone(string? timezoneId)
    {
        if (!string.IsNullOrWhiteSpace(timezoneId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(timezoneId.Trim(), out var tz))
        {
            return tz;
        }

        return TimeZoneInfo.Utc;
    }

    public static (DateTimeOffset DayStartUtc, DateTimeOffset DayEndUtc) GetUtcDayBounds(DateOnly date, string timezoneId)
    {
        var tz = ResolveTimeZone(timezoneId);
        var startLocal = ConvertLocalToOffset(date.ToDateTime(TimeOnly.MinValue), tz);
        var endLocal = ConvertLocalToOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);
        return (startLocal.ToUniversalTime(), endLocal.ToUniversalTime());
    }

    public static string FormatLocalIso(DateTimeOffset utc, string timezoneId)
    {
        var tz = ResolveTimeZone(timezoneId);
        var local = TimeZoneInfo.ConvertTime(utc, tz);
        return local.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    }

    public static string FormatDisplayRange(DateTimeOffset startUtc, DateTimeOffset endUtc, string timezoneId)
    {
        var tz = ResolveTimeZone(timezoneId);
        var localStart = TimeZoneInfo.ConvertTime(startUtc, tz);
        var localEnd = TimeZoneInfo.ConvertTime(endUtc, tz);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{localStart:HH:mm}-{localEnd:HH:mm}");
    }

    public static DateOnly GetLocalDate(DateTimeOffset utc, string timezoneId)
    {
        var tz = ResolveTimeZone(timezoneId);
        var local = TimeZoneInfo.ConvertTime(utc, tz);
        return DateOnly.FromDateTime(local.DateTime);
    }

    public static IReadOnlyList<GeneratedSlotWindow> GenerateSlotsForDate(DateOnly date, AvailabilityRule rule)
    {
        if (!rule.IsActive || rule.SlotDurationMinutes <= 0)
            return [];

        var dayKey = date.DayOfWeek switch
        {
            DayOfWeek.Monday => "mon",
            DayOfWeek.Tuesday => "tue",
            DayOfWeek.Wednesday => "wed",
            DayOfWeek.Thursday => "thu",
            DayOfWeek.Friday => "fri",
            DayOfWeek.Saturday => "sat",
            DayOfWeek.Sunday => "sun",
            _ => string.Empty
        };

        var ranges = ExtractDayRanges(rule.WorkingHoursJson, dayKey);
        if (ranges.Count == 0)
            return [];

        var tz = ResolveTimeZone(rule.LocalTimezone);
        var duration = TimeSpan.FromMinutes(rule.SlotDurationMinutes);
        var result = new List<GeneratedSlotWindow>();

        foreach (var (windowStart, windowEnd) in ranges)
        {
            var cursor = windowStart;
            while (cursor.ToTimeSpan() + duration <= windowEnd.ToTimeSpan())
            {
                var next = TimeOnly.FromTimeSpan(cursor.ToTimeSpan() + duration);
                var localStartDt = date.ToDateTime(cursor);
                var localEndDt = date.ToDateTime(next);

                if (tz.IsInvalidTime(localStartDt) || tz.IsInvalidTime(localEndDt))
                {
                    cursor = next;
                    continue;
                }

                var localStart = ConvertLocalToOffset(localStartDt, tz);
                var localEnd = ConvertLocalToOffset(localEndDt, tz);
                var startUtc = localStart.ToUniversalTime();
                var endUtc = localEnd.ToUniversalTime();

                if (startUtc >= rule.EffectiveFromUtc
                    && (rule.EffectiveToUtc is null || endUtc <= rule.EffectiveToUtc.Value))
                {
                    result.Add(new GeneratedSlotWindow(startUtc, endUtc, localStart, localEnd));
                }

                cursor = next;
            }
        }

        return result;
    }

    public static bool IsSlotWithinAvailability(
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        IReadOnlyList<AvailabilityRule> rules)
    {
        if (endUtc <= startUtc)
            return false;

        foreach (var rule in rules)
        {
            if (!rule.IsActive)
                continue;

            var localDate = GetLocalDate(startUtc, rule.LocalTimezone);
            foreach (var candidateDate in new[] { localDate, localDate.AddDays(-1) })
            {
                var slots = GenerateSlotsForDate(candidateDate, rule);
                if (slots.Any(s => s.StartUtc == startUtc && s.EndUtc == endUtc))
                    return true;
            }
        }

        return false;
    }

    private static DateTimeOffset ConvertLocalToOffset(DateTime localUnspecified, TimeZoneInfo tz)
    {
        var unspecified = DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified);
        var offset = tz.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset);
    }

    private static List<(TimeOnly Start, TimeOnly End)> ExtractDayRanges(string workingHoursJson, string dayKey)
    {
        var ranges = new List<(TimeOnly, TimeOnly)>();
        if (string.IsNullOrWhiteSpace(workingHoursJson) || string.IsNullOrWhiteSpace(dayKey))
            return ranges;

        try
        {
            using var doc = JsonDocument.Parse(workingHoursJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return ranges;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!string.Equals(prop.Name, dayKey, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    ParseRangeList(prop.Value.GetString(), ranges);
                }
                else if (prop.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in prop.Value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                            ParseRangeList(item.GetString(), ranges);
                    }
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return ranges;
    }

    private static void ParseRangeList(string? raw, List<(TimeOnly Start, TimeOnly End)> target)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;

        foreach (var segment in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = segment.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
                continue;

            if (TimeOnly.TryParseExact(parts[0], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                && TimeOnly.TryParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
                && end > start)
            {
                target.Add((start, end));
            }
        }
    }
}
