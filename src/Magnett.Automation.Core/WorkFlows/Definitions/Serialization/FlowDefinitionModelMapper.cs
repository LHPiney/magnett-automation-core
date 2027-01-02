using System;
using System.Collections.Generic;
using System.Linq;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Serialization;

internal static class FlowDefinitionModelMapper
{
    /// <summary>
    /// Maps a definition to its JSON model. Nodes and links are sorted (ordinal) by key so the same
    /// definition always produces the same model, and node types are stored as assembly-qualified names.
    /// The JSON format has no scope field, so a key with a scope other than <c>default</c> is written as
    /// <c>scope.name</c>; reading does not rebuild the scope.
    /// </summary>
    public static FlowDefinitionModel ToModel(FlowDefinition definition)
    {
        return new FlowDefinitionModel
        {
            Key         = definition.Key.Name,
            Version     = definition.Version,
            InitialNode = Encode(definition.InitialNode),
            Nodes = definition.Nodes
                .OrderBy(n => Encode(n.Key), StringComparer.Ordinal)
                .Select(n => new NodeDefinitionModel
                {
                    Key      = Encode(n.Key),
                    NodeType = n.NodeType.AssemblyQualifiedName ?? n.NodeType.FullName ?? n.NodeType.Name
                })
                .ToList(),
            Links = definition.Links
                .OrderBy(l => Encode(l.FromNodeKey) + "." + l.Code, StringComparer.Ordinal)
                .Select(l => new NodeLinkModel
                {
                    FromNodeKey = Encode(l.FromNodeKey),
                    ToNodeKey   = Encode(l.ToNodeKey),
                    Code        = l.Code
                })
                .ToList(),
            Output = definition.OutputPaths
                .Select(path => new FlowOutputPathModel
                {
                    Fields = path.Names
                        .Select(name => new FlowOutputFieldModel { Name = name.Name, Scope = name.Scope })
                        .ToList()
                })
                .ToList()
        };
    }

    /// <summary>
    /// Maps the output paths of a model, keeping their order. A null list is an empty declaration and a
    /// null scope is <c>default</c>. A null or empty field name cannot be a <see cref="CommonNamedKey"/>
    /// and throws <see cref="ArgumentNullException"/>; the validator reports it before the mapper runs.
    /// </summary>
    public static IReadOnlyList<FlowOutputPath> ToOutputPaths(IEnumerable<FlowOutputPathModel>? paths)
    {
        return (paths ?? [])
            .Select(path => new FlowOutputPath(
                (path.Fields ?? [])
                .Select(field => CommonNamedKey.Create(field.Name, field.Scope ?? "default"))))
            .ToList();
    }

    private static string Encode(CommonNamedKey key)
    {
        return key.Scope == "default" ? key.Name : $"{key.Scope}.{key.Name}";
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

        return FlowDefinition.Create(model.Key, model.Version, initialNode, nodes, links, ToOutputPaths(model.Output));
    }
}

