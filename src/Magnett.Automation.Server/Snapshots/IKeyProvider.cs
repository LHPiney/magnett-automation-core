using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;

namespace Magnett.Automation.Server.Snapshots;

/// <summary>
/// Supplies the keys that encrypt and decrypt stored flow snapshots.
/// </summary>
public interface IKeyProvider
{
    /// <summary>
    /// Gets the key used to encrypt new snapshots.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The current key, or a failure when it cannot be obtained.</returns>
    Task<Result<SnapshotKey>> GetCurrentKeyAsync(CancellationToken ct);

    /// <summary>
    /// Gets the key with the given identifier, so snapshots written with an earlier key stay readable.
    /// </summary>
    /// <param name="keyId">Identifier stored with the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The key, or a failure when it is unknown or cannot be obtained.</returns>
    Task<Result<SnapshotKey>> GetKeyAsync(string keyId, CancellationToken ct);
}
