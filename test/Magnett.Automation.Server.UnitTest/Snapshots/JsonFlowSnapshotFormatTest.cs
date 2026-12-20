using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.Snapshots.Implementations;
using Magnett.Automation.Server.UnitTest.Snapshots.Fakes;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Snapshots;

public class JsonFlowSnapshotFormatTest
{
    private static readonly Guid InstanceId = Guid.Parse("2f6c0000-0000-0000-0000-000000000001");
    private static readonly Guid ContextId = Guid.Parse("7c200000-0000-0000-0000-000000000002");
    private static readonly DateTime GeneratedAt = new(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
    private static readonly SnapshotType StringType = SnapshotType.ForValue(typeof(string));
    private static readonly SnapshotType ContextType = SnapshotType.Context();

    private static FlowSnapshot CreateSnapshot(params SnapshotNode[] nodes)
    {
        return new FlowSnapshot(
            InstanceId,
            FlowState.Running,
            "wait-manager",
            "order-approval",
            3,
            ContextId,
            new DateTime(2026, 11, 28, 9, 50, 0, DateTimeKind.Utc),
            GeneratedAt,
            nodes);
    }

    private static SnapshotNode Field(string name, SnapshotType type, object? value)
    {
        return new SnapshotNode(null, name, type, null, null, null, value);
    }

    private static JsonDocument Parse(Result<ReadOnlyMemory<byte>> result)
    {
        Assert.True(result.IsSuccess);
        return JsonDocument.Parse(result.Value!);
    }

    [Fact]
    public void Write_WhenCalled_HeaderHasFormatVersionOneAndUtcGeneratedAt()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();

        // Act
        using var doc = Parse(format.Write(CreateSnapshot(Field("buyer", StringType, "Ana"))));

        // Assert
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        var generatedAt = root.GetProperty("generatedAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, generatedAt.Offset);
        Assert.Equal(GeneratedAt, generatedAt.UtcDateTime);
    }

    [Fact]
    public void Write_WhenSnapshotHasSharedTypes_WritesEachTypeIdOnceAndNoNestedTrees()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var snapshot = CreateSnapshot(
            Field("first", StringType, "a"),
            Field("second", StringType, "b"),
            new SnapshotNode(null, "order", ContextType, null, ContextId, GeneratedAt, null));

        // Act
        using var doc = Parse(format.Write(snapshot));

        // Assert
        var types = doc.RootElement.GetProperty("types").EnumerateArray().ToList();
        var ids = types.Select(type => type.GetProperty("id").GetInt32()).ToList();
        Assert.Equal(2, types.Count);
        Assert.Equal(ids.Distinct().Count(), ids.Count);
        foreach (var node in doc.RootElement.GetProperty("nodes").EnumerateArray())
        {
            Assert.False(node.TryGetProperty("nodes", out _));
            Assert.False(node.TryGetProperty("children", out _));
        }
    }

    [Fact]
    public void Write_WhenCalled_ProducesPlainJsonWithoutEnvelope()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();

        // Act
        using var doc = Parse(format.Write(CreateSnapshot(Field("buyer", StringType, "Ana"))));

