# TexturePlatforms

Record in `Abyss.Core`, from `Abyss.Core`.

A texture's overrides for the platforms it is built for: in place of its Default's Max Size and Compression, each platform's own where its tab's switch is on, and on Android the ASTC block it takes. A texture none overrides is imported for every platform as its Default says, a phone's in the ASTC its Compression picks.

```csharp
public record TexturePlatforms
```

## Remarks

Kept in the texture's sidecar with its other settings, in its `import` block, only where a platform overrides: `"platforms": { "android": { "maxSize": 1024, "compression": "highquality", "format": "astc6x6" } }`, each of the three left out where it says what nothing said would.

## Constructors

### TexturePlatforms

```csharp
public TexturePlatforms(TextureOverride? Desktop, TextureOverride? Web, TextureOverride? Android)
```

A texture's overrides for the platforms it is built for: in place of its Default's Max Size and Compression, each platform's own where its tab's switch is on, and on Android the ASTC block it takes. A texture none overrides is imported for every platform as its Default says, a phone's in the ASTC its Compression picks.

**Parameters**

- `Desktop`: Windows', Linux's and macOS's, or null for the Default's.
- `Web`: A browser's, or null for the Default's.
- `Android`: A phone's, or null for the Default's.

Kept in the texture's sidecar with its other settings, in its `import` block, only where a platform overrides: `"platforms": { "android": { "maxSize": 1024, "compression": "highquality", "format": "astc6x6" } }`, each of the three left out where it says what nothing said would.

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

A phone's, or null for the Default's.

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

What the texture is imported for on `platform`: a phone's GPUs on Android, its tab's Format with them, and a desktop's elsewhere.

**Parameters**

- `platform`

### NameOf

```csharp
public static string NameOf(TexturePlatform platform)
```

A platform's name in a sidecar: `desktop`, `web`, `android`.

**Parameters**

- `platform`
