# TexturePlatforms

Record in `Abyss.Core`, from `Abyss.Core`.

A texture's overrides for the platforms it is built for: in place of its Default's Max Size and Compression, each platform's own where its tab's switch is on, and on a phone's platform, Android or iOS, the ASTC block it takes. A texture none overrides is imported for every platform as its Default says, a phone's in the ASTC its Compression picks.

```csharp
public record TexturePlatforms
```

## Remarks

Kept in the texture's sidecar with its other settings, in its `import` block, only where a platform overrides: `"platforms": { "android": { "maxSize": 1024, "compression": "highquality", "format": "astc6x6" }, "ios": { ... } }`, each of the three left out where it says what nothing said would.

## Constructors

### TexturePlatforms

```csharp
public TexturePlatforms(TextureOverride? Desktop, TextureOverride? Web, TextureOverride? Android, TextureOverride? IOS = null)
```

A texture's overrides for the platforms it is built for: in place of its Default's Max Size and Compression, each platform's own where its tab's switch is on, and on a phone's platform, Android or iOS, the ASTC block it takes. A texture none overrides is imported for every platform as its Default says, a phone's in the ASTC its Compression picks.

**Parameters**

- `Desktop`: Windows', Linux's and macOS's, or null for the Default's.
- `Web`: A browser's, or null for the Default's.
- `Android`: An Android phone's, or null for the Default's.
- `IOS`: An iPhone's, or null for the Default's.

Kept in the texture's sidecar with its other settings, in its `import` block, only where a platform overrides: `"platforms": { "android": { "maxSize": 1024, "compression": "highquality", "format": "astc6x6" }, "ios": { ... } }`, each of the three left out where it says what nothing said would.

## Properties

### Desktop

```csharp
public TextureOverride? Desktop { get; init; }
```

Windows', Linux's and macOS's, or null for the Default's.

### Web

```csharp
public TextureOverride? Web { get; init; }
```

A browser's, or null for the Default's.

### Android

```csharp
public TextureOverride? Android { get; init; }
```

An Android phone's, or null for the Default's.

### IOS

```csharp
public TextureOverride? IOS { get; init; }
```

An iPhone's, or null for the Default's.

### None

```csharp
public static TexturePlatforms None { get; }
```

A texture no platform overrides.

### SaysNothing

```csharp
public bool SaysNothing { get; }
```

Whether no platform overrides it.

## Methods

### IsPhone

```csharp
public static bool IsPhone(TexturePlatform platform)
```

Whether `platform` is a phone's, Android or iOS, whose GPUs sample ASTC: what its textures are imported for, and its tab names a Format.

**Parameters**

- `platform`

### For

```csharp
public TextureOverride? For(TexturePlatform platform)
```

What `platform`'s tab overrides, or null where its switch is off.

**Parameters**

- `platform`

### With

```csharp
public TexturePlatforms With(TexturePlatform platform, TextureOverride? changed)
```

These with `platform`'s override `changed`; null turns its switch off.

**Parameters**

- `platform`
- `changed`

### Apply

```csharp
public ImportSettings Apply(ImportSettings settings, TexturePlatform platform)
```

How the texture is imported for `platform`: its Default's settings with its platform's Max Size and Compression where it overrides them.

**Parameters**

- `settings`: Its Default's settings.
- `platform`: The platform it is imported for.

### TargetFor

```csharp
public ImportTarget TargetFor(TexturePlatform platform)
```

What the texture is imported for on `platform`: a phone's GPUs on Android and iOS, its tab's Format with them, and a desktop's elsewhere.

**Parameters**

- `platform`

### Shown

```csharp
public static string Shown(TexturePlatform platform)
```

A platform's name as the editor says it, its tab's: Desktop, Web, Android, iOS.

**Parameters**

- `platform`

### NameOf

```csharp
public static string NameOf(TexturePlatform platform)
```

A platform's name in a sidecar: `desktop`, `web`, `android`, `ios`.

**Parameters**

- `platform`
