using System.Linq;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions.Collections;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Serialization;

public class FlowDefinitionModelMapperTest
{
    private static readonly string[] ExpectedOutputKeys = ["zeta", "order.buyer", "alpha"];

    public class NestedNode
    {
    }

    private static FlowDefinition BuildDefinition()
    {
        // Added out of order on purpose: the model must come out sorted.
        var nodes = NodeDefinitionList.Create();
        nodes.Add("zeta", NodeDefinition.Create<NodeFake>("zeta"));
        nodes.Add("alpha", NodeDefinition.Create<NestedNode>("alpha"));
        nodes.Add("Mid", NodeDefinition.Create<NodeFake>("Mid"));

        var links = NodeLinkList.Create();
        var zetaLink = NodeLink.Create("zeta", "alpha", "ok");
        var alphaLink = NodeLink.Create("alpha", "Mid", "ok");
        links.Add(zetaLink.Key, zetaLink);
        links.Add(alphaLink.Key, alphaLink);

        return FlowDefinition.Create("order", 3, "alpha", nodes, links);
    }

    [Fact]
    public void ToModel_WhenDefinitionHasNodesAndLinks_ReturnsThemSortedByKey()
    {
        var model = FlowDefinitionModelMapper.ToModel(BuildDefinition());

        Assert.Equal("order", model.Key);
        Assert.Equal(3, model.Version);
        Assert.Equal("alpha", model.InitialNode);
        Assert.Equal(new[] { "Mid", "alpha", "zeta" }, model.Nodes.Select(n => n.Key));
        Assert.Equal(
            new[] { typeof(NodeFake).AssemblyQualifiedName, typeof(NestedNode).AssemblyQualifiedName, typeof(NodeFake).AssemblyQualifiedName },
            model.Nodes.Select(n => n.NodeType));
        Assert.Equal(new[] { "alpha", "zeta" }, model.Links.Select(l => l.FromNodeKey));
        Assert.Equal(new[] { "Mid", "alpha" }, model.Links.Select(l => l.ToNodeKey));
        Assert.All(model.Links, l => Assert.Equal("ok", l.Code));
    }

    [Fact]
    public void ToModel_ThenToFlowDefinition_RoundTripsNestedNodeType()
    {
        var model = FlowDefinitionModelMapper.ToModel(BuildDefinition());

        var restored = FlowDefinitionModelMapper.ToFlowDefinition(model);

        Assert.Equal("order", restored.Key.Name);
        Assert.Equal(3, restored.Version);
        Assert.Equal("alpha", restored.InitialNode.Name);
        Assert.Equal(typeof(NestedNode), restored.GetNode("alpha").NodeType);
        Assert.Equal(typeof(NodeFake), restored.GetNode("zeta").NodeType);
        Assert.True(restored.HasLink("zeta", "ok"));
        Assert.True(restored.HasLink("alpha", "ok"));
    }

    [Fact]
    public void ToModel_WhenKeysHaveAScope_PrefixesThemWithTheScopeAndKeepsDefaultScopeKeysPlain()
    {
        var nodes = NodeDefinitionList.Create();
        var scopedStart = CommonNamedKey.Create("start", "a");
        var otherStart = CommonNamedKey.Create("start", "b");
        var end = CommonNamedKey.Create("end");
        nodes.Add(scopedStart, NodeDefinition.Create<NodeFake>(scopedStart));
        nodes.Add(otherStart, NodeDefinition.Create<NodeFake>(otherStart));
        nodes.Add(end, NodeDefinition.Create<NodeFake>(end));
        var links = NodeLinkList.Create();
        var link = NodeLink.Create(scopedStart, end, "ok");
        links.Add(link.Key, link);

        var model = FlowDefinitionModelMapper.ToModel(FlowDefinition.Create("order", 1, scopedStart, nodes, links));

        Assert.Equal("a.start", model.InitialNode);
        Assert.Equal(new[] { "a.start", "b.start", "end" }, model.Nodes.Select(n => n.Key));
        Assert.Equal("a.start", Assert.Single(model.Links).FromNodeKey);
        Assert.Equal("end", model.Links[0].ToNodeKey);
    }

    [Fact]
    public void ToModel_ThenToFlowDefinition_KeepsOutputInDeclarationOrder()
    {
        var definition = FlowDefinition.Create(
            "order", 1, "alpha",
            BuildNodes(),
            NodeLinkList.Create(),
            [
                new FlowOutputPath([CommonNamedKey.Create("zeta")]),
                new FlowOutputPath([CommonNamedKey.Create("order"), CommonNamedKey.Create("buyer", "sub")]),
                new FlowOutputPath([CommonNamedKey.Create("alpha")])
            ]);

        var model = FlowDefinitionModelMapper.ToModel(definition);
        var restored = FlowDefinitionModelMapper.ToFlowDefinition(model);

        Assert.Equal(ExpectedOutputKeys, model.Output.Select(p => string.Join('.', p.Fields.Select(f => f.Name))));
        Assert.Equal("sub", model.Output[1].Fields[1].Scope);
        Assert.Equal("default", model.Output[0].Fields[0].Scope);
        Assert.Equal(definition.OutputPaths, restored.OutputPaths);
    }

    [Fact]
    public void ToFlowDefinition_WhenOutputIsNullOrScopeMissing_UsesEmptyListAndDefaultScope()
    {
        var model = FlowDefinitionModelMapper.ToModel(BuildDefinition());
        model.Output = null!;

        var withoutOutput = FlowDefinitionModelMapper.ToFlowDefinition(model);
        model.Output = [new FlowOutputPathModel { Fields = [new FlowOutputFieldModel { Name = "a", Scope = null! }] }];
        var withNullScope = FlowDefinitionModelMapper.ToFlowDefinition(model);

        Assert.Empty(withoutOutput.OutputPaths);
        Assert.Equal("default", Assert.Single(Assert.Single(withNullScope.OutputPaths).Names).Scope);
    }

    private static NodeDefinitionList BuildNodes()
    {
        var nodes = NodeDefinitionList.Create();
        nodes.Add("alpha", NodeDefinition.Create<NodeFake>("alpha"));
        return nodes;
    }
}
