# FormerlySerializedAsAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Gives a field's former name, so values saved under that name are found again: a field can be renamed without losing its saved value.

```csharp
public sealed class FormerlySerializedAsAttribute : Attribute
```

## Remarks

It is read in two places: when a game's scripts are rebuilt with the editor open, a value moves from the old field to the renamed one instead of being dropped; and when a scene or prefab written before the rename is opened, the value stored under the old name goes into the renamed field. A scene saved afterward writes the new name, so the attribute can be removed once every file naming the old one has been saved again.

A name still in use wins: a field the component still has keeps its own value, and only a name the component no longer has is looked up among former names. So a field later given the old name back is its own field, and a file saved after the rename reads the same however often it is opened.

It can be repeated, for a field renamed more than once. On a field holding a struct it renames everything inside (`Velocity.X` is found as `Linear.X`). The name is the field's own, not a path: on a field inside a struct, it is that field's former name there.

On a component's struct it gives the component's former name, since scenes name components by name. It is read in the same two places: a rebuild moves the values of the component with the old name onto this one, and a scene or prefab naming the old one reads it into this one, but only once nothing has that name and only if no other component also claims it. The name is the component's as a scene stored it: its type name, or the [`AbyssComponentAttribute.Name`](abyss.core.abysscomponentattribute.md#name) it had.

On an enum's member it gives the member's former name, since files keep an enum by its member's name: a scene, a prefab, a data asset, settings or a player's preferences written before the rename load the member by the old name, and a rebuild moves it across. A name a member has now wins.

```csharp
[AbyssComponent]
[FormerlySerializedAs("Hitpoints")]
public partial struct Health
{
    [FormerlySerializedAs("Hp")]
    public int Current;
}
```

## Constructors

### FormerlySerializedAsAttribute

```csharp
public FormerlySerializedAsAttribute(string oldName)
```

Gives a field's former name, so values saved under that name are found again: a field can be renamed without losing its saved value.

**Parameters**

- `oldName`: The field's or component's name before the rename.

It is read in two places: when a game's scripts are rebuilt with the editor open, a value moves from the old field to the renamed one instead of being dropped; and when a scene or prefab written before the rename is opened, the value stored under the old name goes into the renamed field. A scene saved afterward writes the new name, so the attribute can be removed once every file naming the old one has been saved again.

A name still in use wins: a field the component still has keeps its own value, and only a name the component no longer has is looked up among former names. So a field later given the old name back is its own field, and a file saved after the rename reads the same however often it is opened.

It can be repeated, for a field renamed more than once. On a field holding a struct it renames everything inside (`Velocity.X` is found as `Linear.X`). The name is the field's own, not a path: on a field inside a struct, it is that field's former name there.

On a component's struct it gives the component's former name, since scenes name components by name. It is read in the same two places: a rebuild moves the values of the component with the old name onto this one, and a scene or prefab naming the old one reads it into this one, but only once nothing has that name and only if no other component also claims it. The name is the component's as a scene stored it: its type name, or the [`AbyssComponentAttribute.Name`](abyss.core.abysscomponentattribute.md#name) it had.

On an enum's member it gives the member's former name, since files keep an enum by its member's name: a scene, a prefab, a data asset, settings or a player's preferences written before the rename load the member by the old name, and a rebuild moves it across. A name a member has now wins.

```csharp
[AbyssComponent]
[FormerlySerializedAs("Hitpoints")]
public partial struct Health
{
    [FormerlySerializedAs("Hp")]
    public int Current;
}
```

## Properties

### OldName

```csharp
public string OldName { get; }
```

The name of the field, or of the component, before the rename.
