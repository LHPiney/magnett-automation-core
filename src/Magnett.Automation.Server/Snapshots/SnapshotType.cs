using System;
using System.Collections.Generic;

namespace Magnett.Automation.Server.Snapshots;

/// <summary>
/// Type of a snapshot field or value. A simple type is named by its C# keyword or
/// framework name. A complex type is named by its full name and assembly. A context
/// type marks a node that holds fields.
/// </summary>
/// <param name="Kind">Kind of type: <c>simple</c>, <c>complex</c> or <c>context</c>.</param>
/// <param name="Name">Name of the type, or null for a context.</param>
/// <param name="Assembly">Assembly name of a complex type, or null.</param>
public record SnapshotType(string Kind, string? Name, string? Assembly)
{
    private const string SimpleKind = "simple";
    private const string ComplexKind = "complex";
    private const string ContextKind = "context";

    private static readonly Dictionary<Type, string> SimpleNames = new()
    {
        [typeof(string)] = "string",
        [typeof(decimal)] = "decimal",
        [typeof(Guid)] = "Guid",
        [typeof(DateTime)] = "DateTime",
        [typeof(DateTimeOffset)] = "DateTimeOffset",
        [typeof(TimeSpan)] = "TimeSpan",
        [typeof(Uri)] = "Uri",
        [typeof(char)] = "char",
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(sbyte)] = "sbyte",
        [typeof(short)] = "short",
        [typeof(ushort)] = "ushort",
        [typeof(int)] = "int",
        [typeof(uint)] = "uint",
        [typeof(long)] = "long",
        [typeof(ulong)] = "ulong",
        [typeof(nint)] = "nint",
        [typeof(nuint)] = "nuint",
        [typeof(float)] = "float",
        [typeof(double)] = "double",
    };

    /// <summary>
    /// Type of a context node.
    /// </summary>
    /// <returns>The context type.</returns>
    public static SnapshotType Context() => new(ContextKind, null, null);

    /// <summary>
    /// Type that describes a CLR type. Simple types use their name, and a nullable value
    /// type keeps its declared name with <c>?</c>. Other types are complex.
    /// </summary>
    /// <param name="type">CLR type to describe.</param>
    /// <returns>The snapshot type.</returns>
    public static SnapshotType ForValue(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null && SimpleNames.ContainsKey(underlying))
        {
            return new(SimpleKind, SimpleNames[underlying] + "?", null);
        }

        if (SimpleNames.TryGetValue(type, out var simpleName))
        {
            return new(SimpleKind, simpleName, null);
        }

        return new(ComplexKind, type.FullName, type.Assembly.GetName().Name);
    }

    /// <summary>
    /// Resolves the CLR type of this snapshot type.
    /// </summary>
    /// <param name="clrType">The resolved type, or null when it cannot be loaded.</param>
    /// <returns>True when the type was resolved.</returns>
    public bool TryGetClrType(out Type? clrType)
    {
        clrType = null;

        if (Kind == SimpleKind && Name is not null)
        {
            var nullable = Name.EndsWith('?');
            var baseName = nullable ? Name[..^1] : Name;
            foreach (var pair in SimpleNames)
            {
                if (pair.Value == baseName)
                {
                    clrType = nullable ? typeof(Nullable<>).MakeGenericType(pair.Key) : pair.Key;
                    return true;
                }
            }

            return false;
        }

        if (Kind == ComplexKind && Name is not null && Assembly is not null)
        {
            clrType = Type.GetType($"{Name}, {Assembly}");
            return clrType is not null;
        }

        return false;
    }
}
