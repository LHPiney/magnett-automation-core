using Magnett.Automation.Core.WorkFlows.Definitions.Models;

namespace Magnett.Automation.Core.WorkFlows.Definitions;

public interface IFlowDefinition
{
    public CommonNamedKey Key { get; }
    public int Version { get; }
    public CommonNamedKey InitialNode { get; }

    /// <summary>
    /// The fields the definition declares as its output, in declaration order. Empty when it declares none.
    /// An implementation must never return null.
    /// </summary>
    /// <remarks>
    /// Declared output is stored in clear text when an instance finishes. Do not declare a field that holds a secret.
    /// </remarks>
    public IReadOnlyList<FlowOutputPath> OutputPaths { get; }
    public bool HasLink(CommonNamedKey nodeKe, string code);        
    public INodeLink GetLink(CommonNamedKey nodeKe, string code);
    public bool HasNode(CommonNamedKey nodeKey);
    public INodeDefinition GetNode(CommonNamedKey nodeKey);
    public INodeDefinition? GetNode(CommonNamedKey nodeKey, string code);
}