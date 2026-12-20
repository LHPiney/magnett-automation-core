using System.Threading;
using Magnett.Automation.Core.Commons;

namespace Magnett.Automation.Core.WorkFlows.Definitions;

/// <summary>
/// A store of flow definitions, addressed by key and version. A key and version is
/// immutable once added: a new version number is the only way to change a definition.
/// </summary>
/// <remarks>
/// Keys are case-insensitive. Expected failures are returned as a failed <see cref="Result"/>
/// whose exception tells the kind: <see cref="ArgumentException"/> for an invalid key or version,
/// <see cref="Exceptions.DefinitionNotFoundException"/> and
/// <see cref="Exceptions.DefinitionAlreadyExistsException"/>. Only a null argument or an already
/// cancelled token throws.
/// </remarks>
public interface IFlowDefinitionRepository
{
    /// <summary>
    /// Reads a definition.
    /// </summary>
    /// <param name="key">The definition key.</param>
    /// <param name="version">The version to read, or null for the latest (highest) version.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The definition, or a failure: <see cref="ArgumentException"/> when the key or version is invalid,
    /// <see cref="Exceptions.DefinitionNotFoundException"/> when the key or version is not stored.
    /// </returns>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    /// <exception cref="OperationCanceledException">The token is already cancelled.</exception>
    Task<Result<IFlowDefinition>> GetAsync(
        string            key,
        int?              version = null,
        CancellationToken ct      = default);

    /// <summary>
    /// Stores a definition under its own key and version. It never replaces a stored definition,
    /// and it is atomic: of several concurrent adds of the same key and version, one succeeds.
    /// </summary>
    /// <param name="definition">The definition to store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Success, or a failure: <see cref="ArgumentException"/> when the key or version is invalid,
    /// <see cref="Exceptions.DefinitionAlreadyExistsException"/> when the key and version are stored.
    /// </returns>
    /// <exception cref="ArgumentNullException">The definition is null.</exception>
    /// <exception cref="OperationCanceledException">The token is already cancelled.</exception>
    Task<Result> AddAsync(
        IFlowDefinition   definition,
        CancellationToken ct = default);
}
