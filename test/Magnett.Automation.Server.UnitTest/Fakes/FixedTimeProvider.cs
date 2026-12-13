using System;

namespace Magnett.Automation.Server.UnitTest.Fakes;

/// <summary>
/// A clock that stands still until a test moves it.
/// </summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public static FixedTimeProvider Default() => new(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));

    public DateTimeOffset Now => _now;

    public void Advance(TimeSpan span) => _now += span;

    public override DateTimeOffset GetUtcNow() => _now;
}
