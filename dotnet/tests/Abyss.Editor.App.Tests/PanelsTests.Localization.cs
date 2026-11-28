using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Localization window and Project Settings' Localization, as the editor shows them: the window
/// closed at first, a tab beside the Logs, offering to localize a game that is not; its tables, a
/// cell typed into and kept as it is let go of, an entry added and named; and the page's languages,
/// one added from the engine's known ones by a search.
/// </summary>
public sealed partial class PanelsTests
{
    private const string MenuStrings = """
        { "abyssStrings": 1, "nextId": 2, "entries": {
          "Play": { "id": 1, "text": { "en": "Play" } }
        } }
        """;

    /// <summary>An editor with a project holding a string table, localized in English and Russian where asked, and its panels.</summary>
    private static (EditorViewModel Editor, Panels Panels, Folders Folder) Localized(GuiRuntime gui, bool localized)
    {
        var folder = new Folders("localization/");
        File.WriteAllText(Path.Combine(folder.Root, "localization", "menu.strings"), MenuStrings);
        EditorViewModel editor = Editor();
        editor.Project.Scan(folder.Root);
        editor.Localization.Open(folder.Home);
        if (localized)
        {
            editor.Localization.SetEnabled(true);
            editor.Localization.AddLanguage("ru");
        }

        var panels = new Panels(editor);
        Settle(gui, panels);
        return (editor, panels, folder);
    }

    private static Vector2 LocalizationItem(Panels panels, string key) => Center(Assert.NotNull(panels.PlaceOfLocalizationItem(key)));

