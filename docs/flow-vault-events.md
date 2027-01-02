# FlowVault Events

Este documento identifica los tipos de eventos que el `FlowVault` podría emitir para notificar sobre las operaciones realizadas sobre definiciones de flujos e instancias de flujos.

## Eventos de Definiciones (Flow Definitions)

### 1. FlowDefinitionPublishedEvent
**Cuándo se emite:** Cuando una definición de flujo es publicada exitosamente (`PublishDefinitionAsync`).

**Data:**
```csharp
public record FlowDefinitionPublishedEvent(
    string DefinitionKey,
    int Version,
    DateTime PublishedAt
) : Event("FlowDefinitionPublished", "FlowVault");
```

**Usage:** Notificar a sistemas externos sobre nuevas versiones de definiciones, actualizar cachés, etc.

---

### 2. FlowDefinitionPublishFailedEvent
**Cuándo se emite:** Cuando falla la publicación de una definición.

**Data:**
```csharp
public record FlowDefinitionPublishFailedEvent(
    string DefinitionKey,
    int Version,
    string ErrorMessage,
    Exception? Exception = null
) : Event("FlowDefinitionPublishFailed", "FlowVault");
```

**Usage:** Logging, alertas, sistemas de notificación.

---

## Eventos de Instancias (Flow Instances)

### 3. FlowInstanceCreatedEvent
**When it is emitted:** When `CreateInstanceAsync` creates an instance successfully, after the write succeeds.

**Data:**
```csharp
public record FlowInstanceCreatedEvent(
    Guid FlowId,
    string DefinitionKey,
    int DefinitionVersion,
    DateTime CreatedAt
) : Event("FlowInstanceCreated", "FlowVault");
```

**Usage:**
- Notify the start of executions
- Start monitoring
- Update dashboards
- Integrations with external systems

---

### 4. FlowInstanceCreationFailedEvent
**When it is emitted:** When `CreateInstanceAsync` fails after its argument checks: the definition cannot be read, the snapshot cannot be built or encrypted, or the write fails. It is not sent for a null or empty key or a null context.

**Data:**
```csharp
public record FlowInstanceCreationFailedEvent(
    string DefinitionKey,
    string ErrorMessage,
    Exception? Exception = null
) : Event("FlowInstanceCreationFailed", "FlowVault");
```

**Usage:** Alerts, error analysis.

---

### 5. FlowInstanceStateChangedEvent
**When it is emitted:** When `SaveInstanceAsync` successfully stores a state change, after the write succeeds and after the state machine is dispatched (the orchestrator pauses or resumes the `IFlow`, then saves the state). It is not sent when the state is unchanged.

**Data:**
```csharp
public record FlowInstanceStateChangedEvent(
    Guid FlowId,
    string PreviousState,
    string NewState,
    DateTime ChangedAt,
    string? Reason = null
) : Event("FlowInstanceStateChanged", "FlowVault");
```

**Usage:**
- State tracking
- Auditing
- Real-time dashboards
- Notifications to users

---

### 6. FlowInstancePausedEvent
**When it is emitted:** When `SaveInstanceAsync` successfully stores a state change to `Paused`, after the write succeeds.

**Data:**
```csharp
public record FlowInstancePausedEvent(
    Guid FlowId,
    DateTime PausedAt,
    string? Reason = null
) : Event("FlowInstancePaused", "FlowVault");
```

**Usage:**
- Notify manual or automatic pauses
- Alerting system
- Performance analysis

---

### 7. FlowInstanceResumedEvent
**When it is emitted:** When `SaveInstanceAsync` successfully stores a state change to `Running` (a resume), after the write succeeds.

**Data:**
```csharp
public record FlowInstanceResumedEvent(
    Guid FlowId,
    DateTime ResumedAt
) : Event("FlowInstanceResumed", "FlowVault");
```

**Usage:** Monitoring, pause-time metrics.

---

### 8. FlowInstanceSavedEvent
**When it is emitted:** After every successful `SaveInstanceAsync`, including saves that do not change the state. It is sent after the state change events.

**Data:**
```csharp
public record FlowInstanceSavedEvent(
    Guid FlowId,
    string State,
    DateTime SavedAt
) : Event("FlowInstanceSaved", "FlowVault");
```

**Usage:**
- Confirm persistence
- Synchronization between systems
- Backup/Replication

---

### 9. FlowInstanceSaveFailedEvent
**When it is emitted:** When a save fails. Every failure of `SaveInstanceAsync` sends it, and so does a `RestoreInstanceAsync` that fails to encrypt or store the restored flow. Causes:
- The instance is not stored, or is purged.
- The revision is stale (`FlowInstanceConflictException`).
- The transition is not allowed. **New:** before this change, a rejected transition sent no event; it now sends this event.
- The instance is not stored. **New:** `SaveInstanceAsync` on an id that is not stored now sends this event; before, it sent none.
- **New:** `RestoreInstanceAsync` on an id that already exists now sends this event, through the conflict reported by the repository's `AddAsync`; before, the `ExistsAsync` pre-check failed without an event.
- A `Running` or `Paused` flow has no current node.
- The key or the encryption fails.
- The repository fails (read or write).

