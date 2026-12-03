using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' Shader Variants: a section a shader, what every variant of it shares apart and
/// a row a variant with its own switches; a variant copied, its switches dropped, given back and
/// given, and added, or not when it is one there already; a row removed; and Clear All, asked first.
/// </summary>
/// <remarks>
/// The worlds here have no renderer, so nothing is drawn in them: a test says what was drawn
/// (<see cref="ShaderVariants.Drew"/>), as the world would have, and everything after is real.
/// </remarks>
public sealed class ShaderVariantsPageTests : IDisposable
{
    private const string Plain = "plain.wgsl";
    private const string Other = "other.wgsl";
    private const string Warm = "MATERIAL_BIND_GROUP=3u VERTEX_UVS WARM";
    private const string Uvs = "MATERIAL_BIND_GROUP=3u VERTEX_UVS";
    private const string Msaa = "MATERIAL_BIND_GROUP=3u MULTISAMPLED";
    private const string Cold = "COLD MATERIAL_BIND_GROUP=3u";

    private const string Text = """
        struct Params {
            @color color: vec4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment() -> @location(0) vec4<f32> {
            return params.color;
        }
        """;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-variants-page-{Guid.NewGuid():N}");
    private readonly World _world;
    private readonly EditorViewModel _editor;

    public ShaderVariantsPageTests()
    {
        string assets = Path.Combine(_game, "assets");
        Directory.CreateDirectory(assets);
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Path.Combine(_game, "shaders", Plain), Text);
        File.WriteAllText(Path.Combine(_game, "shaders", Other), Text);

        _world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _editor = new EditorViewModel(new Immediately(_world));
        _editor.Project.ShadersFolder = "shaders";
        _editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts", "shaders"]);

