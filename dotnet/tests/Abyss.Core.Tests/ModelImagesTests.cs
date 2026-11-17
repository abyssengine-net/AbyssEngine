using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// Where the images a model names are in the project: where it says, spelled as the project spells
/// it; or, as a model made on another machine names folders the project does not have, the image of
/// its name nearest the model.
/// </summary>
public sealed class ModelImagesTests : IDisposable
{
    private const string Shark = "models/dino-shark/meshes/Dino_Shark.fbx";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-model-images-{Guid.NewGuid():N}");

    public ModelImagesTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    private void Write(params string[] files)
    {
        foreach (string relative in files)
        {
            string full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "x");
        }
    }

    /// <summary>An image where the model says is that one, its folders spelled as they are on the disk.</summary>
    [Fact]
    public void AnImageWhereTheModelSaysIsThatOneSpelledAsTheProjectSpellsIt()
    {
        Write(Shark, "models/dino-shark/textures/T_Dino_Shark_00.png", "T_Dino_Shark_00.png");
        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Equal("models/dino-shark/textures/T_Dino_Shark_00.png", ModelImages.Find(database, Shark, @"..\Textures\T_Dino_Shark_00.png"));
    }

    /// <summary>
    /// An image the model names in a folder the project does not have is the one of its name nearest
    /// the model: the fewest folders up, then down; its own folder first, a folder in it next, then
    /// the folder above it and the ones beside it, and anywhere else last.
    /// </summary>
    [Fact]
    public void AnImageNotWhereTheModelSaysIsTheOneOfItsNameNearestTheModel()
    {
        const string face = @"..\Face\Dino_Face01.png";
        Write(Shark, "far/away/Dino_Face01.png");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Equal("far/away/Dino_Face01.png", ModelImages.Find(database, Shark, face));

        Write("models/dino-shark/textures/Dino_Face01.png");
        database.Refresh();
        Assert.Equal("models/dino-shark/textures/Dino_Face01.png", ModelImages.Find(database, Shark, face));

        Write("models/dino-shark/Dino_Face01.png");
        database.Refresh();
        Assert.Equal("models/dino-shark/Dino_Face01.png", ModelImages.Find(database, Shark, face));

        Write("models/dino-shark/meshes/Textures/Dino_Face01.png");
        database.Refresh();
        Assert.Equal("models/dino-shark/meshes/Textures/Dino_Face01.png", ModelImages.Find(database, Shark, face));

        Assert.Null(ModelImages.Find(database, Shark, @"D:/Dino_Animals/Face/Dino_Face99.png"));
    }

    /// <summary>
    /// An image of the name with another image's ending is taken where none has the ending named;
    /// one that is not an image, never.
    /// </summary>
    [Fact]
    public void AnImageOfTheNameWithAnotherEndingIsTakenWhereNoneHasTheOneNamed()
    {
        Write(Shark, "models/dino-shark/textures/Skin.png", "models/dino-shark/textures/Skin.psd.json", "notes/Eyes.txt");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Equal("models/dino-shark/textures/Skin.png", ModelImages.Find(database, Shark, "Skin.tga"));
        Assert.Null(ModelImages.Find(database, Shark, "Eyes.png"));

        Write("far/Skin.tga");
        database.Refresh();
        Assert.Equal("far/Skin.tga", ModelImages.Find(database, Shark, "Skin.tga"));
    }

    /// <summary>
    /// A description with its images found names each where it is, relative to the model; one the
    /// project has none of where the model named it, said not to be in the project; one the model
    /// carries as it was.
    /// </summary>
    [Fact]
    public void ADescriptionWithItsImagesFoundNamesEachWhereItIs()
    {
        Write(Shark, "models/dino-shark/textures/Dino_Face01.png");
        AssetDatabase database = AssetDatabase.Open(_root);
        var described = new ModelDescription(null, [], [], [], [],
        [
            new ModelTexture("Texture0", "Dino_Face01.png", ImportSettings.NothingSaid, "its image Dino_Face01.png is neither where the file says nor beside the model"),
            new ModelTexture("Texture1", "Dino_Face99.png", ImportSettings.NothingSaid, "its image Dino_Face99.png is neither where the file says nor beside the model"),
            new ModelTexture("Texture2", null, ImportSettings.NothingSaid, null),
        ]);

        ModelDescription found = described.WithImagesFound(Shark, database);

        Assert.Equal(new ModelTexture("Texture0", "../textures/Dino_Face01.png", ImportSettings.NothingSaid, null), found.Textures[0]);
        Assert.Equal("models/dino-shark/textures/Dino_Face01.png", ModelPrefab.BesideOf(Shark, found.Textures[0].File!));
        Assert.Equal(("Dino_Face99.png", "its image Dino_Face99.png is not in the project"), (found.Textures[1].File, found.Textures[1].Problem));
        Assert.Equal(described.Textures[2], found.Textures[2]);
    }
}