Nothing is written when a save fails.

**Data:**
```csharp
public record FlowInstanceSaveFailedEvent(
    Guid FlowId,
    string ErrorMessage,
    Exception? Exception = null
) : Event("FlowInstanceSaveFailed", "FlowVault");
```

**Usage:** Critical alerts, error logging.

---

## Eventos Adicionales (Opcionales)

### 10. FlowInstanceCompletedEvent
**When it is emitted:** When `SaveInstanceAsync` successfully stores a state change to `Completed`. It is always sent with `Success = true`.

**Data:**
```csharp
public record FlowInstanceCompletedEvent(
    Guid FlowId,
    DateTime CompletedAt,
    bool Success,
    string? FailureReason = null
) : Event("FlowInstanceCompleted", "FlowVault");
```

**Usage:**
- Notify completion
- Resource cleanup
- Execution reports

---

### 11. FlowInstanceFailedEvent
**When it is emitted:** When `SaveInstanceAsync` successfully stores a state change to `Failed`. The message is always `Flow instance reported as failed by the orchestrator`.

**Data:**
```csharp
public record FlowInstanceFailedEvent(
    Guid FlowId,
    string ErrorMessage,
    Exception? Exception = null,
    DateTime FailedAt = default
) : Event("FlowInstanceFailed", "FlowVault");
```

**Usage:** Alerts, error analysis, notifications.

---

### 12. FlowDefinitionRetrievedEvent
**Cuándo se emite:** Cuando se recupera una definición (`GetDefinitionAsync`) - útil para auditoría.

**Data:**
```csharp
public record FlowDefinitionRetrievedEvent(
    string DefinitionKey,
    int? Version,
    DateTime RetrievedAt
) : Event("FlowDefinitionRetrieved", "FlowVault");
```

**Usage:** Auditoría, métricas de acceso.

---

### 13. FlowInstanceRetrievedEvent
**When it is emitted:** When `GetInstanceAsync` succeeds, after the flow is rebuilt. It is not sent when the call fails, including for a `Completed` or `Failed` instance.

**Data:**
```csharp
public record FlowInstanceRetrievedEvent(
    Guid FlowId,
    DateTime RetrievedAt
) : Event("FlowInstanceRetrieved", "FlowVault");
```

**Usage:** Auditing, access metrics.

---

### 14. FlowInstancePurgedEvent
**When it is emitted:** Once, when `PurgeInstanceAsync` removes the stored snapshot of a `Completed` or `Failed` instance, after the repository confirms the purge. `PurgedAt` is the time the vault gave the repository, so it equals the `PurgedAt` of the stored record. It is not sent when the purge fails, nor when the instance was already purged. A failure to publish it does not fail the purge: the failure is logged and the call still succeeds.

**Data:**
```csharp
public record FlowInstancePurgedEvent(
    Guid FlowId,
    DateTime PurgedAt
) : Event;
```

**Usage:** Auditing, data retention reports, cache invalidation.

---

## Operations and Events

Only the operations listed here send instance events. `GetSnapshotAsync`, `ListInstancesAsync`, `GetInstanceHistoryAsync` and `GetInstanceOutputAsync` send no event. `PurgeInstanceAsync` sends `FlowInstancePurgedEvent` only when it purges. `GetRunningInstancesAsync` was replaced by `ListInstancesAsync`.

| Operation | Returns | Event on success | Event on failure |
|-----------|---------|------------------|------------------|
| `CreateInstanceAsync` | `FlowInstance` (revision 1) | `FlowInstanceCreatedEvent` | `FlowInstanceCreationFailedEvent` (not for invalid arguments) |
| `GetInstanceAsync` | `FlowInstance` | `FlowInstanceRetrievedEvent` | None |
| `SaveInstanceAsync` | `FlowInstance` with the new revision | State machine events, then state change events, then `FlowInstanceSavedEvent` | `FlowInstanceSaveFailedEvent` (not for a null instance or state) |
| `RestoreInstanceAsync` | `FlowInstance` (revision 1) | None | `FlowInstanceSaveFailedEvent` when encryption or storage fails; none for other failures |
| `GetSnapshotAsync` | `FlowSnapshot` | None | None |
| `ListInstancesAsync` | `FlowInstancePage` | None | None |
| `GetInstanceHistoryAsync` | `FlowInstanceHistoryPage` | None | None |
| `GetInstanceOutputAsync` | `FlowOutput` | None | None |
| `PurgeInstanceAsync` | `Result` | `FlowInstancePurgedEvent` (none when the instance was already purged) | None |

---

## Priorización de Implementación

### Fase 1 (Críticos - MVP):
1. ✅ `FlowInstanceCreatedEvent` - Esencial para monitoreo
2. ✅ `FlowInstanceStateChangedEvent` - Tracking de estados
3. ✅ `FlowDefinitionPublishedEvent` - Gestión de versiones

