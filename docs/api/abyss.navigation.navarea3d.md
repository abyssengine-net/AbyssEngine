# NavArea3D

Struct in `Abyss.Navigation`, from `Abyss.Navigation`.

A kind of floor of the project's own, beside Walkable and Not Walkable: water, mud, a road. A navmesh is baked with each floor's area ([`NavMeshModifier3D`](abyss.navigation.navmeshmodifier3d.md), [`NavMeshModifierVolume3D`](abyss.navigation.navmeshmodifiervolume3d.md)), a path costs each meter of it its [`NavArea3D.Cost`](abyss.navigation.navarea3d.md#cost), and an agent walks only the areas its Area Mask ticks.

```csharp
public struct NavArea3D
```

## Properties

### Jump

```csharp
public static NavArea3D Jump { get; }
```

One for a link that is jumped, as most engines start with: twice Walkable's cost, drawn orange.

## Fields

### Name

```csharp
public FixedText32 Name
```

What it is called, as an Area and an Area Mask list it.

### Cost

```csharp
public float Cost
```

What a meter of it costs to walk, against Walkable's 1.

### Color

```csharp
public Vector4 Color
```

What it is drawn in on the navmesh, in the Scene.