        _editor.Variants.Drew([new DrawnVariant(Plain, Warm), new DrawnVariant(Plain, Uvs), new DrawnVariant(Plain, Msaa), new DrawnVariant(Other, Cold)]);
        _editor.Show();
        _editor.Variants.Finish();
        _editor.Show();
    }

    private ShaderVariantsPageViewModel Page => _editor.VariantsPage;

    /// <summary>The project read again from its folders, as the editor reads it once they change.</summary>
    private void Rescan()
    {
        string assets = Path.Combine(_game, "assets");
        _editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts", "shaders"]);
    }

    public void Dispose()
    {
        _editor.Variants.Finish();
        _world.Dispose();
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Each shader is a section, named as the list's file names it, with what every variant of it
    /// shares apart - a number without WGSL's <c>u</c> - and a row a variant with only its own
    /// switches and its size; and the page says how many of each there are.
    /// </summary>
    [Fact]
    public void EachShaderIsASectionWithWhatItsVariantsShareApart()
    {
        Assert.True(Page.HasGame);
        Assert.Equal("4 variants of 2 shaders", Page.Summary);
        Assert.Equal(["shaders/other.wgsl", "shaders/plain.wgsl"], Page.Sections.Select(section => section.Name));

        VariantListSection plain = Page.Sections[1];
        Assert.Equal(Plain, plain.Shader);
        Assert.Equal(["MATERIAL_BIND_GROUP=3"], plain.Shared);
        Assert.Equal([1, 2, 3], plain.Rows.Select(row => row.Number));
        Assert.Equal(["VERTEX_UVS", "WARM"], plain.Rows[0].Own);
        Assert.Equal(["VERTEX_UVS"], plain.Rows[1].Own);
        Assert.Equal(["MULTISAMPLED"], plain.Rows[2].Own);
        Assert.All(plain.Rows, row => Assert.Matches(@"^[\d.]+ (bytes|KB)$", row.Size));

        Assert.Equal(["COLD", "MATERIAL_BIND_GROUP=3"], Assert.Single(Page.Sections[0].Rows).Own.Concat(Page.Sections[0].Shared).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A copy opens with its variant's switches, the shared ones apart, and is the same as it until
    /// changed: a switch dropped makes it another one there; one given from what + Switch offers - a
    /// switch of another variant of the shader, said by its number - makes it new, and Add puts it
    /// in the game's list and closes it. A switch given and clicked again is taken away.
    /// </summary>
    [Fact]
    public void ACopyIsChangedAndAddedToTheGamesList()
    {
        Page.Copy(Plain, 1);

        Assert.Equal(Plain, Page.DraftShader);
        Assert.Equal(1, Page.DraftFrom);
        Assert.Equal(["VERTEX_UVS", "WARM"], Page.DraftOwn.Select(each => each.Shown));
        Assert.Equal(["MATERIAL_BIND_GROUP=3"], Page.DraftShared.Select(each => each.Shown));
        Assert.Equal("The same as #1", Page.WhyNotAdd);
        Assert.False(Page.Add());

        Page.Toggle("WARM");
        Assert.False(Page.DraftOwn.Single(each => each.Switch == "WARM").Kept);
        Assert.Equal(2, Page.DraftSameAs);

        SwitchSuggestion offered = Assert.Single(Page.Suggestions("multi"));
        Assert.Equal(new SwitchSuggestion("MULTISAMPLED", "MULTISAMPLED", "in #3"), offered);
        Assert.Null(Page.Give(offered.Switch));
        Assert.True(Page.DraftOwn.Single(each => each.Switch == "MULTISAMPLED").Added);
        Assert.Equal("MATERIAL_BIND_GROUP=3u MULTISAMPLED VERTEX_UVS", Page.DraftSwitches);
        Assert.Null(Page.WhyNotAdd);

        Page.Toggle("MULTISAMPLED");
        Assert.DoesNotContain(Page.DraftOwn, each => each.Switch == "MULTISAMPLED");
        Assert.Null(Page.Give("MULTISAMPLED"));

        Assert.True(Page.Add());
        Assert.Null(Page.DraftShader);
        Assert.Contains("MATERIAL_BIND_GROUP=3u MULTISAMPLED VERTEX_UVS", ShaderVariantList.Read(_game).Of(Plain));
        Assert.Equal(4, Page.Sections[1].Rows.Count);
        Assert.Equal("5 variants of 2 shaders", Page.Summary);
    }

    /// <summary>
    /// + Switch offers what the variant being made has not, searched whatever the case, its own
    /// shader's first and another's by that shader's name; a name of its own is given as the engine
    /// writes it, another value of a switch there takes its place, and what is not a switch is refused.
    /// </summary>
    [Fact]
    public void PlusSwitchOffersTheGamesSwitchesAndTakesOneOfItsOwn()
    {
        Page.Copy(Plain, 2);

        Assert.Equal(
            [new SwitchSuggestion("WARM", "WARM", "in #1"), new SwitchSuggestion("MULTISAMPLED", "MULTISAMPLED", "in #3"), new SwitchSuggestion("COLD", "COLD", "in other.wgsl")],
            Page.Suggestions(""));
        Assert.Equal(["COLD"], Page.Suggestions("co").Select(each => each.Switch));
        Assert.Empty(Page.Suggestions("vertex"));

        Assert.Null(Page.Give("STRIPED"));
        Assert.Null(Page.Give("BLUR_TAPS=8"));
        Assert.Null(Page.Give("MATERIAL_BIND_GROUP=2u"));
        Assert.Equal("BLUR_TAPS=8 MATERIAL_BIND_GROUP=2u STRIPED VERTEX_UVS", Page.DraftSwitches);

        string? refused = Page.Give("=3");
        Assert.NotNull(refused);
        Assert.StartsWith("=3 is not a switch", refused, StringComparison.Ordinal);
        Assert.NotNull(Page.Give("TWO WORDS"));

        Page.Cancel();
        Assert.Null(Page.DraftShader);
        Assert.Empty(Page.Suggestions(""));
    }

    /// <summary>
    /// A row's remove takes its variant out of the game's list; Clear All does nothing until it is
    /// asked and answered, says what it would clear, and empties the list.
    /// </summary>
    [Fact]
    public void ARowIsRemovedAndClearAllAsksFirst()
    {
        Page.Remove(Plain, 2);
        Assert.Equal([Msaa, Warm], ShaderVariantList.Read(_game).Of(Plain));
        Assert.Equal("3 variants of 2 shaders", Page.Summary);

        Page.ClearAll();
        Assert.Equal(2, Page.Sections.Count);

        Page.AskClearAll();
        Assert.True(Page.AskingClearAll);
        Assert.Equal("Clear all 3 variants of 2 shaders? Each is collected again as it is drawn.", Page.ClearAllQuestion);
        Page.KeepAll();
        Assert.False(Page.AskingClearAll);
        Assert.Equal(2, Page.Sections.Count);

        Page.AskClearAll();
        Page.ClearAll();
        Assert.False(Page.AskingClearAll);
        Assert.Empty(Page.Sections);
        Assert.True(ShaderVariantList.Read(_game).IsEmpty);
    }

    /// <summary>A shader cleared from its section is gone from the page and from the game's list, and the copy of one of its variants with it.</summary>
    [Fact]
    public void AShaderClearedLeavesThePage()
    {
        Page.Copy(Plain, 1);
        Page.Clear(Plain);

        Assert.Null(Page.DraftShader);
        Assert.Equal(["shaders/other.wgsl"], Page.Sections.Select(section => section.Name));
        Assert.Empty(ShaderVariantList.Read(_game).Of(Plain));
    }

    /// <summary>
    /// A shader the game has no more - renamed, say - keeps its section and says so, and is not
    /// taken out of the list for it; one the game has again is in the game again.
    /// </summary>
    [Fact]
    public void AShaderTheGameHasNoMoreSaysSo()
    {
        Assert.All(Page.Sections, section => Assert.True(section.InGame));

        string plain = Path.Combine(_game, "shaders", Plain);
        string renamed = Path.Combine(_game, "shaders", "plain.wesl");
        File.Move(plain, renamed);
        Rescan();

        VariantListSection gone = Page.Sections.Single(section => section.Shader == Plain);
        Assert.False(gone.InGame);
        Assert.True(Page.Sections.Single(section => section.Shader == Other).InGame);
        Assert.Equal(3, ShaderVariantList.Read(_game).Of(Plain).Count);

        File.Move(renamed, plain);
        Rescan();
        Assert.True(Page.Sections.Single(section => section.Shader == Plain).InGame);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
