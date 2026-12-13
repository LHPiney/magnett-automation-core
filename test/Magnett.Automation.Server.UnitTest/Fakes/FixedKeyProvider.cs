using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Snapshots;

namespace Magnett.Automation.Server.UnitTest.Fakes;

/// <summary>
/// Knows the keys "A" and "B", each with fixed material. A test picks the current key, replaces the
/// material of a key, or makes every call fail.
/// </summary>
public sealed class FixedKeyProvider : IKeyProvider
{
    public const string KeyA = "A";
    public const string KeyB = "B";

    private readonly Dictionary<string, SnapshotKey> _keys = new()
    {
        [KeyA] = new SnapshotKey(KeyA, Material(0x11)),
        [KeyB] = new SnapshotKey(KeyB, Material(0x22)),
    };

    public string CurrentKeyId { get; set; } = KeyA;

    public bool Fails { get; set; }

    public void ReplaceMaterial(string keyId, byte fill) => _keys[keyId] = new SnapshotKey(keyId, Material(fill));

    public void Replace(SnapshotKey key) => _keys[key.KeyId] = key;

    public Task<Result<SnapshotKey>> GetCurrentKeyAsync(CancellationToken ct) => GetKeyAsync(CurrentKeyId, ct);

    public Task<Result<SnapshotKey>> GetKeyAsync(string keyId, CancellationToken ct)
    {
        if (Fails)
        {
            return Task.FromResult(Result<SnapshotKey>.Failure("The key store is down", new InvalidOperationException("key store down")));
        }

        return Task.FromResult(_keys.TryGetValue(keyId, out var key)
            ? Result<SnapshotKey>.Success(key)
            : Result<SnapshotKey>.Failure($"Unknown key '{keyId}'"));
    }

    private static byte[] Material(byte fill)
    {
        var material = new byte[32];
        Array.Fill(material, fill);
        return material;
    }
}
