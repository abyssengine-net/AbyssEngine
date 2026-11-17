namespace Abyss.Core.Tests;

/// <summary>A font's file, and the fonts a stylesheet names in its <c>@font-face</c> rules.</summary>
public sealed class FontFilesTests
{
    /// <summary>A TrueType or an OpenType file is a font, whatever the case of its extension; nothing else is.</summary>
    [Fact]
    public void AFontIsATrueTypeOrAnOpenTypeFile()
    {
        Assert.True(FontFiles.Is("fonts/Pixel.ttf"));
        Assert.True(FontFiles.Is("fonts/Round.OTF"));
        Assert.False(FontFiles.Is("fonts/OFL.txt"));
        Assert.False(FontFiles.Is("fonts/Pixel.woff2"));
        Assert.False(FontFiles.Is("ui/ttf.css"));
    }

    /// <summary>
    /// A sheet names a font by its <c>src</c>, as <c>url()</c> with or without quotes or as a string,
    /// in each of its <c>@font-face</c> rules; a face of the system's names none, and a rule that is
    /// no font face names none.
    /// </summary>
    [Fact]
    public void ASheetNamesTheFontsOfItsFontFaces()
    {
        const string css = """
            @import "ui/base.css";
            @font-face {
                font-family: "Pixel";
                src: url("fonts/Pixel.ttf");
            }
            @font-face { font-family: 'Round'; src: url( fonts/Round.otf ); }
            @font-face { src: 'fonts/Plain.ttf'; font-family: "Plain"; }
            @font-face { font-family: "Sans"; src: local("Arial"); }
            .title { font-family: "Pixel"; background-image: url("ui/back.png"); }
            """;

        Assert.Equal(["fonts/Pixel.ttf", "fonts/Round.otf", "fonts/Plain.ttf"], FontFiles.NamedIn(css));
        Assert.Empty(FontFiles.NamedIn(".a { width: 2px; }"));
    }
}
