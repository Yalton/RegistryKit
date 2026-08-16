using Godot;
using System.Collections.Generic;

namespace RegistryKit;

/// <summary>
/// Base for a content-registry autoload. Subclass it, override <see cref="IdOf"/>,
/// and wire an [Export] array of authored resources in the subclass's .tscn.
/// </summary>
/// <remarks>
/// Composition over inheritance for the index itself is deliberate: Godot's C#
/// source generator does not reliably support generic Node bases, and a
/// serialization break there would silently empty a registry rather than fail
/// loudly. This class is a non-generic-facing Node that OWNS a
/// RegistryIndex&lt;T&gt; rather than being one.
/// </remarks>
public abstract partial class IdRegistry<[MustBeVariant] T> : Node where T : Resource
{
    [Export] public Godot.Collections.Array<T> Items { get; set; } = new();

    private RegistryIndex<T> _index = null!;

    /// <summary>How to read an item's id. The one thing a subclass must supply.</summary>
    protected abstract string IdOf(T item);

    public int Count => _index.Count;
    public bool Contains(string id) => _index.Contains(id);

#nullable enable
    public T? Get(string id) => _index.Get(id);
#nullable restore

    public T Require(string id) => _index.Require(id);

    public override void _Ready()
    {
        _index = new RegistryIndex<T>(GetType().Name);
        Rebuild();
    }

    /// <summary>Re-indexes from <see cref="Items"/>. Call after mutating it at runtime.</summary>
    public void Rebuild()
    {
        var list = new List<T>();
        foreach (T item in Items) if (item != null) list.Add(item);
        _index.Rebuild(list, IdOf);
    }
}
