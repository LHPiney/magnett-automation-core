using System.Linq;
using System.Threading;
using Magnett.Automation.Core.Contexts.Events;
using Magnett.Automation.Core.Events;
using Magnett.Automation.Core.Events.Implementations;
using Microsoft.Extensions.Logging;

namespace Magnett.Automation.Core.Contexts;

/// <summary>
///  Represents a context that can store and retrieve values of heterogeneous types.
///  The data is stored in an <seealso cref="IContextVault"/> IContextVault.
///  If not provided, new <seealso cref="ContextVault"/> will be created as the default implementation.
///  If no event bus is provided, the context will not be able to publish events.
///  Otherwise, it will use the provided event bus.
///
/// <param name="contextVault">Implementation of data vault store</param>
/// <param name="eventBus">Eventbus to publish context's events</param>
/// </summary>
public class Context : EventEmitterEntity
{
    public Guid Id { get; }
    public DateTime CreatedAt { get; }

    private readonly IContextVault _contextVault;
    private readonly object _syncRoot = new();

    public IEventReader? EventStream => EventBus?.EventReader;

    private Context(IContextVault contextVault, IEventBus? eventBus) 
        : base(eventBus)
    {
        _contextVault = contextVault ?? throw new ArgumentNullException(nameof(contextVault));

        Id = Guid.NewGuid();
        CreatedAt = DateTime.UtcNow;
    }

    private Context(IContextVault contextVault, Guid id, DateTime createdAt, IEventBus? eventBus) 
        : base(eventBus)
    {
        _contextVault = contextVault ?? throw new ArgumentNullException(nameof(contextVault));

        Id = id;
        CreatedAt = createdAt;
    }
    
    /// <summary>
    /// Read-only view of this context and its fields. A subcontext is a nested
    /// <see cref="ContextView"/>. A context that is already on the current path is
    /// returned with no fields, so a cyclic context cannot recurse forever. The builder
    /// reports the cycle as an error.
    /// </summary>
    /// <summary>
    /// Rebuilds a context from its stored id, creation time and fields. A nested
    /// <see cref="ContextView"/> value is rebuilt as a nested <see cref="Context"/>.
    /// </summary>
    /// <param name="id">Identifier of the context.</param>
    /// <param name="createdAt">Creation time of the context.</param>
    /// <param name="fields">Fields to restore, with their declared value types.</param>
    /// <param name="eventBus">Event bus for the restored context, or null.</param>
    /// <returns>The restored context.</returns>
    public static Context Restore(
        Guid id,
        DateTime createdAt,
        IEnumerable<ContextFieldView> fields,
        IEventBus? eventBus = null)
    {
        ArgumentNullException.ThrowIfNull(fields);

        var vault = ContextVault.Create();
        foreach (var field in fields)
        {
            vault.Set(CreateFieldKey(field.ValueType, field.Name), ToStoredValue(field.Value, eventBus));
        }

        return new Context(vault, id, createdAt, eventBus);
    }

    private static object? ToStoredValue(object? value, IEventBus? eventBus)
    {
        return value is ContextView view
            ? Restore(view.Id, view.CreatedAt, view.Fields, eventBus)
            : value;
    }

    private static CommonNamedKey CreateFieldKey(Type valueType, string name)
    {
        var withName = typeof(ContextField<>)
            .MakeGenericType(valueType)
            .GetMethod("WithName", new[] { typeof(string) });

        return (CommonNamedKey)withName!.Invoke(null, new object[] { name })!;
    }

    public ContextView Root => BuildView(new HashSet<Guid>());

    private ContextView BuildView(HashSet<Guid> path)
    {
        lock (_syncRoot)
        {
            if (!path.Add(Id))
            {
                return new ContextView(Id, CreatedAt, Array.Empty<ContextFieldView>());
            }

            var fields = _contextVault.GetKeys()
                .Select(key =>
                {
                    var value = _contextVault.Get(key);
                    var viewValue = value is Context child ? child.BuildView(path) : value;
                    return new ContextFieldView(key.Name, ValueTypeOf(key), viewValue, key.Scope);
                })
                .ToList();

            path.Remove(Id);
            return new ContextView(Id, CreatedAt, fields);
        }
    }

    private static Type ValueTypeOf(CommonNamedKey key)
    {
        return key.GetType().IsGenericType ? key.GetType().GetGenericArguments()[0] : typeof(object);
    }

    public async Task<Context> StoreAsync<TValue>(
        ContextField<TValue> field, 
        TValue value, 
        CancellationToken cancellationToken = default)
    {
        TValue? previousValue;
        bool shouldEmitEvent = false;

        lock (_syncRoot)
        {
            previousValue = Value(field);
            _contextVault.Set(field, value);

            shouldEmitEvent = !(previousValue is null && value is null) &&
                              !(previousValue is not null && previousValue.Equals(value));
        }

        if (shouldEmitEvent)
        {
            await EmitEventAsync(
                OnChangeFieldValueEvent.Create(field.Name, typeof(TValue), value, previousValue),
                cancellationToken);
        }

        return this;
    }

    public TValue? Value<TValue>(ContextField<TValue> field)
    {
        if (!_contextVault.HasItem(field)) return default(TValue);;

        return (TValue?) _contextVault.Get(field);
    }

    public bool TryGetValue<TValue>(ContextField<TValue> field, out TValue value)
    {
        lock (_syncRoot)
        {
            if (_contextVault.HasItem(field))
            {
                value = (TValue)_contextVault.Get(field)!;
                return true;
            }

            value = default!;
            return false;
        }
    }

    /// <summary>
    /// Creates a new Context instance with the provided context vault and optional event bus.
    /// </summary>
    /// <param name="contextVault">The context vault to use for data storage.</param>
    /// <param name="eventBus">Optional event bus for context change events.</param>
    /// <returns>A new Context instance.</returns>
    public static Context Create(IContextVault contextVault, IEventBus? eventBus = null)
    {
        return new Context(contextVault, eventBus);
    }
        
    /// <summary>
    /// Creates a new Context instance with a default context vault and optional event bus.
    /// </summary>
    /// <param name="eventBus">Optional event bus for context change events.</param>
    /// <returns>A new Context instance.</returns>
    public static Context Create(IEventBus? eventBus = null)
    {
        return new Context(ContextVault.Create(), eventBus);
    }

}