        // Assert
        var names = doc.RootElement.EnumerateObject().Select(property => property.Name).ToHashSet();
        var expected = new HashSet<string>
        {
            "formatVersion", "instanceId", "state", "currentNode", "definition", "contextId",
            "contextCreatedAt", "generatedAt", "types", "nodes",
        };
        Assert.Equal(expected, names);
    }

    [Fact]
    public void Write_WhenValueCannotBeSerialized_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var snapshot = CreateSnapshot(Field("bad", StringType, new UnserializableValue()));

        // Act
        var result = format.Write(snapshot);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
        Assert.True(result.Value.IsEmpty);
    }

    [Fact]
    public void Read_WhenFormatVersionUnsupported_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var written = format.Write(CreateSnapshot(Field("buyer", StringType, "Ana")));
        var text = Encoding.UTF8.GetString(written.Value!.Span)
            .Replace("\"formatVersion\":1", "\"formatVersion\":2");

        // Act
        var result = format.Read(Encoding.UTF8.GetBytes(text));

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    public static IEnumerable<object[]> SimpleValues()
    {
        yield return new object[] { "text" };
        yield return new object[] { 12.50m };
        yield return new object[] { Guid.Parse("00000000-0000-0000-0000-00000000000a") };
        yield return new object[] { new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc) };
        yield return new object[] { new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) };
        yield return new object[] { TimeSpan.FromMinutes(90) };
        yield return new object[] { new Uri("https://example.com/a") };
        yield return new object[] { 'c' };
        yield return new object[] { (nint)42 };
        yield return new object[] { (nuint)42 };
        yield return new object[] { 42 };
        yield return new object[] { 42L };
        yield return new object[] { (byte)7 };
        yield return new object[] { true };
        yield return new object[] { 1.5d };
        yield return new object[] { 1.5f };
    }

    [Theory]
    [MemberData(nameof(SimpleValues))]
    public void Write_WhenSimpleTypeValue_RoundTripsTypeAndValue(object value)
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var type = SnapshotType.ForValue(value.GetType());
        var snapshot = CreateSnapshot(Field("value", type, value));

        // Act
        var read = format.Read(format.Write(snapshot).Value!);

        // Assert
        Assert.True(read.IsSuccess);
        var node = Assert.Single(read.Value!.Nodes);
        Assert.Equal(value.GetType(), node.Value!.GetType());
        Assert.Equal(value, node.Value);
    }

    [Fact]
    public void Write_WhenDateTimeIsLocal_StoresUtc()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);
        var snapshot = CreateSnapshot(Field("when", SnapshotType.ForValue(typeof(DateTime)), local));

        // Act
        var read = format.Read(format.Write(snapshot).Value!);

        // Assert
        var value = (DateTime)Assert.Single(read.Value!.Nodes).Value!;
        Assert.Equal(DateTimeKind.Utc, value.Kind);
        Assert.Equal(local.ToUniversalTime(), value);
    }

    [Fact]
    public void Write_WhenDateTimeIsUnspecified_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var unspecified = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);
        var snapshot = CreateSnapshot(Field("when", SnapshotType.ForValue(typeof(DateTime)), unspecified));

        // Act
        var result = format.Write(snapshot);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public void Write_WhenDecimalHasScale_KeepsScale()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var snapshot = CreateSnapshot(Field("total", SnapshotType.ForValue(typeof(decimal)), 12.50m));

        // Act
        var read = format.Read(format.Write(snapshot).Value!);

        // Assert
        var value = (decimal)Assert.Single(read.Value!.Nodes).Value!;
        Assert.Equal("12.50", value.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Write_WhenDoubleOrFloatIsNaNOrInfinity_ReturnsFlowSnapshotExceptionFailure(double value)
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var clrValue = value is float.NaN || value is float.PositiveInfinity
            ? (object)(float)value
            : value;
        var snapshot = CreateSnapshot(Field("measure", SnapshotType.ForValue(clrValue.GetType()), clrValue));

        // Act
        var result = format.Write(snapshot);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public void Write_WhenEnumValue_StoresMemberName()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var snapshot = CreateSnapshot(Field("status", SnapshotType.ForValue(typeof(OrderStatus)), OrderStatus.Open));

        // Act
        using var doc = Parse(format.Write(snapshot));

        // Assert
        var value = doc.RootElement.GetProperty("nodes")[0].GetProperty("value");
        Assert.Equal("Open", value.GetString());
    }

    [Fact]
    public void Read_WhenEnumNameUnknown_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var written = format.Write(CreateSnapshot(Field("status", SnapshotType.ForValue(typeof(OrderStatus)), OrderStatus.Open)));
        var text = Encoding.UTF8.GetString(written.Value!.Span).Replace("\"Open\"", "\"Unknown\"");

        // Act
        var result = format.Read(Encoding.UTF8.GetBytes(text));

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public void Write_WhenNullableValueTypeHasNoValue_KeepsDeclaredType()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var snapshot = CreateSnapshot(Field("discount", SnapshotType.ForValue(typeof(int?)), null));

        // Act
        using var doc = Parse(format.Write(snapshot));

        // Assert
        var names = doc.RootElement.GetProperty("types").EnumerateArray()
            .Select(type => type.GetProperty("name").GetString());
        Assert.Contains("int?", names);
    }

    [Fact]
    public void Write_WhenFieldDeclaredAsInterfaceHoldsConcreteType_SetsTypeIdAndValueTypeId()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var node = new SnapshotNode(
            null,
            "shipping",
            SnapshotType.ForValue(typeof(IAddress)),
            SnapshotType.ForValue(typeof(Address)),
            null,
            null,
            new Address { Street = "Main 1" });
        var snapshot = CreateSnapshot(node);

        // Act
        using var doc = Parse(format.Write(snapshot));

        // Assert
        var element = doc.RootElement.GetProperty("nodes")[0];
        Assert.True(element.TryGetProperty("valueTypeId", out var valueTypeId));
        Assert.NotEqual(element.GetProperty("typeId").GetInt32(), valueTypeId.GetInt32());
    }

    [Fact]
    public void Read_WhenInterfaceFieldWritten_RestoresContextFieldOfInterfaceWithConcreteValue()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var node = new SnapshotNode(
            null,
            "shipping",
            SnapshotType.ForValue(typeof(IAddress)),
            SnapshotType.ForValue(typeof(Address)),
            null,
            null,
            new Address { Street = "Main 1" });

        // Act
        var read = format.Read(format.Write(CreateSnapshot(node)).Value!);

        // Assert
        var restored = Assert.Single(read.Value!.Nodes);
        Assert.Equal(SnapshotType.ForValue(typeof(IAddress)), restored.Type);
        Assert.Equal(SnapshotType.ForValue(typeof(Address)), restored.ValueType);
        Assert.Equal("Main 1", Assert.IsType<Address>(restored.Value).Street);
    }

    [Fact]
    public void Read_WhenStateIsPaused_RestoresPaused()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var paused = CreateSnapshot() with { State = FlowState.Paused };

        // Act
        var read = format.Read(format.Write(paused).Value!);

        // Assert
        Assert.Equal(FlowState.Paused, read.Value!.State);
    }

    [Fact]
    public void Read_WhenStateIsUnknown_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var written = format.Write(CreateSnapshot() with { State = FlowState.Paused });
        var text = Encoding.UTF8.GetString(written.Value!.Span).Replace("\"Paused\"", "\"Sleeping\"");

        // Act
        var result = format.Read(Encoding.UTF8.GetBytes(text));

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public void Read_WhenWrittenWithAllSupportedValues_ReturnsEqualSnapshot()
    {
        // Arrange
        var format = JsonFlowSnapshotFormat.Create();
        var childCreatedAt = new DateTime(2026, 11, 28, 9, 55, 0, DateTimeKind.Utc);
        var childContextId = Guid.Parse("9a1e0000-0000-0000-0000-000000000003");
        var snapshot = CreateSnapshot(
            Field("name", StringType, "Ana"),
            Field("count", SnapshotType.ForValue(typeof(int)), 3),
            Field("total", SnapshotType.ForValue(typeof(decimal)), 12.50m),
            Field("reference", SnapshotType.ForValue(typeof(Guid)), Guid.Parse("00000000-0000-0000-0000-00000000000b")),
            Field("when", SnapshotType.ForValue(typeof(DateTime)), GeneratedAt),
            Field("status", SnapshotType.ForValue(typeof(OrderStatus)), OrderStatus.Closed),
            Field("shipping", SnapshotType.ForValue(typeof(Address)), new Address { Street = "Main 1" }),
            Field("note", StringType, null),
            new SnapshotNode(null, "order", ContextType, null, childContextId, childCreatedAt, null),
            new SnapshotNode(9, "lines", SnapshotType.ForValue(typeof(int)), null, null, null, 2));

        // Act
        var read = format.Read(format.Write(snapshot).Value!).Value!;

        // Assert
        Assert.Equal(snapshot.InstanceId, read.InstanceId);
        Assert.Equal(snapshot.State, read.State);
        Assert.Equal(snapshot.CurrentNode, read.CurrentNode);
        Assert.Equal(snapshot.DefinitionKey, read.DefinitionKey);
        Assert.Equal(snapshot.DefinitionVersion, read.DefinitionVersion);
        Assert.Equal(snapshot.ContextId, read.ContextId);
        Assert.Equal(snapshot.ContextCreatedAt, read.ContextCreatedAt);
        Assert.Equal(snapshot.GeneratedAt, read.GeneratedAt);
        Assert.Equal(snapshot.Nodes.Count, read.Nodes.Count);
        for (var index = 0; index < snapshot.Nodes.Count; index++)
        {
            Assert.Equal(snapshot.Nodes[index].Name, read.Nodes[index].Name);
            Assert.Equal(snapshot.Nodes[index].Type, read.Nodes[index].Type);
            Assert.Equal(snapshot.Nodes[index].ParentId, read.Nodes[index].ParentId);
            Assert.Equal(snapshot.Nodes[index].ContextId, read.Nodes[index].ContextId);
            Assert.Equal(snapshot.Nodes[index].CreatedAt, read.Nodes[index].CreatedAt);
            Assert.Equal(snapshot.Nodes[index].Value?.GetType(), read.Nodes[index].Value?.GetType());
        }
        Assert.Equal(new Address { Street = "Main 1" }.Street, Assert.IsType<Address>(read.Nodes[6].Value).Street);
        Assert.Equal(OrderStatus.Closed, read.Nodes[5].Value);
        Assert.Equal(12.50m, read.Nodes[2].Value);
    }

    [Fact]
    public void Read_WhenGoldenVersion1File_RestoresExpectedSnapshot()
    {
        // Arrange
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "Snapshots", "Fakes", "flow-snapshot-v1.json");
        Assert.True(System.IO.File.Exists(path));
        var format = JsonFlowSnapshotFormat.Create();

        // Act
        var read = format.Read(System.IO.File.ReadAllBytes(path));

        // Assert
        Assert.True(read.IsSuccess);
        var snapshot = read.Value!;
        Assert.Equal(Guid.Parse("2f6c0000-0000-0000-0000-000000000001"), snapshot.InstanceId);
        Assert.Equal(Magnett.Automation.Server.Models.Vault.FlowState.Running, snapshot.State);
        Assert.Equal("wait-manager", snapshot.CurrentNode);
        Assert.Equal("order-approval", snapshot.DefinitionKey);
        Assert.Equal(3, snapshot.DefinitionVersion);
        Assert.Equal(5, snapshot.Nodes.Count);
        Assert.Equal("context", snapshot.Nodes[0].Type.Kind);
        Assert.Equal(Guid.Parse("9a1e0000-0000-0000-0000-000000000003"), snapshot.Nodes[0].ContextId);
        Assert.Equal(12.5m, snapshot.Nodes[1].Value);
        Assert.Equal("Ana", snapshot.Nodes[2].Value);
        Assert.Equal("Main 1", Assert.IsType<Address>(snapshot.Nodes[3].Value).Street);
    }

    [Fact]
    public void Read_WhenNodeIdIsNotItsPosition_ReturnsFlowSnapshotExceptionFailure()
    {
        // Arrange: in v1 a node id is its position in the file, so parentId references stay valid.
        var format = JsonFlowSnapshotFormat.Create();
        var written = format.Write(CreateSnapshot(Field("buyer", StringType, "Ana"), Field("seller", StringType, "Bea")));
        var document = JsonNode.Parse(written.Value!.Span)!;
        var nodes = document["nodes"]!.AsArray();
        var first = nodes[0]!;
        nodes.RemoveAt(0);
        nodes.Add(first);

        // Act
        var result = format.Read(Encoding.UTF8.GetBytes(document.ToJsonString()));

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }
}
