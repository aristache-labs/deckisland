using System.Globalization;

namespace DeckIsland.Core.Notices;

public static class QuotaNotices
{
    private static readonly string AppKey = NoticeKeys.Internal("usage");
    private const string Prefix = "quota:";

    public static NoticeInput Record(QuotaLevels.Rise rise, string label, bool remaining, DateTimeOffset now)
    {
        double used = Math.Clamp(rise.Used, 0, 100);
        string share = remaining
            ? Loc.T($"{label} 剩余 {100 - used:0}%", $"{label} {100 - used:0}% left")
            : Loc.T($"{label} 已用 {used:0}%", $"{label} {used:0}% used");
        string body = share;
        if (rise.Metric.ResetAt is { } reset)
        {
            var local = reset.ToLocalTime();
            string time = local.ToString(local.Date == now.ToLocalTime().Date ? "HH:mm" : "MM-dd HH:mm", Loc.Culture);
            body += Loc.T($" · {time} 重置", $" · resets {time}");
        }
        return new()
        {
            Origin = NoticeOrigin.Internal, AppKey = AppKey, AppName = Loc.T("AI 用量", "AI usage"),
            InstanceKey = $"usage:{rise.Entry.InstanceId:N}:{rise.Metric.Id}:{now.ToUnixTimeMilliseconds()}",
            IconRef = $"{Prefix}{rise.Entry.InstanceId:N}:{used.ToString("0", CultureInfo.InvariantCulture)}",
            Title = rise.Entry.Name, Body = body, Category = NoticeCategory.Warning,
            CreatedAt = now, Level = NoticeLevel.Plain, Missed = true
        };
    }

    public static bool TryRead(Notice notice, out Guid entryId, out double used)
    {
        entryId = Guid.Empty;
        used = 0;
        if (notice.Origin != NoticeOrigin.Internal || notice.AppKey != AppKey ||
            notice.IconRef is not { } icon || !icon.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        int split = icon.IndexOf(':', Prefix.Length);
        return split > 0 && Guid.TryParseExact(icon.AsSpan(Prefix.Length, split - Prefix.Length), "N", out entryId)
            && double.TryParse(icon.AsSpan(split + 1), NumberStyles.None, CultureInfo.InvariantCulture, out used)
            && used is >= 0 and <= 100;
    }
}
