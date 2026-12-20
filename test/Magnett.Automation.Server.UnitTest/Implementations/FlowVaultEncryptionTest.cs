using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;
using Magnett.Automation.Server;
using Magnett.Automation.Server.Events;
using Magnett.Automation.Server.Snapshots;
using Magnett.Automation.Server.UnitTest.Fakes;
using Xunit;

namespace Magnett.Automation.Server.UnitTest.Implementations;

public class FlowVaultEncryptionTest
{
    private const string Secret = "secret-buyer-name-0123456789";

    private readonly VaultHarness _harness = new();

    [Fact]
    public async Task SaveInstanceAsync_WhenContextHoldsKnownString_NoPayloadContainsItAndRecordCarriesCurrentKeyId()
    {
        // AC-009
        // Arrange
        var created = await _harness.CreateAsync(Secret);

        // Act
        await _harness.SavedAsync(created, FlowState.Paused);

        // Assert
        var needle = Encoding.UTF8.GetBytes(Secret);
        Assert.Equal(2, _harness.Repository.Payloads.Count);
        Assert.All(_harness.Repository.Payloads, payload => Assert.True(payload.AsSpan().IndexOf(needle) < 0));
        Assert.All(_harness.Repository.WrittenRecords, record => Assert.Equal(FixedKeyProvider.KeyA, record.KeyId));
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenWritten_PayloadStartsWithEnvelopeVersionOne()
    {
        // Act
        await _harness.CreateAsync();

        // Assert
        var payload = Assert.Single(_harness.Repository.Payloads);
        Assert.Equal(0x01, payload[0]);
        Assert.True(payload.Length > 1 + 12 + 16);
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenSavedTwiceWithSameContent_PayloadsDiffer()
    {
        // Arrange: the clock stands still, so both saves encrypt the same plain bytes.
        var created = await _harness.CreateAsync("Ana");
        var paused = await _harness.SavedAsync(created, FlowState.Paused);

        // Act
        await _harness.SavedAsync(paused, FlowState.Paused);

        // Assert
        Assert.Equal(3, _harness.Repository.Payloads.Count);
        Assert.NotEqual(_harness.Repository.Payloads[1], _harness.Repository.Payloads[2]);
    }

    [Theory]
    [InlineData("OtherKey")]
    [InlineData("FlippedByte")]
    [InlineData("MovedPayload")]
    [InlineData("ChangedState")]
    [InlineData("RelabelledKeyId")]
    public async Task GetInstanceAsync_WhenRecordTampered_FailsWithFlowSnapshotException(string tampering)
    {
        // AC-010
        // Arrange
        var created = await _harness.CreateAsync("Ana");
        var paused = await _harness.SavedAsync(created, FlowState.Paused);
        var otherPayload = (await _harness.StoredAsync((await _harness.CreateAsync("Bea")).Flow.Id)).Payload;
        Tamper(tampering, otherPayload);

        // Act
        var instance = await _harness.Vault.GetInstanceAsync(paused.Flow.Id, CancellationToken.None);
        var snapshot = await _harness.Vault.GetSnapshotAsync(paused.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(instance.IsFailure);
        Assert.IsType<FlowSnapshotException>(instance.Exception);
        Assert.True(snapshot.IsFailure);
        Assert.IsType<FlowSnapshotException>(snapshot.Exception);
    }

    private void Tamper(string tampering, byte[]? otherPayload)
    {
        switch (tampering)
        {
            case "OtherKey":
                _harness.Keys.ReplaceMaterial(FixedKeyProvider.KeyA, 0x33);
                break;
            case "FlippedByte":
                _harness.Repository.AlterGetResult = record => record with { Payload = FlipLastByte(record.Payload) };
                break;
            case "MovedPayload":
                _harness.Repository.AlterGetResult = record => record with { Payload = otherPayload };
                break;
            case "ChangedState":
                _harness.Repository.AlterGetResult = record => record with { State = FlowState.Running };
                break;
            default:
                _harness.Repository.AlterGetResult = record => record with { KeyId = FixedKeyProvider.KeyB };
                break;
        }
    }

    private static byte[]? FlipLastByte(byte[]? payload)
    {
        var copy = (byte[]?)payload?.Clone();
        copy![^1] ^= 0x01; // The payload of a stored instance is never null and never empty.
        return copy;
    }

    [Fact]
    public async Task GetInstanceAsync_WhenKeyMaterialArrayChangesAfterCreation_StillDecryptsBecauseMaterialWasCopied()
    {
        // Arrange
        var material = new byte[32];
        Array.Fill(material, (byte)0x33);
        _harness.Keys.Replace(new SnapshotKey(FixedKeyProvider.KeyA, material));
        var created = await _harness.CreateAsync("Ana");
        Array.Clear(material);

        // Act
        var result = await _harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenRecordUsesPreviousKnownKey_ReadsItAndNextSaveUsesCurrentKey()
    {
        // AC-011
        // Arrange
        var created = await _harness.CreateAsync("Ana");
        _harness.Keys.CurrentKeyId = FixedKeyProvider.KeyB;

        // Act
        var read = await _harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);
        var saved = await _harness.Vault.SaveInstanceAsync(VaultHarness.Success(read), FlowState.Paused, CancellationToken.None);

        // Assert
        Assert.True(read.IsSuccess);
        Assert.True(saved.IsSuccess);
        Assert.Equal(FixedKeyProvider.KeyB, (await _harness.StoredAsync(created.Flow.Id)).KeyId);
        var again = await _harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);
        Assert.True(again.IsSuccess);
        Assert.Equal("Ana", VaultHarness.Success(again).Flow.Context.Value(VaultHarness.Buyer));
    }

    [Fact]
    public async Task GetInstanceAsync_WhenKeyProviderFailsOnRead_FailsWithFlowSnapshotExceptionHoldingProviderException()
    {
        // PD-5
        // Arrange
        var created = await _harness.CreateAsync();
        _harness.Keys.Fails = true;

        // Act
        var result = await _harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        var exception = Assert.IsType<FlowSnapshotException>(result.Exception);
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public async Task GetInstanceAsync_WhenKeyIdUnknownToProvider_FailsWithFlowSnapshotException()
    {
        // Arrange
        var created = await _harness.CreateAsync();
        _harness.Repository.AlterGetResult = record => record with { KeyId = "unknown" };

        // Act
        var result = await _harness.Vault.GetInstanceAsync(created.Flow.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.IsType<FlowSnapshotException>(result.Exception);
    }

    [Fact]
    public async Task CreateInstanceAsync_WhenKeyProviderFails_FailsAndWritesNothing()
    {
        // Arrange
        _harness.Keys.Fails = true;

        // Act
        var result = await _harness.Vault.CreateInstanceAsync(VaultHarness.DefinitionKey, _harness.NewContext(), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.AddAsync), _harness.Repository.Calls);
        Assert.IsType<FlowInstanceCreationFailedEvent>(Assert.Single(_harness.Vault.LocalEvents));
    }

    [Fact]
    public async Task SaveInstanceAsync_WhenKeyProviderFails_FailsWritesNothingAndEmitsFlowInstanceSaveFailedEvent()
    {
        // Arrange
        var created = await _harness.CreateAsync();
        var before = await _harness.StoredAsync(created.Flow.Id);
        _harness.Keys.Fails = true;

        // Act
        var result = await _harness.Vault.SaveInstanceAsync(created, FlowState.Paused, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.UpdateAsync), _harness.Repository.Calls);
        Assert.Equal(before.Revision, (await _harness.StoredAsync(created.Flow.Id)).Revision);
        Assert.Contains(_harness.Vault.LocalEvents, e => e is FlowInstanceSaveFailedEvent);
    }

    [Fact]
    public async Task RestoreInstanceAsync_WhenKeyProviderFails_FailsAndWritesNothing()
    {
        // Arrange
        _harness.Keys.Fails = true;
        var snapshot = new FlowSnapshot(
            Guid.Parse("2f6c0000-0000-0000-0000-000000000001"), FlowState.Running, VaultHarness.StartKey.Name,
            VaultHarness.DefinitionKey, VaultHarness.DefinitionVersion, Guid.NewGuid(), _harness.Time.Now.UtcDateTime,
            _harness.Time.Now.UtcDateTime, Array.Empty<SnapshotNode>());

        // Act
        var result = await _harness.Vault.RestoreInstanceAsync(snapshot, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.DoesNotContain(nameof(ObservedFlowInstanceRepository.AddAsync), _harness.Repository.Calls);
    }
}
