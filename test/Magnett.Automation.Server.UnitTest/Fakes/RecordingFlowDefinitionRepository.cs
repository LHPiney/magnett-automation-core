using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Definitions;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;

namespace Magnett.Automation.Server.UnitTest.Fakes;

/// <summary>
/// A definition repository that is not one of the shipped ones: it keeps definitions in a dictionary,
/// treats keys as case-insensitive, and records each call as <c>Add(key,version)</c> or <c>Get(key,version)</c>
/// (version <c>latest</c> when none was asked).
/// </summary>
public sealed class RecordingFlowDefinitionRepository : IFlowDefinitionRepository
{
    private readonly Dictionary<(string Key, int Version), IFlowDefinition> _definitions = new();

    public List<string> Calls { get; } = new();

    public Task<Result<IFlowDefinition>> GetAsync(string key, int? version = null, CancellationToken ct = default)
    {
        Calls.Add($"Get({key},{version?.ToString() ?? "latest"})");

        var wanted = version ?? LatestVersion(key);
        if (wanted is not null && _definitions.TryGetValue((key.ToLowerInvariant(), wanted.Value), out var definition))
        {
            return Task.FromResult(Result<IFlowDefinition>.Success(definition));
        }

        var notFound = new DefinitionNotFoundException(key, version);
        return Task.FromResult(Result<IFlowDefinition>.Failure(notFound.Message, notFound));
    }

    public Task<Result> AddAsync(IFlowDefinition definition, CancellationToken ct = default)
    {
        var key = definition.Key.Name;
        Calls.Add($"Add({key},{definition.Version})");

        if (_definitions.TryAdd((key.ToLowerInvariant(), definition.Version), definition))
        {
            return Task.FromResult(Result.Success());
        }

        var exists = new DefinitionAlreadyExistsException(key, definition.Version);
        return Task.FromResult(Result.Failure(exists.Message, exists));
    }

    private int? LatestVersion(string key)
    {
        var versions = _definitions.Keys
            .Where(k => k.Key == key.ToLowerInvariant())
            .Select(k => (int?)k.Version);

        return versions.Max();
    }
}
