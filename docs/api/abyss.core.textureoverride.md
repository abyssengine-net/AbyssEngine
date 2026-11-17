# TextureOverride

Record struct in `Abyss.Core`, from `Abyss.Core`.

What one platform's tab says of a texture in place of its Default: its Size and Compression.

```csharp
public readonly record struct TextureOverride
```

## Constructors

### TextureOverride

```csharp
public TextureOverride(uint MaxSize, ImportCompression Compression, ImportFormat Format = Automatic)
```

What one platform's tab says of a texture in place of its Default: its Size and Compression.

**Parameters**

- `MaxSize`: The longest side it may have there, a power of two from 32 to 8192, or zero for [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize).
- `Compression`: Whether it is block-compressed there, and how well.
- `Format`: The block it takes there, a phone's platform only; [`ImportFormat.Automatic`](abyss.core.importformat.md) elsewhere.

## Properties

### MaxSize

```csharp
public uint MaxSize { get; init; }
```

The longest side it may have there, a power of two from 32 to 8192, or zero for [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize).

### Compression

```csharp
public ImportCompression Compression { get; init; }
```

Whether it is block-compressed there, and how well.

### Format

```csharp
public ImportFormat Format { get; init; }
```

The block it takes there, a phone's platform only; [`ImportFormat.Automatic`](abyss.core.importformat.md) elsewhere.

## Methods

### Of

```csharp
public static TextureOverride Of(ImportSettings settings)
```

An override that says what `settings` say, as its tab's switch turned on starts.

**Parameters**

- `settings`
