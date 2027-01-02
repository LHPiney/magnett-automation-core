using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions.Models;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Implementations;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.UnitTest.Fakes;
using Magnett.Automation.Server.UnitTest.Snapshots.Fakes;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Language.Flow;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

public class FlowVaultOutputTest
{
    private static readonly ContextField<Context> Order = ContextField<Context>.WithName("order");
    private static readonly ContextField<decimal> Total = ContextField<decimal>.WithName("total");
    private static readonly ContextField<object?> Any = ContextField<object?>.WithName("any");

    private readonly Mock<ILogger<FlowVault>> _logger = new();
    private readonly VaultHarness _harness;

    public FlowVaultOutputTest()
    {
        _harness = new VaultHarness(logger: _logger);
    }

    public static TheoryData<object?> SupportedValues => new()
    {
        "text with \"quotes\" and ñ",
        'x',
        true,
        (byte)200,
        (sbyte)-100,
        (short)-30000,
        (ushort)60000,
        -2000000000,
        4000000000u,
        long.MinValue,
        ulong.MaxValue,
        (nint)(-7),
        (nuint)7,
        0.1f,
        0.1d,
        12.50m,
        new Guid("6f9619ff-8b86-d011-b42d-00cf4fc964ff"),
        new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567),
        new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)),
        new TimeSpan(1, 2, 3, 4, 5),
        new DateOnly(2027, 1, 2),
        new TimeOnly(3, 4, 5).Add(TimeSpan.FromTicks(1234567)),
        OrderStatus.Closed,
        (OrderStatus)42,
        AttributeTargets.Class | AttributeTargets.Method,
        null,
    };

    public static TheoryData<string, string> UnreadablePayloads => new()
    {
        { "not JSON", "not json" },
        { "JSON null", "null" },
        { "no values", """{"formatVersion":1}""" },
        { "null entry", """{"formatVersion":1,"values":[null]}""" },
        { "unknown version", """{"formatVersion":2,"values":[]}""" },
        { "no key", Payload("""{"type":"int","value":1}""") },
        { "repeated key", Payload("""{"key":"a","type":"int","value":1},{"key":"a","type":"int","value":2}""") },
        { "value of another type", Payload("""{"key":"a","type":"int","value":"x"}""") },
        { "type without value", Payload("""{"key":"a","type":"string","value":null}""") },
        { "value without type", Payload("""{"key":"a","value":1}""") },
        { "complex type", Payload("""{"key":"a","type":"System.Version","value":"1.0"}""") },
        { "generic type", Payload("""{"key":"a","type":"System.Collections.Generic.List`1[[System.Int32]]","value":[1]}""") },
        { "enum that is a class", Payload(EnumEntry(typeof(Address).FullName, typeof(Address).Assembly.GetName().Name, "x")) },
        { "enum that is generic", Payload(EnumEntry("System.Collections.Generic.List`1[[System.Int32]]", "System.Private.CoreLib", "x")) },
        { "enum that is inside an open generic", Payload(EnumEntry(
            "System.Collections.Generic.Dictionary`2+KeyCollection", "System.Private.CoreLib", "x")) },
        { "enum in a missing assembly with a repeated key", Payload(
            """{"key":"a","type":"int","value":1},""" + EnumEntry("No.Such.Enum", "No.Such.Assembly", "x")) },
        { "enum in a missing assembly without key", Payload(
            EnumEntry("No.Such.Enum", "No.Such.Assembly", "x").Replace("\"key\":\"a\",", "")) },
        { "enum that is generic in a missing assembly", Payload(EnumEntry("No.Such.Enum`1", "No.Such.Assembly", "x")) },
        { "enum in an invalid assembly name", Payload(EnumEntry("No.Such.Enum", "a, Version=x", "x")) },
        { "enum without assembly", Payload("""{"key":"a","type":"enum","enumType":"System.DayOfWeek","value":"Monday"}""") },
        { "enum with unknown member", Payload(EnumEntry("System.DayOfWeek", "System.Private.CoreLib", "Someday")) },
        { "enum with a number out of range", Payload(EnumEntry("System.DayOfWeek", "System.Private.CoreLib", "99999999999")) },
    };

    [Theory]
    [InlineData("Completed")]
    [InlineData("Failed")]
    public async Task SaveInstanceAsync_WhenFinishedAsCompletedOrFailed_StoresDeclaredValues(string stateName)
    {
        // AC-010
        // Arrange
        var state = stateName == "Completed" ? FlowState.Completed : FlowState.Failed;
        _harness.DeclareOutput([VaultHarness.Buyer], [Order, Total]);
        var instance = await CreateWithOrderAsync("Ana", 12.50m);
        _harness.Repository.WrittenRecords.Clear();

        // Act
        await _harness.SavedAsync(instance, state);

        // Assert: one write holds the new state and the output.
        var written = Assert.Single(_harness.Repository.WrittenRecords);
        Assert.Equal(state, written.State);
        Assert.NotNull(written.OutputPayload);
        var output = await OutputAsync(instance);
        Assert.Equal(
            new[] { KeyValuePair.Create<string, object?>("buyer", "Ana"), KeyValuePair.Create<string, object?>("order.total", 12.50m) },
            output.Values);
        Assert.Empty(output.Omitted);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenFlowStoppedOnExceptionAndSavedAsFailed_StoresOutput()
    {
        // AC-010
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        _harness.Definition.Setup(x => x.GetNode(VaultHarness.StartKey))
            .Returns(NodeDefinition.Create<NodeThrowingFake>(VaultHarness.StartKey));
        var instance = await _harness.CreateAsync("Ana");
        await Assert.ThrowsAsync<InvalidOperationException>(() => instance.Flow.Run());
        Assert.NotNull(instance.Flow.CurrentNodeKey);

        // Act
        await _harness.SavedAsync(instance, FlowState.Failed);

        // Assert
        Assert.Equal("Ana", (await OutputAsync(instance)).Values["buyer"]);
    }

    [Theory]
    [InlineData("Running")]
    [InlineData("Paused")]
    public async Task SaveInstanceAsync_WhenSavedAsRunningOrPaused_StoresNoOutput(string stateName)
    {
        // AC-011
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");

        // Act
        await _harness.SavedAsync(instance, StateOf(stateName));

        // Assert
        Assert.Null((await _harness.StoredAsync(instance.Flow.Id)).OutputPayload);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenCompleted_StoresSameValuesAsFlowGetOutput()
    {
        // AC-007
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer], [Order, Total]);
        var instance = await CreateWithOrderAsync("Ana", 12.50m);
        await instance.Flow.Run();
        var flowOutput = VaultHarness.Success(instance.Flow.GetOutput());

        // Act
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Assert
        Assert.NotEmpty(flowOutput.Values);
        Assert.Equal(flowOutput.Values.ToList(), (await OutputAsync(instance)).Values.ToList());
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenFinished_ReturnsStoredOutputWithoutOpeningSnapshot()
    {
        // AC-015
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");
        await _harness.SavedAsync(instance, FlowState.Completed);
        _harness.Keys.Fails = true;

        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.Equal("Ana", VaultHarness.Success(result).Values["buyer"]);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenIdIsUnknown_ReturnsFailureWithFlowInstanceNotFoundException()
    {
        // AC-017
        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowInstanceNotFoundException>(result.Exception);
    }

    [Theory]
    [InlineData("Running")]
    [InlineData("Paused")]
    public async Task GetInstanceOutputAsync_WhenRunningOrPaused_ReturnsFailureNamingStateWithoutOpeningSnapshot(string stateName)
    {
        // AC-018
        // Arrange
        var instance = await _harness.CreateInStateAsync(StateOf(stateName));
        _harness.Keys.Fails = true;

        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Null(result.Exception);
        Assert.Contains(stateName, result.ErrorMessage);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenFinishedWithoutStoredOutput_ReturnsEmptyOutput()
    {
        // AC-019
        // Arrange
        var instance = await _harness.CreateInStateAsync(FlowState.Completed);
        Assert.Null((await _harness.StoredAsync(instance.Flow.Id)).OutputPayload);

        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(instance.Flow.Id, CancellationToken.None);

        // Assert
        var output = VaultHarness.Success(result);
        Assert.Empty(output.Values);
        Assert.Empty(output.Omitted);
    }

    [Theory]
    [MemberData(nameof(SupportedValues))]
    public async Task GetInstanceOutputAsync_WhenValuesOfSupportedTypes_KeepsTypesAfterRoundTrip(object? value)
    {
        // AC-021
        // Arrange
        _harness.DeclareOutput([Any]);
        var instance = await CreateWithAnyAsync(value);
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Act
        var output = await OutputAsync(instance);

        // Assert
        var stored = Assert.Contains("any", output.Values);
        Assert.Equal(value?.GetType(), stored?.GetType());
        Assert.Equal(value, stored);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenValueIsLocalDateTime_ReturnsSameInstantInUtc()
    {
        // AC-021
        // Arrange
        var local = new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Local);
        _harness.DeclareOutput([Any]);
        var instance = await CreateWithAnyAsync(local);
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Act
        var output = await OutputAsync(instance);

        // Assert
        var stored = Assert.IsType<DateTime>(output.Values["any"]);
        Assert.Equal(DateTimeKind.Utc, stored.Kind);
        Assert.Equal(local.ToUniversalTime(), stored);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenValueIsComplexObject_LeavesPathOutAndLogsWarning()
    {
        // AC-021
        // Arrange
        _harness.DeclareOutput([Any], [VaultHarness.Buyer]);
        var instance = await CreateWithAnyAsync(new Address { Street = "Main" }, "Ana");
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Act
        var output = await OutputAsync(instance);

        // Assert
        Assert.Equal(KeyValuePair.Create<string, object?>("buyer", "Ana"), Assert.Single(output.Values));
        AssertOneWarning();
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenPayloadIsHandMadeAndValid_ReturnsItsValues()
    {
        // FR-009: pins the stored format, and proves that the payloads below fail for their own fault.
        // Arrange
        var id = await FinishedWithPayloadAsync(Payload(
            """{"key":"a","type":"int","value":1},{"key":"b","value":null},"""
            + EnumEntry("System.DayOfWeek", "System.Private.CoreLib", "Monday").Replace("\"a\"", "\"c\"")));

        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(id, CancellationToken.None);

        // Assert
        Assert.Equal(new object?[] { 1, null, DayOfWeek.Monday }, VaultHarness.Success(result).Values.Values);
    }

    [Theory]
    [MemberData(nameof(UnreadablePayloads))]
    public async Task GetInstanceOutputAsync_WhenPayloadIsCorruptOrNamesDisallowedType_ReturnsFailureWithFlowSnapshotException(
        string fault,
        string payload)
    {
        // AC-021
        // Arrange
        var id = await FinishedWithPayloadAsync(payload);

        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure, $"A payload with this fault was read: {fault}");
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenPayloadNamesAssemblyThatIsNotLoaded_ReturnsOtherValuesAndOmitsTheEnumWithoutLoadingTheAssembly()
    {
        // AC-021, FR-009: loading an assembly runs its code, so the payload must not choose one. The runtime raises
        // Resolving when it is asked to load an assembly that it does not know, so the handler sees any attempt.
        // Arrange
        const string assemblyName = "Magnett.Automation.NotLoaded";
        var loadAttempts = new ConcurrentQueue<string?>();
        Assembly? RecordAttempt(AssemblyLoadContext context, AssemblyName name)
        {
            loadAttempts.Enqueue(name.Name);
            return null;
        }

        var id = await FinishedWithPayloadAsync(Payload(
            EnumEntry("Some.Enum", assemblyName, "x") + ""","""
            + """{"key":"b","type":"int","value":1}"""));
        AssemblyLoadContext.Default.Resolving += RecordAttempt;

        // Act
        Result<FlowOutput> result;
        try
        {
            result = await _harness.Vault.GetInstanceOutputAsync(id, CancellationToken.None);
        }
        finally
        {
            AssemblyLoadContext.Default.Resolving -= RecordAttempt;
        }

        // Assert
        Assert.DoesNotContain(assemblyName, loadAttempts);
        var output = VaultHarness.Success(result);
        Assert.Equal([new KeyValuePair<string, object?>("b", 1)], output.Values);
        Assert.Equal(["a"], output.Omitted);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenLoadedAssemblyLacksTheEnum_ReturnsOtherValuesAndOmitsTheEnum()
    {
        // AC-021
        // Arrange
        var id = await FinishedWithPayloadAsync(Payload(
            EnumEntry("No.Such.Enum", "System.Private.CoreLib", "x") + ""","""
            + """{"key":"b","type":"int","value":1}"""));

        // Act
        var result = await _harness.Vault.GetInstanceOutputAsync(id, CancellationToken.None);

        // Assert
        var output = VaultHarness.Success(result);
        Assert.Equal([new KeyValuePair<string, object?>("b", 1)], output.Values);
        Assert.Equal(["a"], output.Omitted);
    }

    [Fact]
    public async Task Record_WhenFinished_HoldsOutputReadableWithoutKey()
    {
        // AC-021
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");

        // Act
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Assert
        var stored = await _harness.StoredAsync(instance.Flow.Id);
        var text = Encoding.UTF8.GetString(Assert.IsType<byte[]>(stored.OutputPayload));
        Assert.Contains("buyer", text);
        Assert.Contains("Ana", text);
    }

    [Fact]
    public async Task GetInstanceOutputAsync_WhenPurged_ReturnsSameOutputAsBeforePurge()
    {
        // AC-014
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer], [Order, Total]);
        var instance = await CreateWithOrderAsync("Ana", 12.50m);
        await _harness.SavedAsync(instance, FlowState.Completed);
        var before = await OutputAsync(instance);

        // Act
        Assert.True((await _harness.Vault.PurgeInstanceAsync(instance.Flow.Id, CancellationToken.None)).IsSuccess);

        // Assert
        var purged = await _harness.StoredAsync(instance.Flow.Id);
        Assert.NotNull(purged.PurgedAt);
        Assert.Null(purged.Payload);
        var after = await OutputAsync(instance);
        Assert.NotEmpty(before.Values);
        Assert.Equal(before.Values.ToList(), after.Values.ToList());
        Assert.Equal(before.Omitted, after.Omitted);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenFinishedInstanceSavedWithSameState_KeepsStoredOutput()
    {
        // AC-016
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");
        var finished = await _harness.SavedAsync(instance, FlowState.Completed);
        var storedBefore = await _harness.StoredAsync(instance.Flow.Id);
        await finished.Flow.Context.StoreAsync(VaultHarness.Buyer, "Bob");

        // Act
        await _harness.SavedAsync(finished, FlowState.Completed);

        // Assert
        var storedAfter = await _harness.StoredAsync(instance.Flow.Id);
        Assert.NotNull(storedBefore.OutputPayload);
        Assert.Equal(storedBefore.OutputPayload, storedAfter.OutputPayload);
        Assert.Equal("Ana", (await OutputAsync(instance)).Values["buyer"]);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenInstanceIsPurged_IsRejected()
    {
        // AC-014
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");
        var finished = await _harness.SavedAsync(instance, FlowState.Completed);
        Assert.True((await _harness.Vault.PurgeInstanceAsync(instance.Flow.Id, CancellationToken.None)).IsSuccess);
        var purged = await _harness.StoredAsync(instance.Flow.Id);

        // Act
        var result = await _harness.Vault.SaveInstanceAsync(
            new FlowInstance(finished.Flow, purged.Revision), FlowState.Completed, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Contains("purged", result.ErrorMessage);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenDeclaredPathIsOmitted_SucceedsKeepsOthersAndLogsWarning()
    {
        // AC-012
        // Arrange: the context has no field "order".
        _harness.DeclareOutput([Order, Total], [VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");

        // Act
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Assert
        Assert.Equal(FlowState.Completed, (await _harness.StoredAsync(instance.Flow.Id)).State);
        Assert.Equal(
            KeyValuePair.Create<string, object?>("buyer", "Ana"),
            Assert.Single((await OutputAsync(instance)).Values));
        AssertOneWarning();
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenDefinitionCannotBeLoaded_SucceedsWithEmptyOutputAndLogsWarning()
    {
        // AC-013
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");
        SetupDefinitionLoad().ReturnsAsync(Result<IFlowDefinition>.Failure("The definition is gone"));

        // Act
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Assert
        await AssertCompletedWithoutOutputAsync(instance);
        AssertOneWarning();
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(TaskCanceledException))] // A timeout of the repository, not a cancelled save.
    public async Task SaveInstanceAsync_WhenDefinitionRepositoryThrows_SucceedsWithEmptyOutputAndLogsWarning(Type exceptionType)
    {
        // FR-006
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");
        SetupDefinitionLoad().ThrowsAsync(Assert.IsAssignableFrom<Exception>(Activator.CreateInstance(exceptionType)));

        // Act
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Assert
        await AssertCompletedWithoutOutputAsync(instance);
        AssertOneWarning();
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenCancelledWhileLoadingDefinition_ThrowsAndKeepsStoredState()
    {
        // FR-006: a cancelled save is not a fault of the output.
        // Arrange
        _harness.DeclareOutput([VaultHarness.Buyer]);
        var instance = await _harness.CreateAsync("Ana");
        using var cancellation = new CancellationTokenSource();
        SetupDefinitionLoad().Returns(() =>
        {
            cancellation.Cancel();
            return Task.FromCanceled<Result<IFlowDefinition>>(cancellation.Token);
        });

        // Act
        var save = () => _harness.Vault.SaveInstanceAsync(instance, FlowState.Completed, cancellation.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(save);
        Assert.Equal(FlowState.Running, (await _harness.StoredAsync(instance.Flow.Id)).State);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("throws")]
    public async Task SaveInstanceAsync_WhenOutputPathsIsNullOrThrows_SucceedsWithEmptyOutputAndLogsWarning(string fault)
    {
        // AC-025
        // Arrange
        var instance = await _harness.CreateAsync("Ana");
        var outputPaths = _harness.Definition.SetupGet(x => x.OutputPaths);
        if (fault == "null")
        {
            // The null breaks the contract on purpose: a mock or an implementer can do it.
            outputPaths.Returns((IReadOnlyList<FlowOutputPath>)null!);
        }
        else
        {
            outputPaths.Throws<InvalidOperationException>();
        }

        // Act
        await _harness.SavedAsync(instance, FlowState.Completed);

        // Assert
        await AssertCompletedWithoutOutputAsync(instance);
        AssertOneWarning();
    }

    private static string Payload(string entries) => $$"""{"formatVersion":1,"values":[{{entries}}]}""";

    private static string EnumEntry(string? type, string? assembly, string value) =>
        $$"""{"key":"a","type":"enum","enumType":"{{type}}","assembly":"{{assembly}}","value":"{{value}}"}""";

    private static FlowState StateOf(string name) => name == "Running" ? FlowState.Running : FlowState.Paused;

    private async Task<FlowInstance> CreateWithOrderAsync(string buyer, decimal total)
    {
        var order = Context.Create();
        await order.StoreAsync(Total, total);
        var context = _harness.NewContext(buyer);
        await context.StoreAsync(Order, order);
        return await CreateAsync(context);
    }

    private async Task<FlowInstance> CreateWithAnyAsync(object? value, string? buyer = null)
    {
        var context = _harness.NewContext(buyer);
        await context.StoreAsync(Any, value);
        return await CreateAsync(context);
    }

    private async Task<FlowInstance> CreateAsync(Context context)
    {
        return VaultHarness.Success(
            await _harness.Vault.CreateInstanceAsync(VaultHarness.DefinitionKey, context, CancellationToken.None));
    }

    private async Task<Guid> FinishedWithPayloadAsync(string payload)
    {
        var instance = await _harness.CreateInStateAsync(FlowState.Completed);
        _harness.Repository.AlterGetResult = record => record with { OutputPayload = Encoding.UTF8.GetBytes(payload) };
        return instance.Flow.Id;
    }

    private ISetup<IFlowDefinitionRepository, Task<Result<IFlowDefinition>>> SetupDefinitionLoad()
    {
        return _harness.DefinitionRepository.Setup(x => x.GetAsync(
            VaultHarness.DefinitionKey, VaultHarness.DefinitionVersion, It.IsAny<CancellationToken>()));
    }

    private async Task AssertCompletedWithoutOutputAsync(FlowInstance instance)
    {
        var stored = await _harness.StoredAsync(instance.Flow.Id);
        Assert.Equal(FlowState.Completed, stored.State);
        Assert.Null(stored.OutputPayload);
    }

    private void AssertOneWarning()
    {
        Assert.Single(_logger.Invocations, invocation => invocation.Arguments[0] is LogLevel.Warning);
    }

    private async Task<FlowOutput> OutputAsync(FlowInstance instance)
    {
        return VaultHarness.Success(await _harness.Vault.GetInstanceOutputAsync(instance.Flow.Id, CancellationToken.None));
    }
}
