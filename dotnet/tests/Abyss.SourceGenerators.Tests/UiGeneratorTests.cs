using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// Half of each UI document's class, written into a game from its <c>.ui</c> files: the elements by
/// name, a <c>partial void</c> for each button's click, which a handler misspelt fails to compile
/// against, and the line that has the engine make the class as its document is shown.
/// </summary>
public sealed class UiGeneratorTests
{
    private const string MenuPath = @"C:\Game\assets\ui\main menu.ui";

    private const string MenuGuid = "3084d1ecb0014ab4ab11b19318e7eda1";

    private const string Menu = """
        {
          "abyssScene": 1,
          "ui": { "class": "MainMenuView" },
          "entities": [
            { "id": 17, "name": "Screen", "components": { "Node": {} } },
            { "id": 18, "name": "Title", "parent": 0, "components": { "Text": { "0": "Menu" } } },
            { "id": 19, "name": "Play", "parent": 0, "components": { "Button": {} } },
            { "id": 20, "name": "Label", "parent": 2, "components": { "Text": { "0": "Play" } } },
            { "id": 21, "name": "Quit game", "parent": 0, "components": { "bevy_ui_widgets::button::Button": {} } },
            { "id": 22, "name": "class", "parent": 0, "components": {} },
            { "id": 23, "name": "Root", "parent": 0, "components": {} },
            { "id": 24, "name": "MainMenuView", "parent": 0, "components": {} },
            { "id": 25, "name": "", "parent": 0, "components": { "Button": {} } },
            { "id": 26, "name": "Play", "parent": 0, "components": { "Button": {} } },
            { "id": 281474976710655, "name": "Say <hi>", "parent": 0 }
          ]
        }
        """;

    private const string MenuSidecar = $$"""{ "version": 1, "guid": "{{MenuGuid}}" }""";

    private const string Code = """
        namespace Space.Game;

        partial class MainMenuView
        {
            private readonly System.Collections.Generic.List<string> _heard = [];

            internal Abyss.Core.UiElement[] All => [Screen, Title, Play, Label, QuitGame, @class, Root2, MainMenuView2, Play2, SayHi];

            partial void OnPlayClicked() => _heard.Add("Play");

            partial void OnPlayPressed() => _heard.Add("Play down");

            partial void OnQuitGameClicked() => _heard.Add("Quit");

            partial void OnPlay2Clicked() => _heard.Add("Play2");

            partial void OnShown() => _heard.Add("Shown");

            partial void OnHidden() => _heard.Add("Hidden");

            /// <summary>What the class hears as the engine tells it: each button's click, what else an element did, and an element it has not.</summary>
            public static string Heard()
            {
                var menu = new MainMenuView();
                menu.Dispatch(0x13, Abyss.Core.UiEventKind.Clicked, 0f);
                menu.Dispatch(0x13, Abyss.Core.UiEventKind.Pressed, 0f);
                menu.Dispatch(0x13, (Abyss.Core.UiEventKind)7, 0f);
                menu.Dispatch(0x1A, Abyss.Core.UiEventKind.Clicked, 0f);
                menu.Dispatch(0x15, Abyss.Core.UiEventKind.Clicked, 0f);
                menu.Dispatch(0x12, Abyss.Core.UiEventKind.Clicked, 0f);
                menu.Dispatch(0x99, Abyss.Core.UiEventKind.Clicked, 0f);
                menu.Shown();
                menu.Hidden();
                return string.Join(",", menu._heard);
            }
        }

        internal static class Program
        {
            private static int Main(string[] args) => AbyssGame.Run(args);
        }
        """;

