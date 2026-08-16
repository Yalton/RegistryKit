using Godot;
using System.Collections.Generic;

namespace RegistryKit;

/// <summary>
/// Base for a content-registry autoload. Subclass it, override <see cref="IdOf"/>,
/// and wire an [Export] array of authored resources in the subclass's .tscn.
/// </summary>
/// <remarks>
/// This class OWNS a <see cref="RegistryIndex{T}"/> rather than deriving from it —
/// composition for the lookup/collision logic, even though this class itself is a
/// generic Node base. That split matters because a generic Node base is exactly what
/// sundering's own registries deliberately avoided, on the theory that Godot's C#
/// source generator does not reliably support one. Verified directly here: it DOES
/// work, but only once the type parameter carries <c>[MustBeVariant]</c> — see the
/// declaration below and RegistryKit/README.md's "Why composition, not inheritance"
/// section for what failed without it and what fixed it.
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
