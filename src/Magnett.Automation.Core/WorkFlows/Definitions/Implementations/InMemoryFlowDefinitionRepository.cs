using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

/// <summary>
/// An <see cref="IFlowDefinitionRepository"/> that keeps definitions in memory, for tests and
/// development. It applies the same key rule as the file repository and accepts any
/// <see cref="IFlowDefinition"/>. It is thread-safe.
/// </summary>
/// <remarks>
/// The repository keeps the definition instance it was given and does not copy it. Do not keep
/// modifying the builder after <see cref="AddAsync"/>: a later change would alter the stored version.
/// </remarks>
public class InMemoryFlowDefinitionRepository : IFlowDefinitionRepository
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, IFlowDefinition>> _definitions = new();

    /// <inheritdoc/>
    public Task<Result<IFlowDefinition>> GetAsync(
        string            key,
        int?              version = null,
        CancellationToken ct      = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ct.ThrowIfCancellationRequested();

        var invalid = FlowDefinitionKeyRule.Validate(key, version);
        if (invalid != null)
        {
            return Task.FromResult(Result<IFlowDefinition>.Failure(invalid.Message, invalid));
        }

        return Task.FromResult(Find(key, version));
    }

    /// <inheritdoc/>
    public Task<Result> AddAsync(
        IFlowDefinition   definition,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ct.ThrowIfCancellationRequested();

        var key = definition.Key.Name;

        var invalid = FlowDefinitionKeyRule.Validate(key, definition.Version);
        if (invalid != null)
        {
            return Task.FromResult(Result.Failure(invalid.Message, invalid));
        }

        var versions = _definitions.GetOrAdd(Normalize(key), _ => new ConcurrentDictionary<int, IFlowDefinition>());

        if (versions.TryAdd(definition.Version, definition))
        {
            return Task.FromResult(Result.Success());
        }

        var exists = new DefinitionAlreadyExistsException(key, definition.Version);
        return Task.FromResult(Result.Failure(exists.Message, exists));
    }

    private Result<IFlowDefinition> Find(string key, int? version)
    {
        if (_definitions.TryGetValue(Normalize(key), out var versions))
        {
            var wanted = version ?? (versions.IsEmpty ? 0 : versions.Keys.Max());

            if (versions.TryGetValue(wanted, out var definition))
            {
                return Result<IFlowDefinition>.Success(definition);
            }
        }

        var notFound = new DefinitionNotFoundException(key, version);
        return Result<IFlowDefinition>.Failure(notFound.Message, notFound);
    }

    private static string Normalize(string key)
    {
        return key.ToLowerInvariant();
    }
}
