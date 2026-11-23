namespace Fortrek.Core.Services;

/// <summary>
/// Estimates the time left until the battery is full while charging.
/// Uses the charge speed measured in the current session; until enough data exists it falls back
/// to the speed learned in previous sessions. Above 90% Li-ion cells charge slower (constant-voltage phase).
/// </summary>
public sealed class ChargeEstimator
{
    private readonly List<(DateTime Time, int Percent)> _samples = [];
    private bool _charging;

    /// <summary>Percent per minute learned from previous charges (persist this between runs).</summary>
    public double LearnedRate { get; set; } = DefaultRate;

    /// <summary>~2 h for a full charge.</summary>
    public const double DefaultRate = 100.0 / 120.0;

    public const int TailStart = 90;
    public const double TailSlowdown = 0.5;

    /// <summary>Minimum change (percentage points) and time before trusting the measured speed.</summary>
    public const int MinDelta = 2;
    public static readonly TimeSpan MinSpan = TimeSpan.FromMinutes(3);

    public bool IsCharging => _charging;
    /// <summary>True when the estimate comes from this session's measurements.</summary>
    public bool IsMeasured => MeasuredRate is not null;

    public double? MeasuredRate
    {
        get
        {
            if (_samples.Count < 2) return null;
            var first = _samples[0];
            var last = _samples[^1];
            var dp = last.Percent - first.Percent;
            var dt = last.Time - first.Time;
            if (dp < MinDelta || dt < MinSpan) return null;
            return dp / dt.TotalMinutes;
        }
    }

    public void AddSample(DateTime time, int percent, bool charging)
    {
        if (!charging)
        {
            if (_charging) Learn();
            _charging = false;
            _samples.Clear();
            return;
        }
        if (!_charging)
        {
            _charging = true;
            _samples.Clear();
        }
        // ignore jitter downwards (the reading can dip right after plugging in)
        if (_samples.Count > 0 && percent < _samples[^1].Percent) return;
        _samples.Add((time, Math.Clamp(percent, 0, 100)));
        // keep the window to the last 45 minutes so the speed follows the charging curve
        while (_samples.Count > 2 && time - _samples[0].Time > TimeSpan.FromMinutes(45)) _samples.RemoveAt(0);
    }

    /// <summary>Time left until 100%, or null when not charging. Zero when already full.</summary>
    public TimeSpan? Remaining
    {
        get
        {
            if (!_charging || _samples.Count == 0) return null;
            return Estimate(_samples[^1].Percent, MeasuredRate ?? LearnedRate);
        }
    }

    public static TimeSpan Estimate(int percent, double ratePerMinute)
    {
        if (percent >= 100 || ratePerMinute <= 0) return TimeSpan.Zero;
        var toTail = Math.Max(0, TailStart - percent) / ratePerMinute;
        var tail = (100 - Math.Max(percent, TailStart)) / (ratePerMinute * TailSlowdown);
        return TimeSpan.FromMinutes(toTail + tail);
    }

    private void Learn()
    {
        if (MeasuredRate is { } r && r > 0.05 && r < 10)
            LearnedRate = LearnedRate * 0.5 + r * 0.5;
    }
}
