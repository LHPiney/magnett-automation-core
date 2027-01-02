using System.Collections.Generic;
using Magnett.Automation.Core.UnitTest.WorkFlows.Fakes;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;
using Magnett.Automation.Core.WorkFlows.Definitions.Validation.Implementations;
using Xunit;

namespace Magnett.Automation.Core.UnitTest.WorkFlows.Definitions.Validation.Implementations;

public class FlowDefinitionValidatorTest
{
    private static FlowOutputPathModel Path(params string[] names)
    {
        var path = new FlowOutputPathModel();
        foreach (var name in names)
        {
            path.Fields.Add(new FlowOutputFieldModel { Name = name });
        }

        return path;
    }

    private static FlowDefinitionModel Model(params FlowOutputPathModel[] output)
    {
        return new FlowDefinitionModel
        {
            Key         = "order",
            Version     = 1,
            InitialNode = "start",
            Nodes       = [new NodeDefinitionModel { Key = "start", NodeType = typeof(NodeFake).AssemblyQualifiedName! }],
            Links       = [],
            Output      = [.. output]
        };
    }

    public static IEnumerable<object[]> InvalidOutputs()
    {
        // AC-004: a dot in a name, a blank name, a repeated path and a path with no fields.
        yield return [new[] { Path("order.id") }];
        yield return [new[] { Path("") }];
        yield return [new[] { Path("   ") }];
        yield return [new[] { Path("order", "id"), Path("order", "id") }];
        yield return [new[] { Path() }];
    }

    [Theory]
    [MemberData(nameof(InvalidOutputs))]
    public void ValidateSchema_WhenOutputInvalid_ReturnsFailureWithInvalidFlowDefinitionSchemaException(
        FlowOutputPathModel[] output)
    {
        var result = new FlowDefinitionValidator().ValidateSchema(Model(output));

        Assert.True(result.IsFailure);
        Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
    }

    [Fact]
    public void ValidateSchema_WhenOutputHasNullFieldName_ReturnsFailureWithoutThrowing()
    {
        var path = new FlowOutputPathModel { Fields = [new FlowOutputFieldModel { Name = null! }] };

        var result = new FlowDefinitionValidator().ValidateSchema(Model(path));

        Assert.IsType<InvalidFlowDefinitionSchemaException>(result.Exception);
    }

    [Fact]
    public void ValidateSchema_WhenOutputIsValidOrEmpty_ReturnsSuccess()
    {
        var validator = new FlowDefinitionValidator();

        Assert.True(validator.ValidateSchema(Model()).IsSuccess);
        Assert.True(validator.ValidateSchema(Model(Path("order"), Path("order", "id"))).IsSuccess);
    }
}
