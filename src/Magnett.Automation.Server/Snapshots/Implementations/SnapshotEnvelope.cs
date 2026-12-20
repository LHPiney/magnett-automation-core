using System;
using System.Security.Cryptography;
using System.Text;
using Magnett.Automation.Server.Exceptions;

namespace Magnett.Automation.Server.Snapshots.Implementations;

/// <summary>
/// The byte layout of an encrypted snapshot: a version byte, a 12-byte random nonce, the
/// ciphertext and a 16-byte tag, in that order, sealed with AES-256-GCM. The associated data is
/// the version byte, the instance id (16 bytes, big-endian) and the UTF-8 key id, so a payload
/// moved to another instance or relabelled with another key fails to open.
/// </summary>
internal static class SnapshotEnvelope
{
    private const byte Version = 0x01;
    private const int VersionLength = 1;
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int GuidLength = 16;

    public static byte[] Seal(ReadOnlySpan<byte> plaintext, SnapshotKey key, Guid instanceId)
    {
        var sealedBytes = new byte[VersionLength + NonceLength + plaintext.Length + TagLength];
        sealedBytes[0] = Version;

        var nonce = sealedBytes.AsSpan(VersionLength, NonceLength);
        var ciphertext = sealedBytes.AsSpan(VersionLength + NonceLength, plaintext.Length);
        var tag = sealedBytes.AsSpan(VersionLength + NonceLength + plaintext.Length, TagLength);
        RandomNumberGenerator.Fill(nonce);

        try
        {
            using var cipher = new AesGcm(key.Material, TagLength);
            cipher.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(key.KeyId, instanceId));
        }
        catch (CryptographicException exception)
        {
            throw new FlowSnapshotException("The flow snapshot could not be encrypted.", exception);
        }

        return sealedBytes;
    }

    public static byte[] Open(ReadOnlySpan<byte> payload, SnapshotKey key, Guid instanceId)
    {
        if (payload.Length < VersionLength + NonceLength + TagLength)
        {
            throw new FlowSnapshotException("The encrypted flow snapshot is too short.");
        }

        if (payload[0] != Version)
        {
            throw new FlowSnapshotException($"Unsupported encrypted flow snapshot version {payload[0]}.");
        }

        var ciphertextLength = payload.Length - VersionLength - NonceLength - TagLength;
        var nonce = payload.Slice(VersionLength, NonceLength);
        var ciphertext = payload.Slice(VersionLength + NonceLength, ciphertextLength);
        var tag = payload.Slice(VersionLength + NonceLength + ciphertextLength, TagLength);
        var plaintext = new byte[ciphertextLength];

        try
        {
            using var cipher = new AesGcm(key.Material, TagLength);
            cipher.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData(key.KeyId, instanceId));
        }
        catch (CryptographicException exception)
        {
            throw new FlowSnapshotException("The encrypted flow snapshot could not be decrypted.", exception);
        }

        return plaintext;
    }

    private static byte[] AssociatedData(string keyId, Guid instanceId)
    {
        var keyIdBytes = Encoding.UTF8.GetBytes(keyId);
        var data = new byte[VersionLength + GuidLength + keyIdBytes.Length];
        data[0] = Version;
        instanceId.TryWriteBytes(data.AsSpan(VersionLength, GuidLength), bigEndian: true, out _);
        keyIdBytes.CopyTo(data, VersionLength + GuidLength);
        return data;
    }
}
