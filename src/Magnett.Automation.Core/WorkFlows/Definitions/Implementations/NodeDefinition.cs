namespace Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

public class NodeDefinition : INodeDefinition
{
    public CommonNamedKey Key { get; }
    public Type NodeType { get; }

    private NodeDefinition(CommonNamedKey key, Type nodeType)
    {
        Key = key;
        NodeType = nodeType;
    }

    public static NodeDefinition Create<TNodeType>(CommonNamedKey nodeName)
    {
        return new NodeDefinition(nodeName, typeof(TNodeType));
    }

    public static NodeDefinition Create(Type nodeType, CommonNamedKey nodeName)
    {
        if (nodeType == null)
            throw new ArgumentNullException(nameof(nodeType));
            
        return new NodeDefinition(nodeName, nodeType);
    }
}