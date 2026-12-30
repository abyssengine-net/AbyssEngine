# AnimationEventAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plain-data struct as an event a clip can fire: placed on a clip's timeline in its model's Inspector, its fields filled in there, and read by the game's systems as the clip passes it.

```csharp
public sealed class AnimationEventAttribute : Attribute
```

## Remarks

It is described like a component, by the same generator: fields measured rather than written out, flattened with dotted names, and shown as `[Range]`, `[Tooltip]` and `[HideInInspector]` say. It is registered as a component nothing has, so the Inspector edits its fields with a component's widgets; Add Component never lists it.

It is stored by name: a clip's events are written into its model's import settings by the type's full name in a game or a package, its namespace, the types it is in and its own joined by dots (`Abyss.Orbit.Footstep`), which keeps it from a package's of the same name, and fields by theirs, as a scene stores a component; so renaming the struct, or moving it to another namespace, strands the events on clips naming the old one. The struct must be `partial`.

```csharp
[AnimationEvent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Footstep
{
    public Foot Foot;
    [Range(0f, 1f)] public float Volume;
}

foreach (Fired<Footstep> step in context.Events<Footstep>())
{
    Sounds.Play(step.Animator, step.Event.Foot, step.Event.Volume);
}
```

## Properties

### Name

```csharp
public string? Name { get; set; }
```

The name a clip's events name it by; defaults to the type's full name in a game or a package.
