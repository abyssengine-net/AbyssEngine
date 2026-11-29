# SerializeAllFieldsAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Makes a scene write every field of this component, even fields that hold what a load would give them anyway.

```csharp
public sealed class SerializeAllFieldsAttribute : Attribute
```

## Remarks

A scene normally omits a field that holds its load-time default, so a file records only what someone chose. The cost is that such a field follows the default: change what a new one starts as in a later build and every scene that omitted it changes too. A written field keeps its value.

So a component whose values must not move when its author changes a default (balance data, a level's tuning) says so here, and every field is written wherever it is saved, as is the component itself where another component would add it back. A whole project does the same for every component with `<AbyssForceSerializeAllFields>` in its project file; see [`SceneWriting.ForceSerializeAllFields`](abyss.core.scenes.scenewriting.md#forceserializeallfields). A Rust component says it with `#[reflect(SerializeAllFields)]`.

What a file cannot hold is still omitted: what Bevy computes, and what the engine cannot describe. A prefab instance still writes only its differences from the prefab.

```csharp
[AbyssComponent]
[SerializeAllFields]
public partial struct Balance
{
    public float Damage;
    public float Cooldown;
}
```
