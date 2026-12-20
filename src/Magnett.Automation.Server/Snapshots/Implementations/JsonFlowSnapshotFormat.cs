using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Server.Exceptions;
using Magnett.Automation.Server.Models.Vault;

namespace Magnett.Automation.Server.Snapshots.Implementations;

/// <summary>
/// JSON implementation of <see cref="IFlowSnapshotFormat"/>, and the only format in v1.
/// The output is flat: a header, a <c>types</c> list with each type once, and a
/// <c>nodes</c> list that refers to the types and to parent nodes by id.
/// </summary>
public sealed class JsonFlowSnapshotFormat : IFlowSnapshotFormat
{
    private const int CurrentFormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly FlowState[] KnownStates =
    {
        FlowState.Running, FlowState.Paused, FlowState.Completed, FlowState.Failed,
    };

    private JsonFlowSnapshotFormat()
    {
    }

    /// <summary>
    /// Creates the JSON format.
    /// </summary>
    /// <returns>A new JSON snapshot format.</returns>
    public static JsonFlowSnapshotFormat Create() => new();

    /// <inheritdoc />
    public Result<ReadOnlyMemory<byte>> Write(FlowSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        try
        {
            var types = new List<SnapshotType>();
            var typeIds = new Dictionary<SnapshotType, int>();
            var nodes = new List<NodeDto>();

            for (var index = 0; index < snapshot.Nodes.Count; index++)
            {
                var node = snapshot.Nodes[index];
                var typeId = TypeIdOf(node.Type, types, typeIds);
                var valueTypeId = node.ValueType is null ? (int?)null : TypeIdOf(node.ValueType, types, typeIds);

                nodes.Add(new NodeDto(
                    index + 1,
                    node.ParentId,
                    node.Name,
                    typeId,
                    valueTypeId,
                    node.ContextId,
                    node.CreatedAt is null ? null : ToUtc(node.CreatedAt.Value),
                    ToValueElement(node.Value)));
            }

            var document = new DocumentDto(
                CurrentFormatVersion,
                snapshot.InstanceId,
                snapshot.State.Name,
                snapshot.CurrentNode,
                new DefinitionDto(snapshot.DefinitionKey, snapshot.DefinitionVersion),
                snapshot.ContextId,
                ToUtc(snapshot.ContextCreatedAt),
                ToUtc(snapshot.GeneratedAt),
                types.Select((type, index) => new TypeDto(index + 1, type.Kind, type.Name, type.Assembly)).ToList(),
                nodes);

            return Result<ReadOnlyMemory<byte>>.Success(JsonSerializer.SerializeToUtf8Bytes(document, Options));
        }
        catch (Exception exception) when (exception is NotSupportedException or ArgumentException or JsonException or FlowSnapshotException)
        {
            const string message = "The flow snapshot contains a value that cannot be written.";
            return Result<ReadOnlyMemory<byte>>.Failure(message, new FlowSnapshotException(message, exception));
        }
    }

