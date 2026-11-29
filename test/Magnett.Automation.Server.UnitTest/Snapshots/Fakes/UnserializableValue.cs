using System;

namespace Magnett.Automation.Server.UnitTest.Snapshots.Fakes;

/// <summary>
/// A value that System.Text.Json cannot serialize, because it holds a delegate.
/// </summary>
public class UnserializableValue
{
    public Func<int> Callback { get; } = () => 1;
}
