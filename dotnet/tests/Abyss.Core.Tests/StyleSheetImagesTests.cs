namespace Abyss.Core.Tests;

/// <summary>The images a stylesheet's rules name, which a build packs with it.</summary>
public sealed class StyleSheetImagesTests
{
    /// <summary>
    /// A sheet's rules name an image by a <c>url()</c>, with or without quotes, or by a string, a
    /// localized one too, each once; a font face's font, an imported sheet, a comment, a family's
    /// name and a path that is no image name none.
    /// </summary>
    [Fact]
    public void ASheetsRulesNameTheirImages()
    {
        const string css = """
            @import "ui/base.css";
            @import url(ui/more.png.css);
            @font-face { font-family: "Pixel"; src: url("fonts/Pixel.ttf"); }
            @font-face { font-family: "Logo"; src: url("ui/logo.png"); }
            /* .old { background-image: url("ui/old.png"); } */
            .title { font-family: "Pixel"; background-image: url("ui/back.png"); }
            .panel { background: #102030 url( ui/panel.png ); }
            .flag { -bevy-image: 'ui/flag.localized'; }
            .again { -bevy-image: url('ui/back.png'); }
            .theme { --icon: url(ui/icon.webp); }
            """;

        Assert.Equal(["ui/back.png", "ui/panel.png", "ui/flag.localized", "ui/icon.webp"], StyleSheetFiles.ImagesNamedIn(css));
        Assert.Empty(StyleSheetFiles.ImagesNamedIn(".a { width: 2px; }"));
    }

    /// <summary>
    /// A sheet's sounds are the files its <c>@sound</c> rules' <c>src</c> names and its sound
    /// properties name, by a <c>url()</c> or a string, each once; a sound's name and bus, a font
    /// face's font, an image, a comment and what is no sound name none.
    /// </summary>
    [Fact]
    public void ASheetsSoundsAreThoseItsRulesPlay()
    {
        const string css = """
            @font-face { font-family: "Pixel"; src: url("fonts/Pixel.ttf"); }
            @sound tap { src: url("audio/tap.ogg"), 'audio/tap-2.wav'; volume: 0.35; bus: "UI"; }
            @sound
                on { bus: Menu; src: url( ../audio/on.mp3 ) }
            /* @sound old { src: url("audio/old.ogg"); } */
            .button:hover { sound-enter: hover; background-image: url("ui/back.png"); }
            .button:active { SOUND-ENTER: url("audio/click.flac"); sound-leave: "audio/tap.ogg"; }
            .slider { sound-change: url(tick.ogg) !important; sound-submit: none; }
            .field { sound-submit: "flag.localized"; }
            """;

        Assert.Equal(
            ["audio/tap.ogg", "audio/tap-2.wav", "../audio/on.mp3", "audio/click.flac", "tick.ogg", "flag.localized"],
            StyleSheetFiles.SoundsNamedIn(css));
        Assert.Empty(StyleSheetFiles.SoundsNamedIn(".a { width: 2px; }"));
        Assert.Equal(["tap", "on"], StyleSheetFiles.SoundNamesIn(css));

        // A file a rule newly names, from the sheet's folder.
        Assert.Equal("tap.ogg", StyleSheetFiles.FromSheet("ui/menu.css", "ui/tap.ogg"));
        Assert.Equal("../audio/tap.ogg", StyleSheetFiles.FromSheet("ui/menu.css", "audio/tap.ogg"));
        Assert.Equal("audio/tap.ogg", StyleSheetFiles.FromSheet("menu.css", "audio/tap.ogg"));
        Assert.Equal("acme.demo://tap.ogg", StyleSheetFiles.FromSheet("ui/menu.css", "acme.demo://tap.ogg"));
    }

    /// <summary>
    /// What a sheet names is found as bevy_flair finds it, as a web page's sheet does: from the
    /// sheet's folder, from the root after a slash, a package's by its whole name, and a package's
    /// sheet naming its own package's files.
    /// </summary>
    [Fact]
    public void WhatASheetNamesIsFoundFromItsFolder()
    {
        Assert.Equal("ui/panel.png", StyleSheetFiles.Resolved("ui/menu.css", "panel.png"));
        Assert.Equal("ui/icons/play.png", StyleSheetFiles.Resolved("ui/menu.css", "./icons/play.png"));
        Assert.Equal("fonts/a.ttf", StyleSheetFiles.Resolved("ui/menu.css", "../fonts/a.ttf"));
        Assert.Equal("ui/panel.png", StyleSheetFiles.Resolved("ui/menu.css", "/ui/panel.png"));
        Assert.Equal("ui/ui/panel.png", StyleSheetFiles.Resolved("ui/menu.css", "ui/panel.png"));
        Assert.Equal("panel.png", StyleSheetFiles.Resolved("menu.css", "panel.png"));
        Assert.Equal("../a.png", StyleSheetFiles.Resolved("menu.css", "../a.png"));
        Assert.Equal("ui/panel.png", StyleSheetFiles.Resolved("ui\\menu.css", "panel.png"));
        Assert.Equal("acme.demo://ui/x.png", StyleSheetFiles.Resolved("ui/menu.css", "acme.demo://ui/x.png"));
        Assert.Equal("acme.demo://ui/x.png", StyleSheetFiles.Resolved("acme.demo://ui/menu.css", "x.png"));
        Assert.Equal("acme.demo://x.png", StyleSheetFiles.Resolved("acme.demo://ui/menu.css", "/x.png"));

        // Written again for another file as it was written: beside it by its name, from the root
        // after a slash, from the sheet's folder otherwise, another package's by its whole name.
        Assert.Equal("flag.localized", StyleSheetFiles.Written("ui/menu.css", "ui/flag.localized", "flag.png"));
        Assert.Equal("../ui/flag.localized", StyleSheetFiles.Written("ui/menu.css", "ui/flag.localized", "../ui/flag.png"));
        Assert.Equal("/ui/flag.localized", StyleSheetFiles.Written("ui/menu.css", "ui/flag.localized", "/ui/flag.png"));
        Assert.Equal("../art/flag.localized", StyleSheetFiles.Written("ui/menu.css", "art/flag.localized", "flag.png"));
        Assert.Equal("art/flag.localized", StyleSheetFiles.Written("ui/menu.css", "ui/art/flag.localized", "flag.png"));
        Assert.Equal("/art/flag.localized", StyleSheetFiles.Written("ui/menu.css", "art/flag.localized", "/ui/flag.png"));
        Assert.Equal("acme.demo://flag.localized", StyleSheetFiles.Written("ui/menu.css", "acme.demo://flag.localized", "flag.png"));
    }
}