    /// <summary>
    /// A document is written half its class, in the game's namespace: each named element by its name
    /// made an identifier - a keyword escaped, one its class already has numbered, an unnamed one left
    /// out - each button a <c>partial void</c> for its click and one for its press, which the dispatch
    /// calls by the element's identity, and the class registered by the document's identity; and the whole
    /// compiles, the game's half implementing what it wants to hear, and hears each click, and only
    /// a click, of the element it was told of.
    /// </summary>
    [Fact]
    public void ADocumentIsWrittenHalfItsClass()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            Code,
            [(MenuPath, Menu), (MenuPath + ".abyss", MenuSidecar)]);

        Assert.Empty(diagnostics);
        Assert.Contains("namespace Space.Game;", generated, StringComparison.Ordinal);
        Assert.Contains("partial class MainMenuView : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement Screen => Element(0x11UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement QuitGame => Element(0x15UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement @class => Element(0x16UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement Root2 => Element(0x17UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement MainMenuView2 => Element(0x18UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement Play2 => Element(0x1AUL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement SayHi => Element(0xFFFFFFFFFFFFUL);", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>The element Say &lt;hi&gt;.</summary>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Element(0x19UL)", generated, StringComparison.Ordinal);
        Assert.Contains("protected override ulong RootId => 0x11UL;", generated, StringComparison.Ordinal);

        string[] handlers = [.. Lines(generated).Where(line => line.StartsWith("partial void On", StringComparison.Ordinal))];
        Assert.Equal(
            ["partial void OnPlayClicked();", "partial void OnPlayPressed();", "partial void OnQuitGameClicked();", "partial void OnQuitGamePressed();", "partial void OnPlay2Clicked();", "partial void OnPlay2Pressed();", "partial void OnShown();", "partial void OnHidden();", "partial void OnCancel();"],
            handlers);
        string[] cases = [.. Lines(generated).Where(line => line.StartsWith("case ", StringComparison.Ordinal))];
        Assert.Equal(["case 0x13UL:", "case 0x15UL:", "case 0x1AUL:"], cases);

        Assert.Contains(
            $"world.Ui.Register<global::Space.Game.MainMenuView>(global::Abyss.Core.AssetGuid.Parse(\"{MenuGuid}\"), static () => new global::Space.Game.MainMenuView());",
            generated,
            StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

        using var image = new MemoryStream();
        Assert.True(output.Emit(image).Success);
        var context = new System.Runtime.Loader.AssemblyLoadContext("ui-generator-tests", isCollectible: true);
        try
        {
            System.Reflection.Assembly game = context.LoadFromStream(new MemoryStream(image.ToArray()));
            object? heard = game.GetType("Space.Game.MainMenuView")!.GetMethod("Heard")!.Invoke(null, null);
            Assert.Equal("Play,Play down,Play2,Quit,Shown,Hidden", heard);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// A document with nothing that is heard - no button, toggle, slider or text field - hears its
    /// Cancel alone, and is written no empty switch, which is a warning: a game treating warnings as
    /// errors builds with it.
    /// </summary>
    [Fact]
    public void ADocumentWithNothingHeardIsWrittenNoSwitch()
    {
        const string bar = """
            {
              "abyssScene": 1,
              "ui": { "class": "MainMenuView" },
              "entities": [
                { "id": 17, "name": "Screen", "components": { "Node": {} } },
                { "id": 18, "name": "Bar", "parent": 0, "components": { "Node": {} } }
              ]
            }
            """;
        const string code = """
            namespace Space.Game;

            internal static class Program
            {
                private static int Main(string[] args) => AbyssGame.Run(args);
            }
            """;

        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(code, [(MenuPath, bar), (MenuPath + ".abyss", MenuSidecar)]);

        Assert.Empty(diagnostics);
        Assert.DoesNotContain("switch (element)", generated, StringComparison.Ordinal);
        Assert.Contains("OnCancel();", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
    }

    /// <summary>
    /// A document's controls are each written their handlers, taking what they hear - a toggle
    /// whether it is on, a slider its value as it moves and as it is let go of, a text field nothing
    /// as it is typed into and its text as it is submitted, a dropdown the place of the option picked,
    /// a number field its number as it changes and as it is submitted - and the document's Cancel;
    /// each heard
    /// by its own element and kind only. An element both a button and a toggle is a button, in
    /// whatever order it lists them.
    /// </summary>
    [Fact]
    public void ADocumentsControlsAreWrittenTheirHandlers()
    {
        const string settings = """
            {
              "abyssScene": 1,
              "ui": { "class": "SettingsView" },
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "Music", "parent": 0, "components": { "Node": {}, "Checkbox": {} } },
                { "id": 3, "name": "Volume", "parent": 0, "components": { "bevy_ui_widgets::slider::Slider": {}, "SliderValue": { "0": 0.5 } } },
                { "id": 4, "name": "Name", "parent": 0, "components": { "UiTextField": { "value": "Hero" } } },
                { "id": 5, "name": "Ok", "parent": 0, "components": { "Button": {}, "Checkbox": {} } },
                { "id": 6, "name": "Quality", "parent": 0, "components": { "Node": {}, "UiDropdown": { "picked": 1 } } },
                { "id": 7, "name": "Age", "parent": 0, "components": { "Node": {}, "UiNumberField": { "value": 30.0 } } }
              ]
            }
            """;
        const string code = """
            namespace Space.Game;

            partial class SettingsView
            {
                private readonly System.Collections.Generic.List<string> _heard = [];

                partial void OnMusicToggled(bool on) => _heard.Add($"Music:{on}");

                partial void OnVolumeChanged(float value) => _heard.Add($"Volume:{value}");

                partial void OnVolumeChangeEnded(float value) => _heard.Add($"Ended:{value}");

                partial void OnNameChanged() => _heard.Add("Typed");

                partial void OnNameSubmitted(string text) => _heard.Add($"Submitted:[{text}]");

                partial void OnQualityChanged(int index) => _heard.Add($"Quality:{index}");

                partial void OnAgeChanged(double value) => _heard.Add($"Age:{value}");

                partial void OnAgeSubmitted(double value) => _heard.Add($"AgeSubmitted:{value}");

                partial void OnCancel() => _heard.Add("Cancel");

                public static string Heard()
                {
                    var view = new SettingsView();
                    view.Dispatch(0x2, Abyss.Core.UiEventKind.Toggled, 1f);
                    view.Dispatch(0x2, Abyss.Core.UiEventKind.Clicked, 0f);
                    view.Dispatch(0x3, Abyss.Core.UiEventKind.Changed, 0.25f);
                    view.Dispatch(0x3, Abyss.Core.UiEventKind.ChangeEnded, 0.5f);
                    view.Dispatch(0x3, Abyss.Core.UiEventKind.Toggled, 1f);
                    view.Dispatch(0x4, Abyss.Core.UiEventKind.TextChanged, 0f);
                    view.Dispatch(0x4, Abyss.Core.UiEventKind.Submitted, 0f);
                    view.Dispatch(0x6, Abyss.Core.UiEventKind.Changed, 2f);
                    view.Dispatch(0x6, Abyss.Core.UiEventKind.Clicked, 0f);
                    view.Dispatch(0x7, Abyss.Core.UiEventKind.Changed, 31f);
                    view.Dispatch(0x7, Abyss.Core.UiEventKind.TextChanged, 0f);
                    view.Dispatch(0x7, Abyss.Core.UiEventKind.Submitted, 31f);
                    view.Dispatch(0x1, Abyss.Core.UiEventKind.Canceled, 0f);
                    view.Dispatch(0x2, Abyss.Core.UiEventKind.Toggled, 0f);
                    return string.Join(",", view._heard);
                }
            }

            internal static class Program
            {
                private static int Main(string[] args) => AbyssGame.Run(args);
            }
            """;
        const string path = @"C:\Game\assets\ui\settings.ui";
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            code,
            [(path, settings), (path + ".abyss", $$"""{ "version": 1, "guid": "{{MenuGuid}}" }""")]);

        Assert.Empty(diagnostics);
        string[] handlers = [.. Lines(generated).Where(line => line.StartsWith("partial void On", StringComparison.Ordinal))];
        Assert.Equal(
            [
                "partial void OnMusicToggled(bool on);",
                "partial void OnVolumeChanged(float value);",
                "partial void OnVolumeChangeEnded(float value);",
                "partial void OnNameChanged();",
                "partial void OnNameSubmitted(string text);",
                "partial void OnOkClicked();",
                "partial void OnOkPressed();",
                "partial void OnQualityChanged(int index);",
                "partial void OnAgeChanged(double value);",
                "partial void OnAgeSubmitted(double value);",
                "partial void OnShown();",
                "partial void OnHidden();",
                "partial void OnCancel();",
            ],
            handlers);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

        using var image = new MemoryStream();
        Assert.True(output.Emit(image).Success);
        var context = new System.Runtime.Loader.AssemblyLoadContext("ui-generator-controls", isCollectible: true);
        try
        {
            System.Reflection.Assembly game = context.LoadFromStream(new MemoryStream(image.ToArray()));
            object? heard = game.GetType("Space.Game.SettingsView")!.GetMethod("Heard")!.Invoke(null, null);
            // A number field's handlers read its number, not the event's float: none, for a class
            // shown nowhere.
            Assert.Equal("Music:True,Volume:0.25,Ended:0.5,Typed,Submitted:[],Quality:2,Age:0,AgeSubmitted:0,Cancel,Music:False", heard);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// A template placed in a document is written the template's class, found by the identity the
    /// document names it by - wherever it has moved since - or by its path, and heard there rather
    /// than here: no handler for it, a button though it is. One whose document is none of the game's
    /// is an element, heard here.
    /// </summary>
    [Fact]
    public void ATemplatePlacedInADocumentIsWrittenItsClass()
    {
        const string levels = """
            {
              "abyssScene": 1,
              "ui": { "class": "LevelsView" },
              "assets": [
                { "name": "level-button", "kind": "prefab", "path": "ui/moved since.ui", "guid": "5E771A6B-0C3F-4D8E-9A2B-7C41D6F0E913" },
                { "name": "badge", "kind": "prefab", "path": "ui/parts/badge.ui" },
                { "name": "ghost", "kind": "prefab", "path": "ui/ghost.ui" }
              ],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "Level 1", "parent": 0, "prefab": "level-button", "components": { "Text": { "0": "Level 1" }, "Button": {} } },
                { "id": 3, "name": "Badge", "parent": 0, "prefab": "badge" },
                { "id": 4, "name": "Ghost", "parent": 0, "prefab": "ghost", "components": { "Button": {} } }
              ]
            }
            """;
        const string button = """{ "abyssScene": 1, "ui": { "class": "LevelButtonView" }, "entities": [{ "id": 7, "name": "Level", "components": { "Button": {} } }] }""";
        const string badge = """{ "abyssScene": 1, "entities": [{ "id": 8, "name": "Badge", "components": { "Node": {} } }] }""";
        const string code = """
            namespace Space.Game;

            partial class LevelsView
            {
                internal LevelButtonView First => Level1;

                internal BadgeView Placed => Badge;

                partial void OnGhostClicked() { }
            }

            partial class LevelButtonView
            {
                partial void OnLevelClicked() { }
            }

            internal static class Program
            {
                private static int Main(string[] args) => AbyssGame.Run(args);
            }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            code,
            [
                (@"C:\Game\assets\ui\levels.ui", levels),
                (@"C:\Game\assets\ui\levels.ui.abyss", $$"""{ "version": 1, "guid": "{{MenuGuid}}" }"""),
                (@"C:\Game\assets\ui\level-button.ui", button),
                (@"C:\Game\assets\ui\level-button.ui.abyss", """{ "version": 1, "guid": "5e771a6b0c3f4d8e9a2b7c41d6f0e913" }"""),
                (@"C:\Game\assets\ui\parts\badge.ui", badge),
                (@"C:\Game\assets\ui\parts\badge.ui.abyss", """{ "version": 1, "guid": "00000000000000000000000000000002" }"""),
            ]);

        Assert.Empty(diagnostics);
        Assert.Contains("public global::Space.Game.LevelButtonView Level1 => Template<global::Space.Game.LevelButtonView>(0x2UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Space.Game.BadgeView Badge => Template<global::Space.Game.BadgeView>(0x3UL);", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement Ghost => Element(0x4UL);", generated, StringComparison.Ordinal);
        string[] cases = [.. Lines(generated).Where(line => line.StartsWith("case ", StringComparison.Ordinal))];
        Assert.Equal(["case 0x7UL:", "case 0x4UL:"], cases);
        Assert.DoesNotContain("OnLevel1Clicked", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
    }

    /// <summary>
    /// A document's class the game declares in a namespace of its own has its half written there, a
    /// handler it implements heard; a template placed in another document is that namespace's class,
    /// and each is registered there. A class the game has not declared yet is in its namespace.
    /// </summary>
    [Fact]
    public void AClassTheGameDeclaresInAnotherNamespaceIsWrittenThere()
    {
        const string levels = """{ "abyssScene": 1, "ui": { "class": "LevelsView" }, "assets": [{ "name": "level-button", "kind": "prefab", "path": "ui/level-button.ui" }], "entities": [{ "id": 1, "name": "Screen", "components": { "Node": {} } }, { "id": 2, "name": "Level 1", "parent": 0, "prefab": "level-button" }] }""";
        const string button = """{ "abyssScene": 1, "ui": { "class": "LevelButtonView" }, "entities": [{ "id": 7, "name": "Level", "components": { "Button": {} } }] }""";
        const string code = """
            namespace Space.Game.UI
            {
                partial class MainMenuView
                {
                    partial void OnPlayClicked() { }
                }
            }

            namespace Space.Game.UI.Parts
            {
                partial class LevelButtonView
                {
                    partial void OnLevelClicked() { }
                }
            }

            namespace Space.Game
            {
                internal static class Program
                {
                    private static int Main(string[] args) => AbyssGame.Run(args);
                }
            }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            code,
            [
                (MenuPath, Menu),
                (MenuPath + ".abyss", MenuSidecar),
                (@"C:\Game\assets\ui\levels.ui", levels),
                (@"C:\Game\assets\ui\levels.ui.abyss", """{ "version": 1, "guid": "00000000000000000000000000000001" }"""),
                (@"C:\Game\assets\ui\level-button.ui", button),
                (@"C:\Game\assets\ui\level-button.ui.abyss", """{ "version": 1, "guid": "00000000000000000000000000000002" }"""),
            ]);

        Assert.Empty(diagnostics);
        string text = generated.ReplaceLineEndings("\n");
        Assert.Contains("namespace Space.Game.UI;\n\n/// <summary>The UI document C:/Game/assets/ui/main menu.ui", text, StringComparison.Ordinal);
        Assert.Contains("namespace Space.Game.UI.Parts;\n\n/// <summary>The UI document C:/Game/assets/ui/level-button.ui", text, StringComparison.Ordinal);
        Assert.Contains("namespace Space.Game;\n\n/// <summary>The UI document C:/Game/assets/ui/levels.ui", text, StringComparison.Ordinal);
        Assert.Contains("public global::Space.Game.UI.Parts.LevelButtonView Level1 => Template<global::Space.Game.UI.Parts.LevelButtonView>(0x2UL);", generated, StringComparison.Ordinal);
        Assert.Contains("static () => new global::Space.Game.UI.MainMenuView());", generated, StringComparison.Ordinal);
        Assert.Contains("static () => new global::Space.Game.UI.Parts.LevelButtonView());", generated, StringComparison.Ordinal);
        Assert.Contains("static () => new global::Space.Game.LevelsView());", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>
    /// A document's class that does not end in View is refused, saying what to call it, and written all
    /// the same, so the game's half fails the build on that alone; a class named for its file ends in
    /// View once, the file's name ending in it or not.
    /// </summary>
    [Fact]
    public void AClassThatDoesNotEndInViewIsRefused()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            """
            namespace Space.Game;
            partial class Credits { partial void OnBackClicked() { } }
            internal static class Program { private static int Main(string[] args) => AbyssGame.Run(args); }
            """,
            [
                (@"C:\Game\assets\ui\credits.ui", """{ "ui": { "class": "Credits" }, "entities": [{ "id": 9, "name": "Back", "components": { "Button": {} } }] }"""),
                (@"C:\Game\assets\ui\credits.ui.abyss", """{ "guid": "00000000000000000000000000000001" }"""),
                (@"C:\Game\assets\ui\score view.ui", """{ "entities": [{ "id": 4, "name": "Points", "components": { "Text": {} } }] }"""),
                (@"C:\Game\assets\ui\score view.ui.abyss", """{ "guid": "00000000000000000000000000000002" }"""),
                (@"C:\Game\assets\ui\lives.ui", """{ "entities": [{ "id": 5, "name": "Hearts", "components": { "Text": {} } }] }"""),
                (@"C:\Game\assets\ui\lives.ui.abyss", """{ "guid": "00000000000000000000000000000003" }"""),
            ]);

        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal(("ABYSS056", DiagnosticSeverity.Error, "credits.ui"), (said.Id, said.Severity, Path.GetFileName(said.Location.GetLineSpan().Path.Replace('\\', '/'))));
        Assert.Contains("Credits does not end in View, as every UI document's class does: name it CreditsView", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("partial class Credits : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.Contains("partial class ScoreView : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.Contains("partial class LivesView : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>A document's class the game declares partial in two namespaces is said, naming both, for the half cannot tell which is its own.</summary>
    [Fact]
    public void AClassDeclaredInTwoNamespacesIsSaid()
    {
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Run(
            """
            namespace Space.Game.UI { partial class MainMenuView { } }
            namespace Space.Game.Data { partial class MainMenuView { } }
            namespace Space.Game { internal static class Program { private static int Main(string[] args) => AbyssGame.Run(args); } }
            """,
            [(MenuPath, Menu), (MenuPath + ".abyss", MenuSidecar)]);

        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal(("ABYSS055", DiagnosticSeverity.Error), (said.Id, said.Severity));
        Assert.Contains("MainMenuView is declared partial in Space.Game.Data, Space.Game.UI", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>A click handler misspelt - or left behind by its element renamed - implements nothing the document declared, which does not compile.</summary>
    [Fact]
    public void AMisspeltHandlerIsACompileError()
    {
        (Compilation output, _, _) = Run(
            """
            namespace Space.Game;

            partial class MainMenuView
            {
                partial void OnPlayClick() { }
            }

            internal static class Program
            {
                private static int Main(string[] args) => AbyssGame.Run(args);
            }
            """,
            [(MenuPath, Menu), (MenuPath + ".abyss", MenuSidecar)]);

        Assert.Contains(output.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0759" && diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("OnPlayClick", StringComparison.Ordinal));
    }

    /// <summary>
    /// A document that names no class is named for its file; one that is not a document is said so and
    /// written nothing; two naming one class are refused for the second; and one with no identity yet
    /// is written but not registered, and said so.
    /// </summary>
    [Fact]
    public void WhatADocumentCannotBeIsSaid()
    {
        const string Unnamed = """{ "abyssScene": 1, "entities": [{ "id": 5, "name": "Health", "components": { "Text": {} } }] }""";
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            "namespace Space.Game; internal static class Program { private static int Main(string[] args) => AbyssGame.Run(args); }",
            [
                (@"C:\Game\assets\ui\hud.ui", Unnamed),
                (@"C:\Game\assets\ui\hud.ui.abyss", """{ "guid": "00000000000000000000000000000001" }"""),
                (@"C:\Game\assets\ui\broken.ui", "{ \"entities\": "),
                (@"C:\Game\assets\ui\empty.ui", """{ "abyssScene": 1, "entities": [] }"""),
                (@"C:\Game\assets\ui\other menu.ui", Menu),
                (MenuPath, Menu),
                (MenuPath + ".abyss", MenuSidecar),
                (@"C:\Game\assets\ui\pause.ui", """{ "ui": { "class": "PauseView" }, "entities": [{ "id": 9, "name": "Back", "components": { "Button": {} } }] }"""),
            ]);

        Assert.Contains("partial class HudView : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.UiElement Health => Element(0x5UL);", generated, StringComparison.Ordinal);
        Assert.Contains("AssetGuid.Parse(\"00000000000000000000000000000001\"), static () => new global::Space.Game.HudView());", generated, StringComparison.Ordinal);
        Assert.Contains("partial class PauseView : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("new global::Space.Game.PauseView()", generated, StringComparison.Ordinal);
        Assert.Single(Lines(generated), line => line.StartsWith("partial class MainMenuView", StringComparison.Ordinal));
        Assert.Contains("new global::Space.Game.MainMenuView()", generated, StringComparison.Ordinal);

        Assert.Equal(
            [
                ("ABYSS023", "broken.ui"),
                ("ABYSS023", "empty.ui"),
                ("ABYSS024", "other menu.ui"),
                ("ABYSS025", "pause.ui"),
            ],
            diagnostics.Select(diagnostic => (diagnostic.Id, Path.GetFileName(diagnostic.Location.GetLineSpan().Path.Replace('\\', '/')))).OrderBy(found => found.Item1).ThenBy(found => found.Item2));
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>
    /// Two elements with one id, as a file edited by hand or merged can have, are said so, since the
    /// class finds one element for both; and it is written all the same.
    /// </summary>
    [Fact]
    public void TwoElementsWithOneIdAreSaid()
    {
        const string Twice = """
            { "abyssScene": 1, "entities": [
              { "id": 5, "name": "Hud" },
              { "id": 6, "name": "Fade", "parent": 0 },
              { "id": 6, "name": "Boss", "parent": 0 },
              { "id": 7, "name": "Line", "parent": 0 },
              { "id": 7, "parent": 0 }
            ] }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            "namespace Space.Game; internal static class Program { private static int Main(string[] args) => AbyssGame.Run(args); }",
            [
                (@"C:\Game\assets\ui\hud.ui", Twice),
                (@"C:\Game\assets\ui\hud.ui.abyss", """{ "guid": "00000000000000000000000000000001" }"""),
            ]);

        Assert.Equal(
            [
                "'Fade' and 'Boss' are both element 6, so the class finds one element for both: write another id for one of them in the file",
                "'Line' and an element with no name are both element 7, so the class finds one element for both: write another id for one of them in the file",
            ],
            diagnostics.Select(diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.All(diagnostics, diagnostic => Assert.Equal(
            ("ABYSS033", DiagnosticSeverity.Warning, "hud.ui"),
            (diagnostic.Id, diagnostic.Severity, Path.GetFileName(diagnostic.Location.GetLineSpan().Path.Replace('\\', '/')))));
        Assert.Contains("public global::Abyss.Core.UiElement Boss => Element(0x6UL);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>
    /// A package's documents have their classes in its namespace as a game's do, registered by its
    /// <c>AbyssPackage</c>, which the game's registration calls, and not by an <c>AbyssGame</c>.
    /// </summary>
    [Fact]
    public void APackagesDocumentsAreRegisteredByItsAbyssPackage()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            "namespace Space.Game; internal static class Uses { }",
            [(MenuPath, Menu), (MenuPath + ".abyss", MenuSidecar)],
            isGame: false,
            isPackage: true);

        Assert.Empty(diagnostics);
        Assert.Contains("partial class MainMenuView : global::Abyss.Core.UiView", generated, StringComparison.Ordinal);
        Assert.Contains("namespace Space.Game;\n\nstatic partial class AbyssPackage\n{\n    static partial void RegisterUi(global::Abyss.Core.World world)", generated.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains($"AssetGuid.Parse(\"{MenuGuid}\"), static () => new global::Space.Game.MainMenuView());", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("AbyssGame", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>A project that does not say it is a game is written nothing for its documents.</summary>
    [Fact]
    public void WhatIsNotAGameIsWrittenNothing()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            "namespace Space.Game; internal static class Uses { }",
            [(MenuPath, Menu), (MenuPath + ".abyss", MenuSidecar)],
            isGame: false);

        Assert.Empty(diagnostics);
        Assert.Equal(string.Empty, generated);
    }

    private static IEnumerable<string> Lines(string text) => text.Split('\n').Select(line => line.Trim());

    /// <summary>Runs the game's generator and the documents' over the source and files, as a game's build does.</summary>
    private static (Compilation Output, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Run(
        string source,
        IReadOnlyList<(string Path, string Text)> files,
        bool isGame = true,
        bool isPackage = false)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "UiGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(isGame ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game" };
        if (isGame)
        {
            global["build_property.AbyssGame"] = "true";
        }

        if (isPackage)
        {
            global["build_property.AbyssPackage"] = "true";
            global["build_property.AbyssPackageId"] = "space.game";
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(
                [new GameGenerator().AsSourceGenerator(), new UiGenerator().AsSourceGenerator()],
                [.. files.Select(file => (AdditionalText)new File(file.Path, file.Text))],
                optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single(result => result.Generator.GetGeneratorType() == typeof(UiGenerator));
        return (output, string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())), run.Diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.UiView).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class File(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
