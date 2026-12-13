# ProcessLocalAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a number that means something only in the running copy of the game that made it: an id the engine or a native library hands out while the game runs, such as an entity's ([`EntityRef`](abyss.core.entityref.md)) or a mesh's ([`MeshId`](abyss.core.meshid.md)). The same number names nothing, or something else, in another copy: a server's or another player's, or the same game run again.

```csharp
public sealed class ProcessLocalAttribute : Attribute
```

## Remarks

Put it on a struct that wraps such a number, or on a component's field that holds one as a plain number. The field is hinted so ([`FieldHint.ProcessLocal`](abyss.core.fieldhint.md#processlocal)). A network copies bytes, and names an [`EntityRef`](abyss.core.entityref.md)'s entity as each copy of the game knows it; the build warns of any other such number in a message, a replicated component or an input (ABYSS075, ABYSS076, ABYSS077), which the other side would read as something else. It costs nothing while the game runs: the build reads it, and the hint is one flag a component's type keeps.

## Example

```csharp
[ProcessLocal]
public struct BodyHandle { public ulong Value; }   // a physics library's number for a body

[AbyssComponent]
public partial struct Ragdoll
{
    public float Mass;                   // the same on every machine
    public BodyHandle Body;              // this copy's number for its body
    [ProcessLocal] public ulong Ground;  // an entity's number, kept as a plain number
}
```
