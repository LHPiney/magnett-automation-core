using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.Contexts;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Builders;
using Magnett.Automation.Core.WorkFlows.Definitions.Implementations;
using Magnett.Automation.Server.Implementations;
using Magnett.Automation.Server.Models.Storage;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server.Paging;
using Magnett.Automation.Server.Repositories;
using Magnett.Automation.Server.Repositories.Implementations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Magnett.Automation.Server.UnitTest.Fakes;

/// <summary>
/// A vault wired to fixed fakes: a stopped clock, two known keys, a repository that records its
/// calls, a definition with the nodes Start and Second, and an event bus that records what it gets.
/// </summary>
public sealed class VaultHarness
{
    public const string DefinitionKey = "order-approval";
    public const int DefinitionVersion = 3;

    public static readonly CommonNamedKey StartKey = CommonNamedKey.Create("Start");
    public static readonly CommonNamedKey SecondKey = CommonNamedKey.Create("Second");
    public static readonly ContextField<string> Buyer = ContextField<string>.WithName("buyer");

    public VaultHarness(IFlowInstanceRepository? store = null, Mock<ILogger<FlowVault>>? logger = null)
    {
        Store = store ?? InMemoryFlowRepository.Create();
        Repository = new ObservedFlowInstanceRepository(Store);
        DefinitionRepository
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IFlowDefinition>.Success(Definition.Object));
        Vault = new FlowVault(
            DefinitionRepository.Object,
            Repository,
            Keys,
            Bus.Object,
            logger?.Object ?? NullLogger<FlowVault>.Instance,
            Time);
    }

    public Mock<IFlowDefinitionRepository> DefinitionRepository { get; } = new();

    public Mock<IEventBus> Bus { get; } = new();

    public FixedTimeProvider Time { get; } = FixedTimeProvider.Default();

    public FixedKeyProvider Keys { get; } = new();

    public IFlowInstanceRepository Store { get; }

    public ObservedFlowInstanceRepository Repository { get; }

    public Mock<IFlowDefinition> Definition { get; set; } = NewDefinition();

    public FlowVault Vault { get; }

    public static Mock<IFlowDefinition> NewDefinition()
    {
        var definition = new Mock<IFlowDefinition>();
        definition.SetupGet(x => x.Key).Returns(CommonNamedKey.Create(DefinitionKey));
        definition.SetupGet(x => x.Version).Returns(DefinitionVersion);
        definition.SetupGet(x => x.OutputPaths).Returns([]);
        definition.SetupGet(x => x.InitialNode).Returns(StartKey);
        definition.Setup(x => x.HasNode(It.IsAny<CommonNamedKey>()))
            .Returns((CommonNamedKey key) => key == StartKey || key == SecondKey);
        definition.Setup(x => x.GetNode(StartKey)).Returns(NodeDefinition.Create<NodeFake>(StartKey));
        definition.Setup(x => x.GetNode(SecondKey)).Returns(NodeDefinition.Create<NodeFake>(SecondKey));
        return definition;
    }

    /// <summary>
    /// Makes the definition declare an output. The paths come from a real definition, so they are
    /// what <see cref="FlowDefinitionBuilder.WithOutput"/> gives for the same fields.
    /// </summary>
    /// <param name="paths">The fields of each path, from the root context.</param>
    public void DeclareOutput(params CommonNamedKey[][] paths)
    {
        var builder = FlowDefinitionBuilder.Create(DefinitionKey, DefinitionVersion);
        builder.WithInitialNode<NodeFake>(StartKey);
        foreach (var path in paths)
        {
            builder.WithOutput(path);
        }

        Definition.SetupGet(x => x.OutputPaths).Returns(builder.BuildDefinition().OutputPaths);
    }

    public Context NewContext(string? buyer = null)
    {
        var context = Context.Create(Bus.Object);
        if (buyer is not null)
        {
            context.StoreAsync(Buyer, buyer).GetAwaiter().GetResult();
        }

        return context;
    }

    public async Task<FlowInstance> CreateAsync(string? buyer = null)
    {
        return Success(await Vault.CreateInstanceAsync(DefinitionKey, NewContext(buyer), CancellationToken.None));
    }

    public async Task<FlowInstance> SavedAsync(FlowInstance instance, FlowState state)
    {
        return Success(await Vault.SaveInstanceAsync(instance, state, CancellationToken.None));
    }

    public async Task<FlowInstance> CreateInStateAsync(FlowState state)
    {
        var instance = await CreateAsync();
        return state == FlowState.Running ? instance : await SavedAsync(instance, state);
    }

    public IReadOnlyList<object> PublishedEvents()
    {
        return Bus.Invocations
            .Where(invocation => invocation.Method.Name == nameof(IEventBus.PublishAsync))
            .Select(invocation => invocation.Arguments[0])
            .ToList();
    }

    public async Task<FlowInstanceRecord> StoredAsync(Guid id)
    {
        return Success(await Store.GetAsync(id, CancellationToken.None));
    }

    public async Task<IReadOnlyList<FlowInstanceTransition>> TransitionsAsync(Guid id)
    {
        return await DrainTransitionsAsync(Store, id);
    }

    /// <summary>
    /// Reads every page of the transitions of an instance, following the cursor until it is null.
    /// </summary>
    /// <param name="repository">Repository to read.</param>
    /// <param name="id">Identifier of the instance.</param>
    /// <returns>All transitions, in revision order.</returns>
    public static async Task<IReadOnlyList<FlowInstanceTransition>> DrainTransitionsAsync(
        IFlowInstanceRepository repository,
        Guid id)
    {
        var transitions = new List<FlowInstanceTransition>();
        string? cursor = null;
        do
        {
            var request = new FlowInstancePageRequest(500, cursor);
            var page = Success(await repository.GetTransitionsAsync(id, request, CancellationToken.None));
            transitions.AddRange(page.Transitions);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return transitions;
    }

    /// <summary>
    /// Returns the value of a result, and fails the test when the result is a failure.
    /// </summary>
    public static T Success<T>(Result<T> result)
    {
        if (result.IsFailure)
        {
            throw new Xunit.Sdk.XunitException($"The operation failed: {result.ErrorMessage}");
        }

        return result.Value;
    }
}
