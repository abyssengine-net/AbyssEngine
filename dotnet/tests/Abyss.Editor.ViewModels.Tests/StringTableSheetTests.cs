using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A string table as a spreadsheet for translators: written a row an entry and a plural form, read
/// back whatever separates its cells, planned into the table by identity then key, and the strings
/// pseudo-localization shows.
/// </summary>
public sealed class StringTableSheetTests
{
    private const string General = """
        { "abyssStrings": 1, "nextId": 5, "entries": {
          "Hello": { "id": 1, "note": "Title screen", "text": { "en": "Hello", "ru": "Привет" } },
          "Quote": { "id": 2, "text": { "en": "Say \"hi\", then go\non" } },
          "Points": { "id": 3, "plural": "count", "note": "Score line", "text": {
            "en": { "one": "{count} point", "other": "{count} points" },
            "ru": { "one": "{count} очко", "few": "{count} очка", "many": "{count} очков", "other": "{count} очков" } } },
          "Done": { "id": 4, "text": { "en": "Done", "ru": "Готово" } } } }
        """;

    private static readonly string[] Languages = ["en", "ru"];

    /// <summary>
    /// A table is written a row an entry, a string with a count a row for each form either language
    /// takes, its notes where asked, a cell with a separator, a quote or a line quoted; separated by
    /// semicolons or tabs where asked; and only the entries a language is missing a text of.
    /// </summary>
    [Fact]
    public void ATableIsWrittenAsTheSheetShowsIt()
    {
        StringTable table = StringTable.Parse(General);
        Assert.Equal(
            "Id,Key,Form,Note,en,ru\r\n" +
            "1,Hello,,Title screen,Hello,Привет\r\n" +
            "2,Quote,,,\"Say \"\"hi\"\", then go\non\",\r\n" +
            "3,Points,one,Score line,{count} point,{count} очко\r\n" +
            "3,Points,few,,,{count} очка\r\n" +
            "3,Points,many,,,{count} очков\r\n" +
            "3,Points,other,,{count} points,{count} очков\r\n" +
            "4,Done,,,Done,Готово\r\n",
            StringTableSheet.Write(table, Languages, SheetSeparator.Comma, SheetRows.All, notes: true));

        Assert.Equal(
            "Id;Key;Form;en;ru\r\n" +
            "2;Quote;;\"Say \"\"hi\"\", then go\non\";\r\n",
            StringTableSheet.Write(table, Languages, SheetSeparator.Semicolon, SheetRows.Missing, notes: false));

        Assert.StartsWith("Id\tKey\tForm\ten\tru\r\n1\tHello\t\tHello\tПривет\r\n", StringTableSheet.Write(table, Languages, SheetSeparator.Tab, SheetRows.All, notes: false), StringComparison.Ordinal);
        Assert.Equal((".csv", ".csv", ".tsv"), (StringTableSheet.ExtensionOf(SheetSeparator.Comma), StringTableSheet.ExtensionOf(SheetSeparator.Semicolon), StringTableSheet.ExtensionOf(SheetSeparator.Tab)));

        string file = Path.Combine(Path.GetTempPath(), $"abyss-sheet-{Guid.NewGuid():N}.csv");
        try
        {
            StringTableSheet.Save(file, "Id,Key\r\n");
            Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'I'], File.ReadAllBytes(file).Take(4));
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// A sheet is read back separated by whichever of a comma, a semicolon or a tab its first line
    /// has most of, a quoted cell holding separators, doubled quotes and lines, a line ended either
    /// way and the last with none; the byte-order mark left out; and what it writes reads back as it was.
    /// </summary>
    [Fact]
    public void ASheetIsReadWhateverSeparatesIt()
    {
        Assert.Equal(
            [["Id", "Key", "en"], ["1", "A, b", "say \"x\"\nnext"], ["2", "B", ""]],
            StringTableSheet.Read("﻿Id,Key,en\r\n1,\"A, b\",\"say \"\"x\"\"\r\nnext\"\n2,B,"));
        Assert.Equal([["Id", "Key", "en"], ["1", "A,b", "x;y"]], StringTableSheet.Read("Id;Key;en\n1;A,b;\"x;y\"\n"));
        Assert.Equal([["Id", "Key"], ["1", "A;b,c"]], StringTableSheet.Read("Id\tKey\n1\tA;b,c"));
        Assert.Empty(StringTableSheet.Read(string.Empty));

        StringTable table = StringTable.Parse(General);
        string written = StringTableSheet.Write(table, Languages, SheetSeparator.Semicolon, SheetRows.All, notes: true);
        SheetImport same = StringTableSheet.Plan(table, StringTableSheet.Read(written), Languages);
        Assert.False(same.Changes);
        Assert.Empty(same.Unmatched);
        Assert.Equal(table.ToJson(), same.Table.ToJson());
    }

