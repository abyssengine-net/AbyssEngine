# UiView

Class in `Abyss.Core`, from `Abyss.Core`.

A UI document's class, half written by the build from the document: its elements by name, and a `partial void` for each thing each can do, which the game's half fills in: `partial void OnNewGameClicked() => StartGame();`.

```csharp
public abstract class UiView
```

## Remarks

One is made for each document shown and dropped as it goes. Its code runs between frames on the engine thread, so it may spawn, load and await; an await pending when the game stops never comes back. A misspelt handler, or one whose element was renamed, is a compile error.

## Properties

### World

```csharp
public World World { get; }
```

The world the document is shown in.

**Exceptions**

- `InvalidOperationException`: The document is not shown yet.

### Root

```csharp
public ulong Root { get; private set; }
```

The entity at the top of the document shown.

### Owner

```csharp
public ulong Owner { get; private set; }
```

The entity that shows it: the one its UI Document is on.

### IsShown

```csharp
public bool IsShown { get; }
```

Whether it is shown: attached to its elements, and not taken away since.

## Methods

### Remove

```csharp
public bool Remove()
```

Takes this template's instance away, its class told it is hidden, and every instance made in it with it. Whether it was one: a document a UI Document shows goes as its UI Document does.
