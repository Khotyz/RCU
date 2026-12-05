using System.Diagnostics.Eventing.Reader;

namespace RedControlUtility.Services;

public sealed record TdrEvent(DateTime Time, string Tuning);

public sealed record TdrHistory(bool Available, int Count, List<TdrEvent> Recent);

public sealed record StabilityCounts(int Tdr, int Wheas);

public static class TdrHistoryService
{
    public static StabilityCounts CountSince(DateTime startUtc)
    {
        string iso = startUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        int Count(string query)
        {
            try
            {
                int n = 0;
                using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, query));
                for (var rec = reader.ReadEvent(); rec != null; rec = reader.ReadEvent())
                {
                    using (rec) n++;
                }

                return n;
            }
            catch (Exception ex)
            {
                LogService.Warn($"Stability count: {ex.Message}");
                return 0;
            }
        }

        int tdr = Count($"*[System[Provider[@Name='Display'] and EventID=4101 and TimeCreated[@SystemTime>='{iso}']]]");
        int whea = Count($"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2) and TimeCreated[@SystemTime>='{iso}']]]");
        return new StabilityCounts(tdr, whea);
    }

    private const string Query = "*[System[Provider[@Name='Display'] and (EventID=4101) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";

    public static TdrHistory Read()
    {
        try
        {
            var times = new List<DateTime>();
            using (var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, Query) { ReverseDirection = true }))
            {
                for (var rec = reader.ReadEvent(); rec != null; rec = reader.ReadEvent())
                {
                    using (rec)
                    {
                        if (rec.TimeCreated is { } t) times.Add(t);
                    }
                }
            }

            var entries = AppliesLogService.ReadAll();
            var recent = times.OrderByDescending(t => t).Take(5).Select(t => new TdrEvent(t, TuningAt(t, entries))).ToList();
            return new TdrHistory(true, times.Count, recent);
        }
        catch (Exception ex)
        {
            LogService.Warn($"TDR history: {ex.Message}");
            return new TdrHistory(false, 0, new List<TdrEvent>());
        }
    }

    private static string TuningAt(DateTime time, List<AppliesEntry> entries)
    {
        var e = AppliesLogService.ActiveAt(time, entries);
        if (e == null) return UiHelper.L("Tdr.Unknown");
        if (e.Diff == "factory") return UiHelper.L("Tdr.Factory");
        foreach (string token in e.Diff.Split(' '))
        {
            if (token.StartsWith("v=", StringComparison.Ordinal) && token.EndsWith("mV", StringComparison.Ordinal))
                return UiHelper.L("Tdr.Undervolt", token[2..^2]);
        }

        return UiHelper.L("Tdr.NoUndervolt");
    }
}