    /// <summary>
    /// Read into a table, a row finds its entry by identity, a key renamed since included, or by key
    /// where there is no Id column; a cell with words sets its text, an empty one leaves it, a form a
    /// language does not take is left out; a note is set; a row matching nothing, or a plain row for a
    /// string with a count, is said once; a column of a language the game does not have is said, and
    /// one of no language left out; no entry is made or taken away; and a sheet with neither an Id nor
    /// a Key column, or nothing in it, is refused.
    /// </summary>
    [Fact]
    public void ASheetIsPlannedIntoItsTable()
    {
        StringTable table = StringTable.Parse(General);
        table.FindId(1)!.Key = "Greeting";
        string sheet = """
            Id,Key,Form,Note,Context note,en,ru,fr
            1,Hello,,Shown first,a remark,,Здравствуйте,Bonjour
            3,Points,one,,,,{count} балл,
            3,Points,two,,,,{count} двойка,
            ,Shop.Sale,,,,Sale,Распродажа,
            ,Shop.Sale,,,,Sale,Распродажа,
            3,Points,,,,,просто,
            4,Done,,,,Finished,,
            """;
        SheetImport plan = StringTableSheet.Plan(table, StringTableSheet.Read(sheet), Languages);
        Assert.True(plan.Changes);
        Assert.Equal(("Здравствуйте", "Hello", "Shown first"), (plan.Table.FindId(1)!.Texts["ru"], plan.Table.FindId(1)!.Texts["en"], plan.Table.FindId(1)!.Note));
        Assert.Equal("{count} балл", plan.Table.FindId(3)!.Forms["ru"][PluralCategory.One]);
        Assert.False(plan.Table.FindId(3)!.Forms["ru"].ContainsKey(PluralCategory.Two));
        Assert.Equal("Finished", plan.Table.FindId(4)!.Texts["en"]);
        Assert.Equal(("Готово", 4), (plan.Table.FindId(4)!.Texts["ru"], plan.Table.Entries.Count));
        Assert.Equal(new Dictionary<string, int> { ["en"] = 1, ["ru"] = 2 }, plan.Texts);
        Assert.Equal(1, plan.Notes);
        Assert.Equal(["Shop.Sale", "Points"], plan.Unmatched);
        Assert.Equal(["fr"], plan.Unknown);
        Assert.Equal("Привет", table.FindId(1)!.Texts["ru"]);

        SheetImport byKey = StringTableSheet.Plan(table, StringTableSheet.Read("Key;ru\nDone;Сделано\nGreeting;Хай"), Languages);
        Assert.Equal(("Сделано", "Хай"), (byKey.Table.FindId(4)!.Texts["ru"], byKey.Table.FindId(1)!.Texts["ru"]));

        Assert.Throws<FormatException>(() => StringTableSheet.Plan(table, StringTableSheet.Read("Form,en\n,x"), Languages));
        Assert.Throws<FormatException>(() => StringTableSheet.Plan(table, [], Languages));
    }

    /// <summary>
    /// Pseudo-localization accents a string's letters, a third as long again in dots, in brackets, an
    /// argument kept as it is; words of no Latin letters are lengthened and bracketed alone.
    /// </summary>
    [Fact]
    public void PseudoLocalizationAccentsAndLengthens()
    {
        Assert.Equal("[Šéţţîñĝš···]", StringTableSheet.Pseudo("Settings"));
        Assert.Equal("[{count} pöîñţš··]", StringTableSheet.Pseudo("{count} points"));
        Assert.Equal("[Привет··]", StringTableSheet.Pseudo("Привет"));
        Assert.Equal("[·]", StringTableSheet.Pseudo(string.Empty));
    }

    /// <summary>
    /// Pseudo RTL marks a string right to left and overrides its letters' direction, the override ended
    /// round each argument's place so what fills it reads as it is; a brace written twice is a brace.
    /// </summary>
    [Fact]
    public void PseudoRightToLeftMarksAStringRightToLeft()
    {
        Assert.Equal("‏‮Settings‬", StringTableSheet.PseudoRightToLeft("Settings"));
        Assert.Equal("‏‮Score: ‬{score}‮ points‬", StringTableSheet.PseudoRightToLeft("Score: {score} points"));
        Assert.Equal("‏‮{{a}} ‬{b}‮‬", StringTableSheet.PseudoRightToLeft("{{a}} {b}"));
        Assert.Equal("‏‮‬", StringTableSheet.PseudoRightToLeft(string.Empty));
    }
}
