# ModelImages

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Where in the project the external images a model names are: where the model says, or, when it names a folder the project lacks, the image of that name in the folder nearest the model.

```csharp
public static class ModelImages
```

## Remarks

A model names its images as they were where it was made: an FBX by the folders of the authoring machine (`..\Face\Dino_Face01.png`), while a project may keep them in a `textures` folder beside the model. So an image not where the model says is searched for by name in every project folder, and the one nearest the model wins: fewest folders up from the model's, then fewest down, then the first by name. An image with the same name and another image extension (a `.png` for a named `.tga`) is used when none has the named extension. Paths are spelled with each folder's case as on disk, so they work on case-sensitive disks as well as others.

## Methods

### WithImagesFound

```csharp
public static ModelDescription WithImagesFound(this ModelDescription described, string model, AssetDatabase database)
```

What `described` says, each image in a file of its own named where it is in the project now, relative to the model; one found nowhere left where the model names it and said to be missing.

**Parameters**

- `described`: What a model's import says of it.
- `model`: The model, by its path under the asset root.
- `database`: The project's files.

### Find

```csharp
public static string? Find(AssetDatabase database, string model, string file)
```

The image a model names, by its path under the asset root as the project spells it: where the model says it is, or the one of its name nearest the model; null where the project has none.

**Parameters**

- `database`: The project's files.
- `model`: The model, by its path under the asset root.
- `file`: The image, as the model's import names it, relative to the model.
