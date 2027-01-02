using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Runtimes.Implementations;

[assembly: InternalsVisibleTo("Magnett.Automation.Core.UnitTest")]
namespace Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

internal class  FlowDefinition : IFlowDefinition
{
    private readonly NodeDefinitionList _nodes;
    private readonly NodeLinkList       _links;
        
    private FlowDefinition(
        CommonNamedKey     initialNode,
        NodeDefinitionList nodes,
        NodeLinkList       links,
        CommonNamedKey?    key = null,
        int                version = 1,
        IReadOnlyList<FlowOutputPath>? output = null)
    {
        InitialNode = initialNode
                      ?? throw new ArgumentNullException(nameof(initialNode));
        _nodes = nodes 
                 ?? throw new ArgumentNullException(nameof(nodes));
        _links = links
                 ?? throw new ArgumentNullException(nameof(links));
        Version = version;
        OutputPaths = output ?? [];
        Key = key ?? CommonNamedKey.Create(Guid.NewGuid().ToString());
    }

    #region IFlowDefinition

    public CommonNamedKey Key { get; } = CommonNamedKey.Create(Guid.NewGuid().ToString());
    public int Version { get; } = 1;

    public CommonNamedKey InitialNode { get; }

    public IReadOnlyList<FlowOutputPath> OutputPaths { get; }

    public bool HasNode(CommonNamedKey nodeKey)
    {
        return _nodes.HasItem(nodeKey);
    }
       
    public INodeDefinition GetNode(CommonNamedKey nodeKey)
    {
        return _nodes.Get(nodeKey);
    }

    public INodeDefinition? GetNode(CommonNamedKey key, string code)
    {
        INodeDefinition? result = null;

        var link = HasLink(key, code)
            ? GetLink(key, code)
            : null;

        if (link != null)
        {
            result = GetNode(link.ToNodeKey);
        }

        return result;
    }

    public bool HasLink(CommonNamedKey key, string code)
    {
        var linkKey = NodeLinkKey.Create(key, code);

        return _links.HasItem(linkKey);
    }
       
    public INodeLink GetLink(CommonNamedKey key, string code)
    {
        var linkKey = NodeLinkKey.Create(key, code);

        return _links.Get(linkKey);
    }
    #endregion

    /// <summary>
    /// The node definitions, in no particular order. Used by the model mapper.
    /// </summary>
    internal IEnumerable<INodeDefinition> Nodes => _nodes.GetValues();

    /// <summary>
    /// The links between nodes, in no particular order. Used by the model mapper.
    /// </summary>
    internal IEnumerable<INodeLink> Links => _links.GetValues();
       
    /// <summary>
    /// Creates a new FlowDefinition instance with the specified initial node, nodes, and links.
    /// </summary>
    /// <param name="initialNode">The initial node key.</param>
    /// <param name="nodes">The list of node definitions.</param>
    /// <param name="links">The list of node links.</param>
    /// <param name="output">The declared output paths; null means none.</param>
    /// <returns>A new FlowDefinition instance.</returns>
    public static FlowDefinition Create(            
        CommonNamedKey     initialNode,
        NodeDefinitionList nodes,
        NodeLinkList       links,
        IReadOnlyList<FlowOutputPath>? output = null)

    {
        return new FlowDefinition(initialNode, nodes, links, output: output);
    }

    public static FlowDefinition Create(
        string             key,
        int                version,
        CommonNamedKey     initialNode,
        NodeDefinitionList nodes,
        NodeLinkList       links,
        IReadOnlyList<FlowOutputPath>? output = null)

    {
        return new FlowDefinition(initialNode, nodes, links, CommonNamedKey.Create(key), version, output);
    }
}