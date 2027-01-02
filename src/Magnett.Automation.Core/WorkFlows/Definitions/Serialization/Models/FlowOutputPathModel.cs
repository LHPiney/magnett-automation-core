using System.Collections.Generic;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;

/// <summary>
/// One declared output path in a definition file: the names to follow from the root context, in order.
/// </summary>
public class FlowOutputPathModel
{
    /// <summary>The names of the path, in order. A path must have at least one field.</summary>
    public List<FlowOutputFieldModel> Fields { get; set; } = new();
}
