# SceneJson

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Reads and writes a [`SceneDocument`](abyss.core.scenes.scenedocument.md) as JSON.

```csharp
public static class SceneJson
```

## Remarks

Written by hand against `Utf8JsonWriter` and `JsonDocument`, not a serializer: reflection does not survive NativeAOT, and a scene file outlives versions of the types in it, so the mapping is code to read, not a consequence of property names.

## Methods

### Write

```csharp
public static void Write(SceneDocument document, Stream into)
```

Writes the document to a stream as UTF-8 JSON.

**Parameters**

- `document`: What to write.
- `into`: Where to write it. Left open.

### ToJson

```csharp
public static string ToJson(SceneDocument document)
```

Writes the document to a string, which is what a test wants.

**Parameters**

- `document`: What to write.

### Read

```csharp
public static SceneDocument Read(Stream from)
```

Reads a document from a stream of UTF-8 JSON.

**Parameters**

- `from`: Where to read it from.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The stream is not a scene this build reads.

### Parse

```csharp
public static SceneDocument Parse(string json)
```

Reads a document from a string of JSON.

**Parameters**

- `json`: The document's text.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The text is not a scene this build reads.
