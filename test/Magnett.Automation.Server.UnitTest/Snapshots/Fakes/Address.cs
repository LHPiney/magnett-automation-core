namespace Magnett.Automation.Server.UnitTest.Snapshots.Fakes;

/// <summary>
/// Concrete complex type behind <see cref="IAddress"/>.
/// </summary>
public class Address : IAddress
{
    public string Street { get; set; } = string.Empty;
}
