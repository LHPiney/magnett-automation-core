namespace Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;

/// <summary>
/// One name of an output path in a definition file.
/// </summary>
public class FlowOutputFieldModel
{
    /// <summary>The field name. It must not be blank or contain a dot.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The scope of the field key; a missing or null scope means <c>default</c>.</summary>
    public string Scope { get; set; } = "default";
}
