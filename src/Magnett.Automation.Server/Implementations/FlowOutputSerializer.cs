using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Runtimes.Models;
using Magnett.Automation.Server.Exceptions;

namespace Magnett.Automation.Server.Implementations;

/// <summary>
/// Writes and reads the clear output payload of an instance record. The payload is not encrypted or
/// authenticated, so it never chooses which type is created: a value is one of a fixed list of simple
/// types or an enumeration.
/// </summary>
internal static class FlowOutputSerializer
{
    private const int CurrentFormatVersion = 1;
    private const string EnumTypeName = "enum";
    private const string UnreadableMessage = "The stored flow output is not valid.";

    // Characters that make Assembly.GetType build a generic, array, pointer or reference type, or that
    // carry an assembly name inside the type name.
    private static readonly char[] TypeSyntaxCharacters = ['`', '[', ']', '*', '&', ',', '\\'];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly Dictionary<string, Type> SimpleTypes = new()
    {
        ["string"] = typeof(string),
        ["char"] = typeof(char),
        ["bool"] = typeof(bool),
        ["byte"] = typeof(byte),
        ["sbyte"] = typeof(sbyte),
        ["short"] = typeof(short),
        ["ushort"] = typeof(ushort),
        ["int"] = typeof(int),
        ["uint"] = typeof(uint),
        ["long"] = typeof(long),
        ["ulong"] = typeof(ulong),
        ["nint"] = typeof(nint),
        ["nuint"] = typeof(nuint),
        ["float"] = typeof(float),
        ["double"] = typeof(double),
        ["decimal"] = typeof(decimal),
        ["Guid"] = typeof(Guid),
        ["DateTime"] = typeof(DateTime),
        ["DateTimeOffset"] = typeof(DateTimeOffset),
        ["TimeSpan"] = typeof(TimeSpan),
        ["DateOnly"] = typeof(DateOnly),
        ["TimeOnly"] = typeof(TimeOnly),
    };

    private static readonly Dictionary<Type, string> SimpleTypeNames =
        SimpleTypes.ToDictionary(pair => pair.Value, pair => pair.Key);

    /// <summary>
    /// Writes the values in their order. A value that cannot be stored and read back unchanged is left out.
    /// </summary>
    /// <param name="values">Values by dotted path.</param>
    /// <returns>The payload, or null when it would hold no value, and the dotted paths that were left out.</returns>
    public static (byte[]? Payload, IReadOnlyList<string> Unsupported) Write(IReadOnlyDictionary<string, object?> values)
    {
        var entries = new List<EntryDto>();
        var unsupported = new List<string>();

        foreach (var (path, value) in values)
        {
            if (TryCreateEntry(path, value, out var entry))
            {
                entries.Add(entry);
            }
            else
            {
                unsupported.Add(path);
            }
        }

        var payload = entries.Count == 0
            ? null
            : JsonSerializer.SerializeToUtf8Bytes(new DocumentDto(CurrentFormatVersion, entries), Options);
        return (payload, unsupported);
    }

    /// <summary>
    /// Reads a payload. Its omitted paths are empty, because they are not stored.
    /// </summary>
    /// <param name="payload">Payload to read.</param>
    /// <returns>The output, or a failure with a <see cref="FlowSnapshotException"/>.</returns>
    public static Result<FlowOutput> Read(byte[] payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.GetProperty("formatVersion").GetInt32() != CurrentFormatVersion)
            {
                throw new FlowSnapshotException("The stored flow output has an unsupported format version.");
            }

            var values = new Dictionary<string, object?>();
            foreach (var element in root.GetProperty("values").EnumerateArray())
            {
                var entry = element.Deserialize<EntryDto>(Options) ?? throw new FlowSnapshotException(UnreadableMessage);
                values.Add(entry.Key, ReadValue(entry));
            }

            return Result<FlowOutput>.Success(new FlowOutput(values, []));
        }
        catch (FlowSnapshotException exception)
        {
            return Result<FlowOutput>.Failure(exception.Message, exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The payload is untrusted: a bad value or type name alone can raise many unrelated exception types.
            return Result<FlowOutput>.Failure(UnreadableMessage, new FlowSnapshotException(UnreadableMessage, exception));
        }
    }

    private static bool TryCreateEntry(string path, object? value, out EntryDto entry)
    {
        entry = new EntryDto(path, null, null, null, null);
        if (value is null)
        {
            return true;
        }

        var type = value.GetType();
        if (!type.IsEnum && !SimpleTypeNames.ContainsKey(type))
        {
            return false;
        }

        // Same rule as the snapshot: a local time is stored in UTC, and a time without a kind is ambiguous.
        if (value is DateTime dateTime)
        {
            if (dateTime.Kind == DateTimeKind.Unspecified)
            {
                return false;
            }

            value = dateTime.ToUniversalTime();
        }

        try
        {
            entry = type.IsEnum
                ? new EntryDto(path, EnumTypeName, type.FullName, type.Assembly.GetName().Name, ToElement(value.ToString()))
                : new EntryDto(path, SimpleTypeNames[type], null, null, ToElement(ToJsonValue(value)));

            // One value that cannot be read back (for example an enumeration whose assembly
            // shares its name with another loaded one) would make the whole payload unreadable.
            return value.Equals(ReadValue(entry));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static object ToJsonValue(object value)
    {
        return value switch
        {
            nint native => (long)native,
            nuint native => (ulong)native,
            _ => value,
        };
    }

    private static JsonElement ToElement(object? value) => JsonSerializer.SerializeToElement(value, Options);

    private static object? ReadValue(EntryDto entry)
    {
        if (entry.Type is null && entry.Value is null)
        {
            return null;
        }

        if (entry.Type is null || entry.Value is not { } value)
        {
            throw new FlowSnapshotException($"The stored flow output has an incomplete value at '{entry.Key}'.");
        }

        if (entry.Type == EnumTypeName)
        {
            return Enum.Parse(ResolveEnum(entry), value.ToString());
        }

        if (!SimpleTypes.TryGetValue(entry.Type, out var type))
        {
            throw new FlowSnapshotException($"The stored flow output has a type that is not supported at '{entry.Key}'.");
        }

        if (type == typeof(nint))
        {
            return checked((nint)value.GetInt64());
        }

        if (type == typeof(nuint))
        {
            return checked((nuint)value.GetUInt64());
        }

        return value.Deserialize(type, Options);
    }

    /// <summary>
    /// Finds an enumeration by name. It is the only type that the payload can name, and nothing is created
    /// before the type is known to be an enumeration. Only loaded assemblies are searched: loading one runs
    /// its module initializer, so the payload must not choose what is loaded.
    /// </summary>
    private static Type ResolveEnum(EntryDto entry)
    {
        return entry is { EnumType: { } typeName, Assembly: { } assemblyName }
            && typeName.IndexOfAny(TypeSyntaxCharacters) < 0
            && !assemblyName.Contains(',')
            && FindInLoadedAssemblies(typeName, assemblyName) is { IsEnum: true } type
            ? type
            : throw new FlowSnapshotException(
                $"The stored flow output does not name an enumeration of a loaded assembly at '{entry.Key}'.");
    }

    private static Type? FindInLoadedAssemblies(string typeName, string assemblyName)
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == assemblyName)
            ?.GetType(typeName, throwOnError: false, ignoreCase: false);
    }

    private sealed record DocumentDto(int FormatVersion, IReadOnlyList<EntryDto> Values);

    private sealed record EntryDto(
        string Key,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Type,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EnumType,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Assembly,
        JsonElement? Value);
}
