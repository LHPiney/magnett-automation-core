using System;
using System.Linq;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Serialization;

internal static class FlowDefinitionModelMapper
{
    /// <summary>
    /// Maps a definition to its JSON model. Nodes and links are sorted (ordinal) by key so the same
    /// definition always produces the same model, and node types are stored as assembly-qualified names.
    /// </summary>
    public static FlowDefinitionModel ToModel(FlowDefinition definition)
    {
        return new FlowDefinitionModel
        {
            Key         = definition.Key.Name,
            Version     = definition.Version,
            InitialNode = definition.InitialNode.Name,
            Nodes = definition.Nodes
                .OrderBy(n => n.Key.Name, StringComparer.Ordinal)
                .Select(n => new NodeDefinitionModel
                {
                    Key      = n.Key.Name,
                    NodeType = n.NodeType.AssemblyQualifiedName ?? n.NodeType.FullName ?? n.NodeType.Name
                })
                .ToList(),
            Links = definition.Links
                .OrderBy(l => l.Key.Name, StringComparer.Ordinal)
                .Select(l => new NodeLinkModel
                {
                    FromNodeKey = l.FromNodeKey.Name,
                    ToNodeKey   = l.ToNodeKey.Name,
                    Code        = l.Code
                })
                .ToList()
        };
    }

    public static IFlowDefinition ToFlowDefinition(FlowDefinitionModel model)
    {
        var key = CommonNamedKey.Create(model.Key);
        var initialNode = CommonNamedKey.Create(model.InitialNode);

        var nodes = NodeDefinitionList.Create();
        foreach (var nodeModel in model.Nodes)
        {
            var nodeKey = CommonNamedKey.Create(nodeModel.Key);
            var nodeType = Type.GetType(nodeModel.NodeType);
            if (nodeType == null)
            {
                throw new InvalidOperationException($"Node type '{nodeModel.NodeType}' not found for node '{nodeModel.Key}'");
            }

            var nodeDefinition = NodeDefinition.Create(nodeType, nodeKey);
            nodes.Add(nodeKey, nodeDefinition);
        }

        var links = NodeLinkList.Create();
        foreach (var linkModel in model.Links)
        {
            var fromNodeKey = CommonNamedKey.Create(linkModel.FromNodeKey);
            var toNodeKey = CommonNamedKey.Create(linkModel.ToNodeKey);
            var link = NodeLink.Create(fromNodeKey, toNodeKey, linkModel.Code);
            links.Add(link.Key, link);
        }

        return FlowDefinition.Create(model.Key, model.Version, initialNode, nodes, links);
    }
}

