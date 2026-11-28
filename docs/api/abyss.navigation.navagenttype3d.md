# NavAgentType3D

Struct in `Abyss.Navigation`, from `Abyss.Navigation`.

A kind of agent a navmesh is baked for: how wide, how tall, the tallest step it walks up and the steepest slope it walks - what decides where it can go. Listed in Project Settings \> Navigation; a [`NavMeshSurface3D`](abyss.navigation.navmeshsurface3d.md) names one by its place there.

```csharp
public struct NavAgentType3D
```

## Properties

### Humanoid

```csharp
public static NavAgentType3D Humanoid { get; }
```

Most engines' first agent: half a meter from a wall, two meters tall.

## Methods

### Bake

```csharp
public readonly NavMeshBake3D Bake()
```

How a navmesh is baked for it.

## Fields

### Name

```csharp
public FixedText32 Name
```

What it is called: `Humanoid`.

### Radius

```csharp
public float Radius
```

How far from a wall it keeps, in meters.

### Height

```csharp
public float Height
```

How tall it is, in meters.

### StepHeight

```csharp
public float StepHeight
```

The tallest step it walks up, in meters.

### MaxSlope

```csharp
public float MaxSlope
```

The steepest slope it walks, in degrees.