    /// <inheritdoc />
    public Result<FlowSnapshot> Read(ReadOnlyMemory<byte> content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;

            var formatVersion = root.GetProperty("formatVersion").GetInt32();
            if (formatVersion != CurrentFormatVersion)
            {
                return Failure($"Unsupported flow snapshot formatVersion {formatVersion}.");
            }

            var state = ParseState(root.GetProperty("state").GetString());
            if (state is null)
            {
                return Failure("The flow snapshot has an unknown state.");
            }

            var types = root.GetProperty("types").EnumerateArray()
                .ToDictionary(
                    type => type.GetProperty("id").GetInt32(),
                    type => new SnapshotType(
                        type.GetProperty("kind").GetString()!,
                        ReadOptionalString(type, "name"),
                        ReadOptionalString(type, "assembly")));

            var nodes = new List<SnapshotNode>();
            foreach (var element in root.GetProperty("nodes").EnumerateArray())
            {
                // parentId refers to a position, so a node whose id is not its position would
                // attach its children to the wrong context.
                var position = nodes.Count + 1;
                var id = element.GetProperty("id").GetInt32();
                if (id != position)
                {
                    return Failure($"The node at position {position} has id {id}. A node id must be its position.");
                }

                var type = types[element.GetProperty("typeId").GetInt32()];
                var valueType = element.TryGetProperty("valueTypeId", out var valueTypeId) && valueTypeId.ValueKind != JsonValueKind.Null
                    ? types[valueTypeId.GetInt32()]
                    : null;

                var value = ReadValue(element, valueType ?? type);
                if (value.IsFailure)
                {
                    return Result<FlowSnapshot>.Failure(value.ErrorMessage!, value.Exception);
                }

                nodes.Add(new SnapshotNode(
                    element.TryGetProperty("parentId", out var parentId) && parentId.ValueKind != JsonValueKind.Null
                        ? parentId.GetInt32()
                        : null,
                    element.GetProperty("name").GetString()!,
                    type,
                    valueType,
                    ReadOptionalGuid(element, "contextId"),
                    ReadOptionalDateTime(element, "createdAt"),
                    value.Value));
            }

            var definition = root.GetProperty("definition");
            return Result<FlowSnapshot>.Success(new FlowSnapshot(
                root.GetProperty("instanceId").GetGuid(),
                state,
                ReadOptionalString(root, "currentNode"),
                definition.GetProperty("key").GetString()!,
                definition.GetProperty("version").GetInt32(),
                root.GetProperty("contextId").GetGuid(),
                root.GetProperty("contextCreatedAt").GetDateTime(),
                root.GetProperty("generatedAt").GetDateTime(),
                nodes));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException
                                              or InvalidOperationException or FormatException or NotSupportedException)
        {
            return Failure("The flow snapshot is not valid.", exception);
        }
    }

    private static int TypeIdOf(SnapshotType type, List<SnapshotType> types, Dictionary<SnapshotType, int> typeIds)
    {
        if (!typeIds.TryGetValue(type, out var id))
        {
            types.Add(type);
            id = types.Count;
            typeIds[type] = id;
        }

        return id;
    }

    private static DateTime ToUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => throw new FlowSnapshotException("A DateTime without a kind cannot be stored. Use UTC or Local."),
        };
    }

    private static JsonElement? ToValueElement(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var stored = value switch
        {
            DateTime dateTime => ToUtc(dateTime),
            nint native => (long)native,
            nuint unsignedNative => (ulong)unsignedNative,
            _ => value,
        };
        return JsonSerializer.SerializeToElement(stored, stored.GetType(), Options);
    }

    private static Result<object?> ReadValue(JsonElement element, SnapshotType declaredType)
    {
        if (declaredType.Kind == "context" || !element.TryGetProperty("value", out var value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return Result<object?>.Success(null);
        }

        if (!declaredType.TryGetClrType(out var clrType) || clrType is null)
        {
            return Result<object?>.Failure(
                $"The type '{declaredType.Name}' cannot be loaded.",
                new FlowSnapshotException($"The type '{declaredType.Name}' cannot be loaded."));
        }

        if (clrType == typeof(nint))
        {
            return Result<object?>.Success((nint)value.GetInt64());
        }

        if (clrType == typeof(nuint))
        {
            return Result<object?>.Success((nuint)value.GetUInt64());
        }

        return Result<object?>.Success(value.Deserialize(clrType, Options));
    }

    private static FlowState? ParseState(string? name)
    {
        return KnownStates.FirstOrDefault(state => state.Name == name);
    }

    private static string? ReadOptionalString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString()
            : null;
    }

    private static Guid? ReadOptionalGuid(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetGuid()
            : null;
    }

    private static DateTime? ReadOptionalDateTime(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetDateTime()
            : null;
    }

    private static Result<FlowSnapshot> Failure(string message, Exception? cause = null)
    {
        return Result<FlowSnapshot>.Failure(message, new FlowSnapshotException(message, cause ?? new Exception(message)));
    }

    private sealed record DocumentDto(
        int FormatVersion,
        Guid InstanceId,
        string State,
        string? CurrentNode,
        DefinitionDto Definition,
        Guid ContextId,
        DateTime ContextCreatedAt,
        DateTime GeneratedAt,
        IReadOnlyList<TypeDto> Types,
        IReadOnlyList<NodeDto> Nodes);

    private sealed record DefinitionDto(string Key, int Version);

    private sealed record TypeDto(
        int Id,
        string Kind,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Assembly);

    private sealed record NodeDto(
        int Id,
        int? ParentId,
        string Name,
        int TypeId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ValueTypeId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ContextId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? CreatedAt,
        JsonElement? Value);
}