### Fase 2 (Importantes):
4. ✅ `FlowInstancePausedEvent`
5. ✅ `FlowInstanceResumedEvent`
6. ✅ `FlowInstanceSaveFailedEvent` - Alertas críticas

### Fase 3 (Mejoras):
7. ✅ `FlowInstanceCreationFailedEvent`
8. ✅ `FlowDefinitionPublishFailedEvent`
9. ✅ `FlowInstanceSavedEvent` - Si se necesita confirmación

### Fase 4 (Opcionales - Auditoría):
10. ✅ `FlowInstanceCompletedEvent`
11. ✅ `FlowInstanceFailedEvent`
12. ✅ `FlowDefinitionRetrievedEvent`
13. ✅ `FlowInstanceRetrievedEvent`

---

## Usage Example

```csharp
// In FlowVault.CreateInstanceAsync, after the repository write succeeds:
await EmitEventAsync(
    FlowInstanceCreatedEvent.Create(flow.Id, definitionKey, definition.Version),
    ct);

return Result<FlowInstance>.Success(new FlowInstance(flow, FirstRevision));
```

---

## Reading the Instance History

`GetInstanceHistoryAsync` returns the state history of an instance one page at a time. The method below reads the whole history in pages of 100 and follows `NextCursor` until it is null:

```csharp
public async Task<Result<List<FlowInstanceHistoryEntry>>> ReadHistoryAsync(Guid instanceId, CancellationToken ct)
{
    var entries = new List<FlowInstanceHistoryEntry>();
    string? cursor = null;

    do
    {
        var result = await _vault.GetInstanceHistoryAsync(instanceId, new FlowInstancePageRequest(100, cursor), ct);
        if (result.IsFailure)
        {
            return Result<List<FlowInstanceHistoryEntry>>.Failure(result.ErrorMessage ?? "Failed to read the history");
        }

        entries.AddRange(result.Value.Entries);
        cursor = result.Value.NextCursor;
    }
    while (cursor is not null);

    return Result<List<FlowInstanceHistoryEntry>>.Success(entries);
}
```

- Entries come in ascending revision order, within a page and across pages.
- The history of a purged instance stays readable.
- Saving the stored state again, or a purge, adds no entry to the history.
- An invalid cursor or an unknown id returns a failed `Result`; nothing is thrown. An unknown id carries a `FlowInstanceNotFoundException` in the `Exception` property of the `Result`, and it wins over an invalid cursor. An invalid cursor carries an `ArgumentException`.
- The cursor is opaque: pass it back as received and do not parse or build it.

---

## Reading the Instance Output

A flow definition can declare output fields (see "Flow output" in the API reference, `docs/api/index.md`). When `SaveInstanceAsync` moves an instance to `Completed` or `Failed`, the vault reads the declared fields from the context being saved and stores them with the instance record, in the same write as the state change. `GetInstanceOutputAsync` returns them without opening the snapshot, so it needs no key, and it also works after `PurgeInstanceAsync`.

```csharp
var result = await _vault.GetInstanceOutputAsync(instanceId, ct);
if (result.IsSuccess)
{
    var buyer = result.Value.Values["order.buyer"];
}
```

> **Warning:** the output is stored in clear text and is not authenticated, unlike the snapshot, and it survives a purge. Do not declare a field that holds a secret, a credential or personal data that must stay encrypted.

- A `Running` or `Paused` instance returns a failed `Result` whose message names the state. An unknown id returns a failed `Result` with a `FlowInstanceNotFoundException`.
- A finished instance with no stored output (saved before this feature, or with no declaration) returns an empty output as a success.
- Only simple values are stored: text, booleans, numbers, `Guid`, dates and times, durations and enumerations. A value keeps its type after the round trip. A `DateTime` is stored in UTC.
- A declared path that cannot be read, or whose value is of another type (a complex object, a collection), is left out of the stored output and the vault logs a warning. The save still succeeds. `FlowOutput.Omitted` does not list that path here.
- If the definition cannot be loaded at the finish, the save succeeds with an empty output and a warning is logged.
- A stored output that cannot be read fails with a `FlowSnapshotException`.
- An enumeration is readable only when its assembly is already loaded in the process: the vault never loads an assembly that the stored output names. Otherwise, for example right after a restart, that value is left out, its path is listed in `FlowOutput.Omitted`, and the other values are returned.
- `ListInstancesAsync` summaries carry no output, and the output adds no event.
- A repository stores the output bytes as given and keeps them when a purge clears the snapshot payload (`FlowInstanceRecord.OutputPayload`).

---

## Notas de Diseño

1. **Caller**: Todos los eventos usan `"FlowVault"` como caller para identificar el origen.
2. **Timestamps**: Usar `DateTime.UtcNow` para consistencia.
3. **Error Handling**: Los eventos de error incluyen `Exception?` opcional para debugging.
4. **Idempotencia**: Los eventos deben ser idempotentes (poder procesarse múltiples veces sin efectos secundarios).
5. **Versionado**: Los eventos son records inmutables, facilitando el versionado futuro.