    /// <summary>The window opens as a tab beside the Logs; a game not localized is offered to be, which a click does, in English.</summary>
    [Fact]
    public void TheLocalizationWindowLocalizesAGame()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Folders folder) = Localized(gui, localized: false);
        using (folder)
        {
            Assert.False(panels.IsOpen(Panels.LocalizationPanel));
            panels.Show(Panels.LocalizationPanel);
            Settle(gui, panels);
            Assert.Equal(panels.DockOf(Panels.Logs), panels.DockOf(Panels.LocalizationPanel));
            Assert.Equal($"{Icons.Translate} Localization###Localization", Panels.Label(Panels.LocalizationPanel));

            Click(gui, panels, LocalizationItem(panels, "localize"));
            Assert.True(editor.Localization.Enabled);
            Assert.True(LocalizationSettings.Read(folder.Home).Localized);
            Assert.NotNull(panels.PlaceOfLocalizationItem("table:Menu"));
        }
    }

    /// <summary>
    /// The window opens on the project's table; a cell clicked, typed into and let go of by Enter is
    /// the table's; an entry added has its name typed, kept by Enter; a string table double-clicked
    /// in the Project panel opens the window on it.
    /// </summary>
    [Fact]
    public void ATableIsTypedIntoInTheWindow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Folders folder) = Localized(gui, localized: true);
        using (folder)
        {
            panels.Show(Panels.LocalizationPanel);
            Settle(gui, panels);
            Assert.Equal("localization/menu.strings", editor.Localization.OpenPath);

            Click(gui, panels, LocalizationItem(panels, "cell:Play:ru"));
            Type(gui, panels, "Играть");
            Assert.False(editor.Localization.Table!.Find("Play")!.Texts.ContainsKey("ru"), "nothing until it is let go of");
            Press(gui, panels, Key.Enter);
            Assert.Equal("Играть", editor.Localization.Table!.Find("Play")!.Texts["ru"]);
            Assert.Equal("Играть", StringTable.Parse(File.ReadAllText(Path.Combine(folder.Root, "localization", "menu.strings"))).Find("Play")!.Texts["ru"]);

            Click(gui, panels, LocalizationItem(panels, "add-entry"));
            Assert.NotNull(editor.Localization.Table!.Find("NewEntry"));
            Type(gui, panels, "Quit");
            Press(gui, panels, Key.Enter);
            Assert.Null(editor.Localization.Table!.Find("NewEntry"));
            Assert.Equal(2u, editor.Localization.Table!.Find("Quit")!.Id);
            Assert.NotNull(panels.PlaceOfLocalizationItem("cell:Quit:en"));

            panels.Close(Panels.LocalizationPanel);
            Settle(gui, panels);
            Assert.False(panels.IsOpen(Panels.LocalizationPanel));
            editor.Project.RequestAction(editor.Project.Entries.OfType<AssetEntryViewModel>().Single(entry => entry.IsStringTable));
            Settle(gui, panels);
            Assert.True(panels.IsShowing(Panels.LocalizationPanel));
        }
    }

    /// <summary>
    /// Project Settings' Localization lists the game's languages; Add Language searched for Russian by
    /// its own name adds it; and a game not localized shows its tick alone.
    /// </summary>
    [Fact]
    public void ALanguageIsAddedFromTheSettingsPage()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Folders folder) = Localized(gui, localized: false);
        using (folder)
        {
            panels.OpenProjectSettings(ProjectSettingsViewModel.LocalizationCategory);
            Settle(gui, panels);
            Assert.True(panels.SettingsPlaces.ContainsKey("localize"));
            Assert.False(panels.SettingsPlaces.ContainsKey("add-language"));

            Click(gui, panels, Middle(panels.SettingsPlaces["localize"]));
            Assert.True(editor.Localization.Enabled);
            Assert.True(panels.SettingsPlaces.ContainsKey("language:en"));

            Click(gui, panels, Middle(panels.SettingsPlaces["add-language"]));
            Type(gui, panels, "Русск");
            Assert.True(panels.SettingsPlaces.ContainsKey("add:ru"));
            Assert.False(panels.SettingsPlaces.ContainsKey("add:de"));
            Click(gui, panels, Middle(panels.SettingsPlaces["add:ru"]));
            Assert.Equal(["en", "ru"], editor.Localization.Languages.Select(language => language.Code));
            Assert.True(panels.SettingsPlaces.ContainsKey("language:ru"));
        }
    }

    /// <summary>
    /// The Game panel's row has the language the game plays in after the size it is drawn at, only
    /// where the game is localized: the game's own choice at first, and a language picked from it
    /// kept in the project's cache folder.
    /// </summary>
    [Fact]
    public void TheGamePanelPicksTheLanguageTheGamePlaysIn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Folders folder) = Localized(gui, localized: false);
        using (folder)
        {
            panels.Show(Panels.Game);
            Settle(gui, panels);
            Assert.Contains("GameSize", panels.ToolButtons.Keys);
            Assert.DoesNotContain("GameLanguage", panels.ToolButtons.Keys);

            editor.Localization.SetEnabled(true);
            editor.Localization.AddLanguage("ru");
            editor.Localization.AddLanguage("pt-BR");
            Settle(gui, panels);
            (_, Vector2 rotated) = panels.ToolButtons["GameSize:Rotate"];
            (Vector2 picker, _) = panels.ToolButtons["GameLanguage"];
            Assert.True(picker.X > rotated.X, "the language is not after the size");
            Assert.Null(editor.Localization.PlayIn);

            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage"]));
            Settle(gui, panels);
            Assert.Contains("GameLanguage:Choice", panels.ToolButtons.Keys);

            // A row as wide as a long name, its English name and its code, two ems apart.
            ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
            float Wide(string text) => face.CalcTextSizeA(face.FontSize * ImGui.GetIO().FontGlobalScale, float.MaxValue, 0f, text).X;
            (Vector2 rowMin, Vector2 rowMax) = panels.ToolButtons["GameLanguage:pt-BR"];
            Assert.True(rowMax.X - rowMin.X >= Wide("Português (Brasil)") + (2f * 15f) + Wide("Portuguese (Brazil)   pt-BR"), $"the row is {rowMax.X - rowMin.X} wide");
            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage:ru"]));
            Settle(gui, panels);
            Assert.Equal("ru", editor.Localization.PlayIn?.Code);
            Assert.True(File.Exists(Path.Combine(folder.Home, "cache", LocalizationViewModel.PlayInFile)));

            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage"]));
            Settle(gui, panels);
            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage:Choice"]));
            Settle(gui, panels);
            Assert.Null(editor.Localization.PlayIn);

            // Last, Pseudo, the default's strings accented, kept as a language picked is.
            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage"]));
            Settle(gui, panels);
            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage:Pseudo"]));
            Settle(gui, panels);
            Assert.True(editor.Localization.PlayPseudo);
            Assert.Contains("pseudo", File.ReadAllText(Path.Combine(folder.Home, "cache", LocalizationViewModel.PlayInFile)), StringComparison.Ordinal);

            // And after it Pseudo RTL, the game shown right to left.
            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage"]));
            Settle(gui, panels);
            Assert.True(panels.ToolButtons["GameLanguage:PseudoRtl"].Min.Y > panels.ToolButtons["GameLanguage:Pseudo"].Max.Y - 1f);
            Click(gui, panels, Middle(panels.ToolButtons["GameLanguage:PseudoRtl"]));
            Settle(gui, panels);
            Assert.True(editor.Localization.PlayPseudoRightToLeft && !editor.Localization.PlayPseudo);
            Assert.Contains("pseudo-rtl", File.ReadAllText(Path.Combine(folder.Home, "cache", LocalizationViewModel.PlayInFile)), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A language is named by its own name where the editor's fonts have its letters, Arabic's and
    /// Hebrew's as they read, else by its English one, so no language's name is drawn as missing
    /// glyphs' boxes: without the fallbacks, every script past Latin, Greek and Cyrillic is English,
    /// and with Noto's, those the editor cannot shape, Hindi's and Tamil's, still are.
    /// </summary>
    [Fact]
    public void ALanguageIsNamedAsTheEditorCanWriteIt()
    {
        using (World bare = Painting())
        using (GuiRuntime plain = Start(bare))
        {
            Settle(plain, new Panels(Editor()));
            Assert.Equal(["Arabic", "Hebrew", "Thai"], new[] { "ar", "he", "th" }.Select(code => Panels.NameOf(Language.Of(code))));
            Assert.False(GuiRuntime.Draws(Language.Of("ar").NativeName));
        }

        using World world = Painting();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = FontPath,
            IconFontPath = IconFontPath,
            FontSize = 15f,
            FallbackFonts = EditorFonts.Noto(Path.Combine(AppContext.BaseDirectory, "assets")),
        });
        Settle(gui, new Panels(Editor()));

        Assert.Equal(("Русский", "Deutsch", "Ελληνικά"), (Panels.NameOf(Language.Of("ru")), Panels.NameOf(Language.Of("de")), Panels.NameOf(Language.Of("el"))));
        foreach (string code in new[] { "ar", "he", "fa", "th", "hy", "ka", "am" })
        {
            Assert.Equal(TextOrder.Visual(Language.Of(code).NativeName), Panels.NameOf(Language.Of(code)));
        }

        Assert.NotEqual(Language.Of("ar").NativeName, Panels.NameOf(Language.Of("ar")));
        Assert.Equal(["Japanese", "Hindi", "Tamil"], new[] { "ja", "hi", "ta" }.Select(code => Panels.NameOf(Language.Of(code))));
        Assert.All(Language.Known, language => Assert.True(GuiRuntime.Draws(Panels.NameOf(language)), language.Code));
    }

    /// <summary>
    /// Export's menu has what separates the cells, which rows go and where they are written, its
    /// choices kept with the layout; spreadsheets given to Import are said before they are applied,
    /// then applied; and the window has no Notes of its own: Project Settings' Notes for Translators,
    /// the project's, shows its Note column.
    /// </summary>
    [Fact]
    public void TheWindowShowsNotesExportsAndImports()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Folders folder) = Localized(gui, localized: true);
        using (folder)
        {
            panels.Show(Panels.LocalizationPanel);
            Settle(gui, panels);
            Click(gui, panels, LocalizationItem(panels, "export"));
            Settle(gui, panels);
            foreach (string item in new[] { "export-separator", "export-rows", "export-table", "export-all" })
            {
                Assert.NotNull(panels.PlaceOfLocalizationItem(item));
            }

            Click(gui, panels, LocalizationItem(panels, "cell:Play:en"));
            Settle(gui, panels);
            Assert.Null(panels.PlaceOfLocalizationItem("export-table"));
            Press(gui, panels, Key.Escape);
            Settle(gui, panels);
            string sheet = Path.Combine(folder.Home, "menu.csv");
            File.WriteAllText(sheet, "Id,Key,ru\n1,Play,Играть\n");
            panels.SheetsChosen([sheet]);
            Settle(gui, panels);
            Assert.NotNull(panels.PlaceOfLocalizationItem("import-cancel"));
            Click(gui, panels, LocalizationItem(panels, "import-apply"));
            Settle(gui, panels);
            Assert.Equal("Играть", editor.Localization.Table!.Find("Play")!.Texts["ru"]);
            Assert.Null(panels.PlaceOfLocalizationItem("import-apply"));

            Assert.Null(panels.PlaceOfLocalizationItem("note:Play"));
            Assert.Null(panels.PlaceOfLocalizationItem("notes"));
            OnEdit(gui, panels, "Edit/Project Settings...");
            Click(gui, panels, Middle(panels.SettingsPlaces["category:" + ProjectSettingsViewModel.LocalizationCategory]));
            Click(gui, panels, Middle(panels.SettingsPlaces["translator-notes"]));
            Settle(gui, panels);
            Assert.True(LocalizationSettings.Read(folder.Home).Notes);
            Assert.NotNull(panels.PlaceOfLocalizationItem("note:Play"));

            // The digits a game writes in, after what a missing string shows.
            Assert.True(panels.SettingsPlaces["digits"].Min.Y > panels.SettingsPlaces["missing-strings"].Max.Y - 1f);
        }
    }

    /// <summary>How spreadsheets are exported is kept with the layout, this computer's, and read back.</summary>
    [Fact]
    public void HowSpreadsheetsAreExportedIsKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");
        try
        {
            var panels = new Panels(Editor());
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                panels.SheetSeparator = SheetSeparator.Semicolon;
                panels.SheetRows = SheetRows.Missing;
                panels.Layout.Changed();
                Settle(gui, panels);
            }

            Assert.Contains("SheetSeparator=Semicolon", File.ReadAllLines(file));
            var again = new Panels(Editor());
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                Assert.Equal((SheetSeparator.Semicolon, SheetRows.Missing), (again.SheetSeparator, again.SheetRows));
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// An element's Text is localized from its Inspector: Localize, at the row's end while the game is
    /// localized, makes an entry of the element's words, named for the element, which it then says in
    /// the language shown, a row naming it; the document keeps its own words; one undo takes back the
    /// entry and the element's string together; and Stop Localizing gives it its words back.
    /// </summary>
    [Fact]
    public void AnElementsTextIsLocalizedFromItsInspector()
    {
        const string titled = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "Title", "parent": 0, "components": { "Node": {}, "Text": { "0": "My Game" } } }
              ]
            }
            """;
        using var folder = new Folders("ui/", "localization/");
        File.WriteAllText(Path.Combine(folder.Root, "localization", "menu.strings"), MenuStrings);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: titled);
        editor.Localization.Open(folder.Home);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id;
        editor.Hierarchy.Reveal(title);
        Shown(editor, gui, panels);

        LocalizedTextRow Row() => Assert.IsType<LocalizedTextRow>(Assert.Single(Assert.Single(editor.Inspector.Sections, section => section.Title == "Text").Rows!));
        string Says() => world.Ui.ElementOf(title).Text;
        string Kept() => world.ChoicesIn(title, world.ComponentByName("Text")!.Value)["0"];
        Assert.Null(Row().Key);
        Assert.Null(panels.PlaceOfInspectorItem("localize"));

        editor.Localization.SetEnabled(true);
        editor.Localization.AddLanguage("ru");
        Shown(editor, gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize"))));
        Settle(gui, panels);
        // Its name, Title, the element's, finds no entry: Play is not listed, and the entry is to be made.
        Assert.NotNull(panels.PlaceOfInspectorItem("localize:name"));
        Assert.Null(panels.PlaceOfInspectorItem("localize:entry:Play"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize:confirm"))));
        Shown(editor, gui, panels);

        Assert.Equal("Menu.Title", Row().Key?.Name);
        Assert.Equal("My Game", editor.Localization.EntriesOf("localization/menu.strings").Single(entry => entry.Key == "Title").Texts["en"]);
        Assert.NotNull(panels.PlaceOfInspectorItem("localized-string"));

        // Said in Russian once the table has it and the Game panel shows Russian. The draft is no
        // element any system meets, the canvas drawing a copy of it: it keeps its words, and so does
        // its file.
        editor.Localization.OpenTable("localization/menu.strings");
        uint id = editor.Localization.EntriesOf("localization/menu.strings").Single(entry => entry.Key == "Title").Id;
        editor.Localization.SetText(id, "ru", "Моя игра");
        editor.Localization.SetPlayIn(Language.Of("ru"));
        Shown(editor, gui, panels);
        for (int frame = 0; frame < 200 && !world.RunBevyFrame(); frame++)
        {
            Thread.Sleep(5);
        }

        Assert.Equal(("My Game", "\"My Game\""), (Says(), Kept()));
        Assert.Equal(("Моя игра", "Моя игра"), (editor.Localization.Says(Row().Key!.Value), world.Localization.Text(Row().Key!.Value)));

        // Back past the Russian, the Game panel's pick and the Localize: no entry, and its own words.
        editor.History.Undo.Execute(null);
        editor.History.Undo.Execute(null);
        Shown(editor, gui, panels);
        Assert.Null(Row().Key);
        Assert.DoesNotContain(editor.Localization.EntriesOf("localization/menu.strings"), entry => entry.Key == "Title");
        Assert.Equal("My Game", Says());

        editor.History.Redo.Execute(null);
        Shown(editor, gui, panels);
        Assert.Equal("Menu.Title", Row().Key?.Name);

        // Another string picked, and undone back to the one it said, not to its own words.
        Assert.Null(editor.Localize(Row().Picked, "localization/menu.strings", "Play", string.Empty));
        Shown(editor, gui, panels);
        Assert.Equal(("Menu.Play", "Play"), (Row().Key?.Name, Says()));
        editor.History.Undo.Execute(null);
        Shown(editor, gui, panels);
        Assert.Equal(("Menu.Title", "My Game"), (Row().Key?.Name, Says()));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize:stop"))));
        Shown(editor, gui, panels);
        Assert.Null(Row().Key);
        Assert.Equal("My Game", Says());
    }

    /// <summary>
    /// A field naming a string of the game's is a slot: a click opens Localize, whose Make Entry makes an
    /// entry named for the field, saying nothing yet, and puts it in the field as one change; an entry
    /// the table has is picked by its row; the slot says the string by its name; None empties it.
    /// </summary>
    [Fact]
    public void AFieldNamingAStringIsASlotItIsPickedIn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        using var folder = new Folders("localization/");
        File.WriteAllText(Path.Combine(folder.Root, "localization", "menu.strings"), MenuStrings);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Localization.Open(folder.Home);
        AssetGuid table = editor.Project.Database.IdOf("localization/menu.strings");

        void Show(LocalizedString said)
        {
            editor.Select(2);
            List<EntitySnapshot> tree = Tree();
            var plaque = new ComponentSnapshot(
                new ComponentId(9),
                "Plaque",
                32,
                true,
                true,
                [new FieldSnapshot("Size", 0, FieldKind.F32, [2]), new FieldSnapshot("Caption", 8, FieldKind.U64, [FieldValue.Whole(said.Low), FieldValue.Whole(said.High), FieldValue.Whole(said.IsNone ? 0u : said.Entry)])],
                Hints: [new FieldHint("Caption") { Localized = true }]);
            editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [plaque], null));
            Settle(gui, panels);
        }

        LocalizedString Said(Change change)
        {
            FieldEdit[] edits = [.. Assert.IsType<ManyChange>(change).Changes.OfType<FieldChange>().Select(field => field.After)];
            Assert.Equal([8, 16, 24], edits.Select(edit => edit.Offset));
            return new LocalizedString(edits[0].Value.ToUInt64(), edits[1].Value.ToUInt64(), edits[2].Value.ToUInt64());
        }

        Show(LocalizedString.None);
        List<Change> changes = Changes(editor);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("string-slot:Caption"))));
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfInspectorItem("localize:stop"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize:confirm"))));
        Settle(gui, panels);
        uint made = editor.Localization.EntriesOf("localization/menu.strings").Single(entry => entry.Key == "Caption").Id;
        Assert.Equal(new LocalizedString(table, made), Said(Assert.Single(changes)));
        Assert.Single(Assert.IsType<ManyChange>(changes[0]).Changes.OfType<LocalizationChange>());

        // An entry the table has, picked by its row once its name is typed.
        Show(new LocalizedString(table, made));
        Assert.Equal("Menu.Caption", editor.Localization.KeyOf(new LocalizedString(table, made))?.Name);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("string-slot:Caption"))));
        Settle(gui, panels);
        Chord(gui, panels, Key.A);
        Type(gui, panels, "Pla");
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize:entry:Play"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize:confirm"))));
        Settle(gui, panels);
        // The same table: only its entry's number changes, and nothing is made.
        FieldEdit entry = Assert.IsType<FieldChange>(changes[1]).After;
        Assert.Equal((24, 1UL), (entry.Offset, entry.Value.ToUInt64()));

        Show(new LocalizedString(table, 1));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("string-slot:Caption"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localize:stop"))));
        Settle(gui, panels);
        Assert.Equal(LocalizedString.None, Said(changes[2]));
    }

    /// <summary>An entry's name is made from the first of the element's name and text that gives one code can say.</summary>
    [Fact]
    public void AnEntrysNameIsMadeFromTheElements()
    {
        Assert.Equal("PlayButton", Panels.EntryNameFrom("Play button", "Play"));
        Assert.Equal("MyGame", Panels.EntryNameFrom("", "my game!"));
        Assert.Equal("Привет", Panels.EntryNameFrom("привет"));
        Assert.Equal("NewEntry", Panels.EntryNameFrom("1st", "  ", null));
    }
}
