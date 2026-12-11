using System;
using System.Collections.Generic;

namespace RegistryKit;

/// <summary>
/// Shared id→resource index for the editor-authored content registries
/// (Frame / Module / Kit / Perk). <b>Composed</b> by each registry Node rather than
/// inherited: Godot's source generator does not reliably support generic <c>Node</c>
/// bases, and these registries are scene-wired autoloads where a serialization break
/// would silently empty the registry. Composition keeps every <c>[Export]</c> array,
/// the autoload <c>Instance</c>, and the snake_case GDScript API byte-for-byte intact
/// while centralizing the duplicated dictionary build + lookup logic.
///
/// <b>Superseded for Godot 4.6, verified rather than assumed:</b> this module's own
/// <see cref="IdRegistry{T}"/> IS a generic <c>Node</c> base, and it works — the
/// source generator's actual objection was narrower than "does not reliably
/// support," namely <c>GD0302</c> on an unconstrained type parameter used in an
/// <c>[Export] Array&lt;T&gt;</c> field. Adding <c>[MustBeVariant]</c> to the type
/// parameter resolved it completely. See <c>IdRegistry.cs</c>'s remarks and
/// <c>RegistryKit/README.md</c>'s "Why composition, not inheritance" section for the
/// before/after. This class still composes rather than inherits — that choice is
/// about keeping the dangerous <c>[Export]</c> surface in a thin, replaceable shell,
/// not about the generic-base claim above, which no longer holds unqualified.
///
/// Per the static-first-dispatch policy it offers two lookups: <see cref="Get"/>
/// (logs + returns null — for ids that may legitimately be absent, e.g. from UI or
/// network input) and <see cref="Require"/> (throws — for ids that must exist, where a
/// miss means a typo'd/renamed <c>.tres</c> id and should fail loud, not flow a NIL).
/// </summary>
public sealed class RegistryIndex<T> where T : class
{
    private readonly Dictionary<string, T> _byId = new();
    private readonly string _moduleName;

    public RegistryIndex(string moduleName)
    {
        KitLive.Announce();
        _moduleName = moduleName;
    }

    public int Count => _byId.Count;

    /// <summary>Rebuild the index from the authored entries; skips null + empty-id items.</summary>
    public void Rebuild(IEnumerable<T> items, Func<T, string> idOf)
    {
        _byId.Clear();
        if (items == null) return;
        foreach (var item in items)
        {
            if (item == null) continue;
            var id = idOf(item);
            if (!string.IsNullOrEmpty(id)) _byId[id] = item;
        }
    }

    /// <summary>Register a single item post-hoc (e.g. an inline sub-resource). Returns
    /// false if the item is null/empty-id or the id is already present.</summary>
#nullable enable
    public bool TryRegister(T? item, Func<T, string> idOf)
#nullable restore
    {
        if (item == null) return false;
        var id = idOf(item);
        if (string.IsNullOrEmpty(id) || _byId.ContainsKey(id)) return false;
        _byId[id] = item;
        return true;
    }

    /// <summary>Mod-content registration (MODDING.md §3.3). Enforces the '&lt;modId&gt;:&lt;name&gt;'
    /// namespace and rejects ANY collision with a loud reason — never last-writer-wins.
    /// Returns false + error instead of throwing: a bad mod must not kill the boot.</summary>
#nullable enable
    public bool TryRegisterExternal(T? item, Func<T, string> idOf, string modId, out string error)
#nullable restore
    {
        error = "";
        if (item == null) { error = "null resource"; return false; }
        var id = idOf(item);
        if (string.IsNullOrEmpty(id)) { error = "empty id"; return false; }
        if (!id.StartsWith(modId + ":", StringComparison.Ordinal))
        { error = $"id '{id}' must be namespaced '{modId}:<name>'"; return false; }
        if (_byId.ContainsKey(id)) { error = $"id '{id}' is already registered"; return false; }
        _byId[id] = item;
        return true;
    }

    public bool Contains(string id) => id != null && _byId.ContainsKey(id);

    /// <summary>Lookup; logs an error and returns null on miss. For ids that may legitimately be absent.</summary>
#nullable enable
    public T? Get(string id)
#nullable restore
    {
        if (id != null && _byId.TryGetValue(id, out var v)) return v;
        // A blank id is "the caller has no id yet", not "this id is missing from the registry" —
        // the usual source is a prefab instantiated bare (the boot GPU warm-up does exactly this,
        // producing "GrenadeRegistry: id not found: " on every launch — docs/errors.md E-09).
        // Logging it at Error was pure noise: there is no id to go look for. A NON-empty miss is
        // still a real content/typo bug and stays at Error.
        if (string.IsNullOrEmpty(id))
        {
            Log.Debug(_moduleName, $"{_moduleName}: lookup with empty id — returning null (uninitialised caller)");
            return null;
        }
        Log.Error(_moduleName, $"{_moduleName}: id not found: {id}");
        return null;
    }

    /// <summary>Lookup; <b>throws</b> on miss. Use when a missing id is a programmer/content
    /// error (renamed/typo'd authored id) and a silent null would corrupt downstream logic.</summary>
    public T Require(string id)
    {
        if (id != null && _byId.TryGetValue(id, out var v)) return v;
        throw new KeyNotFoundException($"{_moduleName}: required id '{id}' is not registered");
    }
}
