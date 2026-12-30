# SceneField

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One field of one component, with as many values as the field holds.

```csharp
public record SceneField
```

## Constructors

### SceneField

```csharp
public SceneField(string Name, FieldValue[] Values, string? Choice = null)
```

One field of one component, with as many values as the field holds.

**Parameters**

- `Name`: The field's name as the engine describes it, dotted for a flattened vector: `translation.x`.
- `Values`: One value for a scalar, N for an array: integers exactly, all 64 bits, and fractions as doubles; see [`FieldValue`](abyss.core.fieldvalue.md). Empty for an enum.
- `Choice`: For an enum in the component, its value as JSON in Bevy's reflection format (`"Hidden"`, or `{"Srgba":{"red":1.0,...}}`), with [`SceneField.Name`](abyss.core.scenes.scenefield.md#name) its path, empty for a component that is itself an enum. Null for numbers. A scene may omit variant fields a load gives anyway (`{"Perspective":{"fov":0.5}}`); see [`World.SetChoice`](abyss.core.world.md#setchoice) and [`ComponentChoice`](abyss.core.componentchoice.md). A file read keeps a text's string and a C\# enum's member name here as well ([`SceneField.Text`](abyss.core.scenes.scenefield.md#text), [`SceneField.EnumName`](abyss.core.scenes.scenefield.md#enumname)).

## Properties

### Name

```csharp
public string Name { get; init; }
```

The field's name as the engine describes it, dotted for a flattened vector: `translation.x`.

### Values

```csharp
public FieldValue[] Values { get; init; }
```

One value for a scalar, N for an array: integers exactly, all 64 bits, and fractions as doubles; see [`FieldValue`](abyss.core.fieldvalue.md). Empty for an enum.

### Choice

```csharp
public string? Choice { get; init; }
```

For an enum in the component, its value as JSON in Bevy's reflection format (`"Hidden"`, or `{"Srgba":{"red":1.0,...}}`), with [`SceneField.Name`](abyss.core.scenes.scenefield.md#name) its path, empty for a component that is itself an enum. Null for numbers. A scene may omit variant fields a load gives anyway (`{"Perspective":{"fov":0.5}}`); see [`World.SetChoice`](abyss.core.world.md#setchoice) and [`ComponentChoice`](abyss.core.componentchoice.md). A file read keeps a text's string and a C\# enum's member name here as well ([`SceneField.Text`](abyss.core.scenes.scenefield.md#text), [`SceneField.EnumName`](abyss.core.scenes.scenefield.md#enumname)).

### Reference

```csharp
public SceneReference? Reference { get; init; }
```

For a field that names an asset, a [`PrefabRef`](abyss.core.prefabref.md) or an Audio Source's clip, the file it names, written in place of its two numbers; null for any other field. [`SceneField.Values`](abyss.core.scenes.scenefield.md#values) are still the identity's halves, so what works on numbers is unchanged; the path finds a file whose identity is not known ([`SceneDocument.ResolveReferences`](abyss.core.scenes.scenedocument.md#resolvereferences)).

### Text

```csharp
public string? Text { get; init; }
```

For a field that is a text, a [`FixedText64`](abyss.core.fixedtext64.md) or a [`SharedText`](abyss.core.sharedtext.md), the text it holds, written as its string, `"Sword"`; null for any other field. A fixed text's values are its bytes, the rest of its room zero. A file read keeps the string as [`SceneField.Choice`](abyss.core.scenes.scenefield.md#choice), which a load makes the text of a field that is one.

### EnumName

```csharp
public string? EnumName { get; init; }
```

For a field holding an enum declared in C\#, the name of the member it holds, written as its string, `"Kinematic"`, or of each a flags enum holds, `"Bold, Italic"`; null for any other field, and for a value no name covers, which is written as its number. [`SceneField.Values`](abyss.core.scenes.scenefield.md#values) are still the number, so what works on numbers is unchanged. A file read keeps the string as [`SceneField.Choice`](abyss.core.scenes.scenefield.md#choice), which a load makes the number of the member of that name, or the one that had it.

### Entity

```csharp
public bool Entity { get; init; }
```

For a field that names an entity, an [`EntityRef`](abyss.core.entityref.md), true: written as `{"entity": 4128}`, the id the document gives it, or `{"entity": null}`; false for any other field.

A load gives the field the entity of that id, looked for in the field's own prefab instance first, then each around it, then the whole scene, so each instance names its own parts; see [`Capture`](abyss.core.scenes.scenefile.md#capture-4).

### Localized

```csharp
public SceneLocalized? Localized { get; init; }
```

For a field that names a string of the game's, a [`LocalizedString`](abyss.core.localizedstring.md), the string, written as `{"string": "Menu.Play", "table": "...", "entry": 3}` or `{"string": null}`; null for any other field. [`SceneField.Values`](abyss.core.scenes.scenefield.md#values) are still its three numbers, which a load goes by; the name is for whoever reads the file.

## Methods

### Prefab

```csharp
public static SceneField Prefab(string name, AssetGuid id, string? path)
```

A field naming the prefab or model of `id`, at `path` as far as is known.

**Parameters**

- `name`: The field's name.
- `id`: The file's identity, which the field holds.
- `path`: Where the file is, or null where nothing says.

### Referring

```csharp
public static SceneField Referring(string name, FieldAsset kind, AssetGuid id, string? path)
```

A field naming the file of `id`, an asset of `kind`, at `path` as far as is known: its identity's two halves, as a [`PrefabRef`](abyss.core.prefabref.md) holds them, whatever it names.

**Parameters**

- `name`: The field's name.
- `kind`: What kind of asset it names.
- `id`: The file's identity, which the field holds.
- `path`: Where the file is, or null where nothing says.

### Localizing

```csharp
public static SceneField Localizing(string name, AssetGuid table, uint entry, string? said)
```

A field naming the entry `entry` of the string table `table`, called `said` as far as is known; none for [`AssetGuid.None`](abyss.core.assetguid.md#none).

**Parameters**

- `name`
- `table`
- `entry`
- `said`

### Naming

```csharp
public static SceneField Naming(string name, ulong id)
```

A field naming the entity the document calls `id`, or none for 0.

**Parameters**

- `name`
- `id`

### Texted

```csharp
public static SceneField Texted(string name, string text)
```

A field that is a text holding `text`, its values the text's bytes.

**Parameters**

- `name`
- `text`

### Texted

```csharp
public static SceneField Texted(string name, FieldValue[] room)
```

A field that is fixed text, as an entity holds it: `room`, every byte of it, the text up to the first zero.

**Parameters**

- `name`
- `room`
