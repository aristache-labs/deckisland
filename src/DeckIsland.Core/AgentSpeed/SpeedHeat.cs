// Speed-to-heat, effect tiers and the title ladder. Constants follow agent-speed's DESIGN spec section 1
// (MIT, © 2026 zoefix); see THIRD-PARTY-NOTICES.
namespace DeckIsland.Core.AgentSpeed;

public enum SpeedTier { Idle, Cruise, Boost, Overdrive, Redline }

public static class SpeedHeat
{
    public const double DefaultRedline = 2000, MinRedline = 50, MaxRedline = 2000, CruiseThreshold = 0.5;

    // Ladder entry points: 0.5 tok/s, then fractions of the redline.
    private static readonly double[] LadderFractions = [0.02, 0.03, 0.04, 0.06, 0.08, 0.12, 0.17, 0.24, 0.34, 0.5, 0.7, 1.0];
    public static readonly string[] Titles =
        ["OFF DUTY", "INTERN", "JUNIOR", "ENGINEER", "SENIOR", "TECH LEAD", "STAFF", "ARCHITECT", "PRINCIPAL", "DIRECTOR", "VP ENG", "CTO", "LEGEND", "10X DEV"];

    public static double ClampRedline(double redline) =>
        double.IsFinite(redline) ? Math.Clamp(Math.Round(redline / 50) * 50, MinRedline, MaxRedline) : DefaultRedline;

    public static double Heat(double value, double redline) =>
        !double.IsFinite(value) || value <= 0 || !double.IsFinite(redline) || redline <= 0 ? 0 : Math.Min(1, Math.Pow(value / redline, 0.6));

    public static double Overdrive(double value, double redline) =>
        !double.IsFinite(value) || !double.IsFinite(redline) || redline <= 0 ? 0 : Math.Clamp((value - redline) / redline, 0, 1);

    public static double Threshold(SpeedTier tier, double redline) => tier switch
    {
        SpeedTier.Cruise => CruiseThreshold,
        SpeedTier.Boost => 0.15 * redline,
        SpeedTier.Overdrive => 0.375 * redline,
        SpeedTier.Redline => 0.75 * redline,
        _ => 0
    };

    // The highest tier whose entry threshold is reached, without hysteresis.
    public static SpeedTier RawTier(double value, double redline)
    {
        if (!double.IsFinite(value)) return SpeedTier.Idle;
        for (var tier = SpeedTier.Redline; tier > SpeedTier.Idle; tier--) if (value >= Threshold(tier, redline)) return tier;
        return SpeedTier.Idle;
    }

    // 0 = idle, 1..13 = the ladder.
    public static int Level(double value, double redline)
    {
        if (!double.IsFinite(value) || value < CruiseThreshold) return 0;
        var level = 1;
        foreach (var fraction in LadderFractions) if (value >= fraction * redline) level++;
        return level;
    }

    public static string Title(double value, double redline) => Titles[Level(value, redline)];
}

// Effect tiers with hysteresis: a tier is left at 90 % of its entry threshold, and a change must hold 0.8 s (idle: 3 s) to count.
public sealed class SpeedTierTracker
{
    private const double LeaveFactor = 0.9, HoldMs = 800, IdleHoldMs = 3000;
    private SpeedTier _tier = SpeedTier.Idle, _candidate = SpeedTier.Idle;
    private double _candidateSince;

    public SpeedTier Tier => _tier;

    public SpeedTier Update(double value, double redline, double nowMs)
    {
        var target = Target(value, redline);
        if (target == _tier) { _candidate = _tier; return _tier; }
        if (target != _candidate) { _candidate = target; _candidateSince = nowMs; }
        if (nowMs - _candidateSince >= (target == SpeedTier.Idle ? IdleHoldMs : HoldMs)) _tier = target;
        return _tier;
    }

    // Raising needs the entry threshold; dropping below the current tier needs the value under 90 % of that tier's threshold.
    private SpeedTier Target(double value, double redline)
    {
        var raw = SpeedHeat.RawTier(value, redline);
        if (raw >= _tier) return raw;
        var tier = _tier;
        while (tier > SpeedTier.Idle && value < SpeedHeat.Threshold(tier, redline) * LeaveFactor) tier--;
        return tier;
    }
}

// A "new peak" when the live value beats today's peak by at least 1 tok/s, reaches 20 tok/s, and 60 s passed since the last one.
public sealed class SpeedPeakDetector
{
    private const double MinMargin = 1, MinSpeed = 20, CooldownMs = 60_000;
    private double _peak, _lastMs = double.NegativeInfinity;

    public bool Update(double live, double nowMs)
    {
        var fire = live >= _peak + MinMargin && live >= MinSpeed && nowMs - _lastMs >= CooldownMs;
        _peak = Math.Max(_peak, live);
        if (fire) _lastMs = nowMs;
        return fire;
    }

    public void ResetDay() => _peak = 0;
}
