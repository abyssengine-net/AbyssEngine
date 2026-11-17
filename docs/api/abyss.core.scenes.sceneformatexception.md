# SceneFormatException

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

A scene file that cannot be read as one.

```csharp
public sealed class SceneFormatException : Exception
```

## Constructors

### SceneFormatException

```csharp
public SceneFormatException(string message)
```

Creates the exception with a message saying what is wrong with the file.

**Parameters**

- `message`: What is wrong.

### SceneFormatException

```csharp
public SceneFormatException(string message, Exception inner)
```

Creates the exception wrapping whatever the parser complained about.

**Parameters**

- `message`: What is wrong.
- `inner`: The underlying failure.
