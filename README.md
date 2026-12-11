# RegistryKit (Godot C# addon)

The content-registry **pattern** used across sundering's editor-authored
registries (Frame / Module / Kit / Perk): an id → resource index plus the
scene-wiring convention that fills it. This module ships more documentation
than usual because most of its value is the convention, not the code —
`RegistryIndex<T>` alone is a small, nearly mechanical class.

## Files

| File | Role |
|------|------|
| `RegistryIndex.cs` | `RegistryIndex<T> where T : class` — the id→item dictionary and its lookup discipline. Composed, not inherited from. |
| `IdRegistry.cs` | `IdRegistry<[MustBeVariant] T> : Node where T : Resource` — the abstract autoload base that teaches the wiring convention. |
| `Log.cs` | Minimal `GD.Print`/`PushWarning`/`PushError` shim, tagged `[RegistryKit]`. |
| `KitLive.cs` | Prints the `[RegistryKit] live` marker once per process. |

## Install

```bash
git submodule add git@repo.billbert.co:artifactory/RegistryKit.git addons/RegistryKit
```

Submodule only: do not copy or edit the kit's files. If you already committed the
folder inline, `git rm -r --cached addons/RegistryKit` first; `git submodule add`
refuses a path that is already in the index.

## Wiring

Subclass `IdRegistry<T>` for each content type, author a `.tscn` for it with the
`.tres` files in its `Items` array (see the wiring convention above), and
register that scene as an autoload:

```ini
[autoload]
WeaponRegistry="*res://weapon_registry.tscn"
```

```csharp
using Godot;
using RegistryKit;

[GlobalClass]
public partial class Weapon : Resource
{
    [Export] public string Id { get; set; } = "";
}

public partial class WeaponRegistry : IdRegistry<Weapon>
{
    // The registry's _Ready prints "[RegistryKit] live" once, then indexes Items.
    protected override string IdOf(Weapon item) => item.Id;
}
```

Look content up by id from anywhere with
`GetNode<WeaponRegistry>("/root/WeaponRegistry").Require("rifle")`.

Running the game prints `[RegistryKit] live` once, when the first registry
becomes ready or the first `RegistryIndex` is created.

## The two-lookup discipline

`RegistryIndex<T>` deliberately exposes two different lookups instead of one:

