namespace UsageDisplayOverlay;

internal sealed record UsageSnapshot(
    double FiveHourRemaining,
    double FiveHourTotal,
    double SevenDayRemaining,
    double SevenDayTotal,
    DateTimeOffset UpdatedAt,
    bool IsReal,
    string Source)
{
    public static UsageSnapshot Unavailable { get; } = new(0, 0, 0, 0, DateTimeOffset.Now, false, "unavailable");
}
