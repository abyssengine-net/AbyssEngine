using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A render texture in the Project panel and the Inspector: a <c>.rtex</c> file is its own kind, and
/// each of its settings is changed as one change for an undo, read again as its file is written
/// elsewhere.
/// </summary>
public sealed class RenderTextureFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-render-texture-file-{Guid.NewGuid():N}");

    public RenderTextureFileTests() => Directory.CreateDirectory(_folder);

    private string File_ => Path.Combine(_folder, "monitor.rtex");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Each setting changed is one change, named for the Edit menu, its file before and after; one
    /// left as it is, or past what it takes, is none. Written elsewhere, the file is read again; one
    /// that is no render texture's says why and is not edited.
    /// </summary>
    [Fact]
    public void EachSettingIsChangedAsOneChange()
    {
        string first = new RenderTextureFile().ToJson();
        File.WriteAllText(File_, first);
        List<Change> told = [];
        var file = new RenderTextureFileViewModel("screens/monitor.rtex", File_, told.Add);
        Assert.Equal(("Render Texture", true, null), (file.Kind, file.Editable, file.Problem));
        Assert.Equal(AssetFlavor.RenderTexture, AssetShelf.FlavorOf("screens/monitor.rtex"));

        Assert.True(file.SetWidth(320));
        Assert.False(file.SetWidth(320), "as it is");
        Assert.False(file.SetWidth(0));
        Assert.False(file.SetHeight(RenderTextureFile.Largest + 1));
        Assert.True(file.SetSize(RenderTextureSize.Screen));
        Assert.True(file.SetScale(0.5f));
        Assert.False(file.SetScale(RenderTextureFileViewModel.MostScale * 2));
        Assert.True(file.SetHdr(true));
        Assert.True(file.SetMipmaps(true));
        Assert.True(file.SetFilter(RenderTextureFilter.Nearest));

        Assert.Equal(["monitor width", "monitor size", "monitor scale", "monitor HDR", "monitor mipmaps", "monitor filter"], told.Select(change => change.Name));
        RenderTextureFileChange opened = Assert.IsType<RenderTextureFileChange>(told[0]);
        Assert.Equal((first, "screens/monitor.rtex"), (opened.Before, opened.Path));
        Assert.Equal(
            new RenderTextureFile { Width = 320, Size = RenderTextureSize.Screen, Scale = 0.5f, Hdr = true, Mipmaps = true, Filter = RenderTextureFilter.Nearest },
            RenderTextureFile.Parse(((RenderTextureFileChange)told[^1]).After));

        DateTime before = File.GetLastWriteTimeUtc(File_);
        File.WriteAllText(File_, new RenderTextureFile { Width = 64 }.ToJson());
        File.SetLastWriteTimeUtc(File_, before.AddSeconds(2));
        Assert.Equal(64, file.Texture!.Width);

        File.WriteAllText(File_, "[]");
        File.SetLastWriteTimeUtc(File_, before.AddSeconds(4));
        Assert.NotNull(file.Problem);
        Assert.False(file.Editable);
        Assert.False(file.SetHdr(false));

        File.WriteAllText(File_, first);
        Assert.False(new RenderTextureFileViewModel("screens/monitor.rtex", File_).Editable, "with nothing to take an edit");
    }
}
