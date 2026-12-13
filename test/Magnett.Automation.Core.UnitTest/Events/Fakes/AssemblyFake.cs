using System;
using System.Reflection;

namespace Magnett.Automation.Core.UnitTest.Events.Fakes;

/// <summary>
/// Assembly whose type list and dynamic flag are set by the test. When <c>failingTypes</c> is
/// true, <see cref="GetTypes"/> throws a <see cref="ReflectionTypeLoadException"/> that carries the
/// loadable types and a null entry for a type that failed, as the runtime does.
/// </summary>
public sealed class AssemblyFake(Type[] types, bool isDynamic, bool failingTypes) : Assembly
{
    public override bool IsDynamic => isDynamic;

    public override Type[] GetTypes()
    {
        if (!failingTypes) return types;

        var loaded = new Type?[types.Length + 1];
        Array.Copy(types, loaded, types.Length);
        throw new ReflectionTypeLoadException(loaded, [new TypeLoadException("Type is being generated.")]);
    }
}
