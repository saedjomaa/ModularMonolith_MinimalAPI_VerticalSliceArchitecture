namespace CourseHub.UnitTests;

/// <summary>A fixed "now" so domain tests don't depend on the real clock.</summary>
internal static class TestClock
{
    public static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
}
