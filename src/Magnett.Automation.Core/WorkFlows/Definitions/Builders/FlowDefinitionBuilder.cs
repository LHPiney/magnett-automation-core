using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Builders;

/// <summary>
/// Builder class for creating and configuring workflow definitions.
/// Provides fluent interface for defining nodes, links, and initial node.
/// </summary>
public class FlowDefinitionBuilder
{
    private readonly NodeLinkList       _links;
    private readonly NodeDefinitionList _nodes;
        
    private readonly string? _key;
    private readonly int     _version;

    private CommonNamedKey? _initialNode;

    private FlowDefinitionBuilder()
    {
        _version = 1;
        _links = NodeLinkList.Create();
        _nodes = NodeDefinitionList.Create();
    }

    private FlowDefinitionBuilder(string key, int version) : this()
    {
        _key     = key;
        _version = version;
    }

    private INodeLinkBuilder StoreNodeLink(
        CommonNamedKey sourceNode,
        INodeLink nodeLink)
    {
        _links.Add(nodeLink.Key, nodeLink);

        return NodeLinkBuilder.Create(
            sourceNode, 
            StoreNodeLink, 
            () => this);
    }

    /// <summary>
    /// Adds a node and marks it as the initial node of the definition.
    /// </summary>
    /// <typeparam name="TNodeType">The type that implements the node.</typeparam>
    /// <param name="nodeName">The node name.</param>
    /// <returns>A link builder to connect the node to others.</returns>
    /// <exception cref="ArgumentNullException">The node name is null.</exception>
    public INodeLinkBuilder WithInitialNode<TNodeType>(CommonNamedKey nodeName)
    {
        ArgumentNullException.ThrowIfNull(nodeName);

        _initialNode = nodeName;

        return WithNode<TNodeType>(nodeName);
    }

    /// <summary>
    /// Adds a node to the definition.
    /// </summary>
    /// <typeparam name="TNodeType">The type that implements the node.</typeparam>
    /// <param name="nodeName">The node name.</param>
    /// <returns>A link builder to connect the node to others.</returns>
    public INodeLinkBuilder WithNode<TNodeType>(CommonNamedKey nodeName)
    {
        _nodes.Add(
            nodeName,
            NodeDefinition.Create<TNodeType>(nodeName));

        return NodeLinkBuilder.Create(
            nodeName, 
            StoreNodeLink, 
            () => this);
    }

    /// <summary>
    /// Builds the definition. It has the key and version chosen with <see cref="Create(string, int)"/>,
    /// or a <see cref="Guid"/> key and version 1 when the builder was made with <see cref="Create()"/>.
    /// </summary>
    /// <returns>The new definition.</returns>
    /// <exception cref="ArgumentNullException">No initial node was set.</exception>
    public IFlowDefinition BuildDefinition()
    {
        // The "!" is safe: FlowDefinition rejects a null initial node with ArgumentNullException.
        return _key is null
            ? FlowDefinition.Create(_initialNode!, _nodes, _links)
            : FlowDefinition.Create(_key, _version, _initialNode!, _nodes, _links);
    }

    /// <summary>
    /// Creates a new FlowDefinitionBuilder instance.
    /// </summary>
    /// <returns>A new FlowDefinitionBuilder instance.</returns>
    public static FlowDefinitionBuilder Create()
    {
        return new FlowDefinitionBuilder();
    }

    /// <summary>
    /// Creates a new FlowDefinitionBuilder instance whose definition has the given key and version.
    /// The safe-key rule of the repositories is not applied here: a repository rejects an
    /// unsafe key when the definition is added.
    /// </summary>
    /// <param name="key">The definition key.</param>
    /// <param name="version">The definition version, greater than zero.</param>
    /// <returns>A new FlowDefinitionBuilder instance.</returns>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    /// <exception cref="ArgumentException">The key is empty or white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is zero or less.</exception>
    public static FlowDefinitionBuilder Create(string key, int version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);

        return new FlowDefinitionBuilder(key, version);
    }
}
