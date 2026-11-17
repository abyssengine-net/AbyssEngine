# Painting

Class in `Abyss.Core`, from `Abyss.Core`.

Constants shared by everything that paints.

```csharp
public static class Painting
```

## Constants

### WhiteTexture

```csharp
public const uint WhiteTexture = 0
```

The texture id that always exists: a single white pixel.

Created when painting is enabled, so untextured triangles have a texture to name: every batch names one, and an unknown id is refused.
