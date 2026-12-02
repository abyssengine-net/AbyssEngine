# SettingsValueKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What one value of settings that are a class is: what [`SettingsMember`](abyss.core.settingsmember.md) holds, or a list of.

```csharp
public enum SettingsValueKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Bool` | 0 | A `bool`. |
| `SByte` | 1 | An `sbyte`. |
| `Byte` | 2 | A `byte`. |
| `Short` | 3 | A `short`. |
| `UShort` | 4 | A `ushort`. |
| `Int` | 5 | An `int`. |
| `UInt` | 6 | A `uint`. |
| `Long` | 7 | A `long`. |
| `ULong` | 8 | A `ulong`. |
| `Float` | 9 | A `float`. |
| `Double` | 10 | A `double`. |
| `Text` | 11 | A `string`. |
| `Vector2` | 12 | A `Vector2`, kept as two numbers. |
| `Vector3` | 13 | A `Vector3`, kept as three numbers. |
| `Vector4` | 14 | A `Vector4`, kept as four numbers. |
| `Quaternion` | 15 | A `Quaternion`, kept as four numbers. |
| `Enum` | 16 | An enum, kept by the name of its value: [`SettingsMember.Choices`](abyss.core.settingsmember.md#choices). |
| `Object` | 17 | A class of members of its own: [`SettingsMember.Object`](abyss.core.settingsmember.md#object). |
| `Key` | 18 | A key a list of settings makes, kept by its name: one of [`SettingsMember.KeyOf`](abyss.core.settingsmember.md#keyof). |