- **`Get(id)`** — logs and returns `null` on a miss. Use this for ids that
  may legitimately be absent: user input, network payloads, a prefab
  instantiated bare before it has been assigned an id yet. A *blank* id logs
  at `Debug` (there is nothing to go look for — that's not a content bug); a
  non-empty miss logs at `Error` (a real, actionable typo'd/renamed id).
- **`Require(id)`** — throws `KeyNotFoundException` on a miss. Use this
  where a missing id means a programmer/content error and a silent `null`
  would corrupt downstream logic instead of failing at the point of the
  mistake.

Picking the wrong one either produces noisy false-positive errors for
legitimately-absent lookups, or lets a typo'd content id flow silently into
game logic as `null`. The two-lookup split exists so the caller states which
case it's in, rather than every call site guessing.

## The wiring convention

A registry is: a `Resource` subclass to hold authored content, a
`RegistryIndex<T>` to index it, and an `IdRegistry<T>` subclass to own the
index as a scene-wired autoload. Concretely:

```csharp
// 1. The authored content type.
[GlobalClass]
public partial class DemoItem : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
}

// 2. Subclass IdRegistry<T>, supply IdOf. Nothing else required.
using RegistryKit;

public partial class DemoItemRegistry : IdRegistry<DemoItem>
{
    protected override string IdOf(DemoItem item) => item.Id;
}
```

Then author a `.tscn` for the registry — **not a bare script autoload** —
because the `[Export] Items` array is meant to be populated in the editor,
by dragging `.tres` resources into the Inspector, the same way sundering's
Frame/Module/Kit/Perk registries are authored:

```ini
[gd_scene load_steps=4 format=3]

[ext_resource type="Script" path="res://DemoItemRegistry.cs" id="1_registry"]
[ext_resource type="Resource" path="res://items/demo_alpha.tres" id="2_alpha"]
[ext_resource type="Resource" path="res://items/demo_beta.tres" id="3_beta"]

[node name="DemoItemRegistry" type="Node"]
script = ExtResource("1_registry")
Items = Array[Resource]([ExtResource("2_alpha"), ExtResource("3_beta")])
```

Register the *scene*, not the script, as the autoload:

```ini
[autoload]
DemoItemRegistry="*res://demo_item_registry.tscn"
```

At runtime, `IdRegistry<T>._Ready()` builds the index from `Items`
automatically. Query it exactly like `RegistryIndex<T>`:

```csharp
var registry = GetNode<DemoItemRegistry>("/root/DemoItemRegistry");
registry.Get("demo_alpha");      // null-safe, logs on a real miss
registry.Require("demo_alpha");  // throws on a real miss
```

If `Items` is mutated at runtime (e.g. mod content appended post-boot), call
`Rebuild()` to re-index.

`RegistryKit.demo/` is a full worked example: `DemoItem.cs` (the content
type), `DemoItemRegistry.cs` (the subclass), `items/demo_alpha.tres` +
`items/demo_beta.tres` (authored content), and `demo_item_registry.tscn`
(the autoload scene wiring the two together).

### The `node_paths` caveat

`[Export]` arrays of `Resource` subtypes serialize fine, as demonstrated
above. But if a registry entry ever needs to reference a **scene-tree
node** rather than a `Resource` (e.g. a registry of spawn points), do not
`[Export]` a `NodePath` field expecting Godot to resolve it against the
registry's own scene — a `NodePath` only resolves relative to the node that
holds it, and an autoload's tree position is not the content-authoring
scene's tree position. `[Export(PropertyHint.NodePathValidTypes, "...")]`
paths of this kind are a known trap in the pattern this module generalizes;
sundering's registries avoid it entirely by only ever registering
`Resource` content, never live nodes. Keep to that discipline: if you need
to reference nodes, resolve them at the call site (`GetNode` from wherever
the lookup actually happens), not inside authored registry content.

## Why composition, not inheritance, for the index

`RegistryIndex<T>` is a plain `class`, composed by `IdRegistry<T>` as a
private field — it does not itself derive from `Node`. This mirrors
sundering's own registries, whose header comment states the reason
plainly: Godot's C# source generator does not reliably support generic
`Node` bases, and these registries are scene-wired autoloads where a
serialization break would silently empty the registry rather than fail
loudly. Composition keeps the actually-dangerous part (the `[Export]`
surface) in a thin, replaceable shell, and keeps the index itself a small,
engine-agnostic-shaped class (`using System` / `System.Collections.Generic`
only — see the "Godot dependency" note below for why it isn't *fully*
engine-free in this module).

**`IdRegistry<T> : Node` — the autoload base — genuinely is a generic
`Node` base, which is exactly the construct sundering's own note warns
against.** This was tested directly, not assumed:

- Tried first exactly as drafted: `public abstract partial class
  IdRegistry<T> : Node where T : Resource` with `[Export]
  Godot.Collections.Array<T> Items`. **This failed to build** —
  `error GD0302: The generic type parameter 'T' must be annotated with the
  '[MustBeVariant]' attribute`. Godot's source generator refuses to emit
  `[Export]` marshalling code for an unconstrained generic type parameter
  used in a `Godot.Collections.Array<T>` export, even though `T : Resource`
  already guarantees a Variant-compatible type.
- Adding `[MustBeVariant]` to the type parameter —
  `IdRegistry<[MustBeVariant] T> : Node where T : Resource` — **fixed it
  completely.** `dotnet build -t:Rebuild` is clean (0 warnings, 0 errors),
  the `[Export] Items` array surfaces and is populated in the editor/`.tscn`
  exactly as authored, the `DemoItemRegistry` autoload instantiates, its
  `_Ready()` indexes `Items` correctly, and the export-release pack includes
  the compiled `.tres` content.

**Conclusion: a generic `Node` base works in Godot 4.6's C# source
generator, but only with `[MustBeVariant]` on the type parameter — an
attribute sundering's own registries never needed because they don't use a
generic base at all (they compose).** If you hit `GD0302` porting this
pattern elsewhere, this is the fix, not a sign to abandon the generic base.
This module ships the generic-base shape (`IdRegistry<T>`) rather than
falling back to per-type duplication or a README-only pattern, because the
fix was a one-line attribute, not a structural rework — the risk flagged in
the task brief did not materialize once `[MustBeVariant]` was applied.

### The Godot dependency this module has that `RegistryIndex.cs` alone doesn't need to

sundering's `RegistryIndex.cs` calls its host's global `DebugLogger` facade
(`DebugLogger.Debug` / `DebugLogger.Error`) from inside `Get()` — a coupling
to a host autoload that resolves without a `using` (global namespace), not
disclosed by a `using Godot` grep. This module routes those two calls
through its own `Log` shim (`Log.cs`, matching every other module in this
library) instead of leaving them uncoupled or making them injectable. That
was a deliberate choice, not the only option:

- **Chosen: `Log` shim (`GD.Print`/`PushError`).** Every module in this
  library that logs already depends on `Godot` for exactly this reason
  (`PoolKit`, etc.) — `RegistryIndex.cs` was the *only* file in the
  original catalog claimed to have zero Godot coupling, and that claim was
  already false before this change (it referenced `DebugLogger`, a host
  type). Taking on `using Godot` for `GD.Print`/`PushError` is consistent
  with the rest of the library and keeps the API identical to sundering's
  original (`Get`/`Require` behave the same from a caller's perspective).
  Losing "the index is provably engine-free" is a real cost, acknowledged
  below.
- **Not chosen: an injectable `Action<string>` sink.** Would keep
  `RegistryIndex.cs` engine-free (testable with plain xUnit, no Godot
  runtime needed) at the cost of a slightly more awkward constructor
  (`RegistryIndex(string moduleName, Action<string>? onDebug = null,
  Action<string>? onError = null)`) and every registry needing to either
  accept the default no-op or wire logging itself. Given `IdRegistry<T>`
  (the autoload half of this module) is unavoidably Godot-dependent
  already — it derives from `Node` — the marginal benefit of keeping just
  the index half engine-free was judged not worth the API awkwardness for
  a first cut. If a future user of this module wants standalone-.NET
  testability for `RegistryIndex<T>` in isolation, switching `Log.Debug`/
  `Log.Error` calls to an injectable sink is a small, backward-compatible
  follow-up (add optional constructor parameters, default to `Log`).

## Collision policy

- **`TryRegister(item, idOf)`** refuses collisions — if the id is already
  present, the original registration is kept and the call returns `false`.
  Never last-writer-wins.
- **`TryRegisterExternal(item, idOf, modId, out error)`** is for mod
  content (mirrors sundering's `MODDING.md §3.3`). **The caller supplies an
  already-namespaced id** (e.g. `"coolmod:axe"`) — this method does **not**
  prepend the `modId:` prefix for you. It validates two things and rejects
  loudly, with `error` set, on either failure — never silently:
  1. the id must already start with `"<modId>:"` (error: `"id '...' must be
     namespaced '<modId>:<name>'"`), and
  2. the (namespaced) id must not already be registered (error: `"id '...'
     is already registered"`).

  This was verified directly against the implementation, not assumed from
  the catalog description: a task-brief draft assertion that called
  `TryRegisterExternal(item_with_id: "axe", ..., modId: "coolmod")`
  expecting success is actually **rejected** by this method — `"axe"` does
  not start with `"coolmod:"`. The demo's harness (`DemoHarness.cs`) asserts
  on the real shape: a bare id is rejected with the namespace error, a
  properly-namespaced `"coolmod:axe"` id is accepted and later collides
  loudly (not silently) on re-registration.

## Porting caveats

This module ships **a pattern plus a base class, not a drop-in system.**
`RegistryIndex<T>` and `IdRegistry<T>` are infrastructure; every *concrete*
registry — the content `Resource` type, the registry subclass, the
authored `.tres` files, and the `.tscn` autoload wiring — is game content
and stays in the consuming project. There is nothing to "install and use
immediately" beyond copying this folder in and writing your own
`DemoItem`/`DemoItemRegistry`-shaped equivalents, the same way
`RegistryKit.demo/` does.
