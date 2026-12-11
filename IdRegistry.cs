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

    private readonly RegistryIndex<T> _index;

    /// <summary>
    /// Built here, not in <see cref="_Ready"/>, so <c>_index</c> is never null: an
    /// autoload registered earlier in <c>[autoload]</c> order that queries this
    /// registry from its own <c>_Ready()</c> gets a defined empty-registry answer
    /// (<see cref="Count"/> is 0, <see cref="Get"/> returns null) instead of a
    /// <see cref="System.NullReferenceException"/>.
    /// <c>GetType().Name</c> can't live in a field initializer — the compiler
    /// rejects any instance-member access there with CS0236, since a field
    /// initializer runs before <c>this</c> is considered usable — so it is read
    /// here instead. That's safe this early: <c>GetType()</c> is non-virtual and
    /// always resolves to the exact runtime (subclass) type from the moment the
    /// object is allocated, regardless of how far construction has progressed.
    /// </summary>
    protected IdRegistry()
    {
        _index = new RegistryIndex<T>(GetType().Name);
    }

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
        KitLive.Announce();
        Rebuild();
    }

    /// <summary>
    /// Re-indexes from <see cref="Items"/>. Call after mutating it at runtime.
    /// Safe to call before <see cref="_Ready"/> — <c>_index</c> exists from
    /// construction and <c>Items</c> defaults to an empty (never-null) array, so an
    /// early call just produces a (logged) empty registry rather than throwing.
    /// </summary>
    public void Rebuild()
    {
        var list = new List<T>();
        foreach (T item in Items) if (item != null) list.Add(item);
        _index.Rebuild(list, IdOf);

        // The catalog's stated reason for avoiding a generic Node base was fear of a
        // serialization break silently emptying a registry. This is the diagnostic
        // that surfaces exactly that failure in a real game (not just this demo's
        // harness assertions). Zero items is almost always a broken/forgotten .tscn
        // wiring, not an intentional steady state, so it logs at Warning rather than
        // Info — loud enough to notice, not so loud it looks like a crash.
        var name = GetType().Name;
        if (_index.Count == 0)
            Log.Warning(name, $"{name}: indexed 0 items from Items — check the .tscn's exported array wiring");
        else
            Log.Info(name, $"{name}: indexed {_index.Count} item(s)");
    }
}
