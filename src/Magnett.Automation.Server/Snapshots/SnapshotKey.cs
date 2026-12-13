using System;

namespace Magnett.Automation.Server.Snapshots;

/// <summary>
/// A 256-bit key with its identifier. The key material is never exposed publicly or printed.
/// </summary>
public sealed class SnapshotKey
{
    private const int MaterialLength = 32;

    private readonly byte[] _material;

    /// <summary>
    /// Creates a key. The material is copied, so later changes by the caller have no effect.
    /// </summary>
    /// <param name="keyId">Identifier stored with every snapshot the key encrypts.</param>
    /// <param name="material">Key material, exactly 32 bytes.</param>
    /// <exception cref="ArgumentNullException">The material is null.</exception>
    /// <exception cref="ArgumentException">The key id is null, empty or blank, or the material is not 32 bytes.</exception>
    public SnapshotKey(string keyId, byte[] material)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ArgumentNullException.ThrowIfNull(material);

        if (material.Length != MaterialLength)
        {
            throw new ArgumentException($"The key material must be {MaterialLength} bytes.", nameof(material));
        }

        KeyId = keyId;
        _material = (byte[])material.Clone();
    }

    /// <summary>
    /// Identifier of the key.
    /// </summary>
    public string KeyId { get; }

    internal ReadOnlySpan<byte> Material => _material;

    /// <summary>
    /// Returns the key id only, never the material.
    /// </summary>
    /// <returns>The key id.</returns>
    public override string ToString() => KeyId;
}
