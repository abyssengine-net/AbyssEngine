namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Arabic and Hebrew as Dear ImGui is given them: Arabic's letters joined in the forms Unicode
/// encodes, and a line in the order it is seen, by the Unicode Bidirectional Algorithm.
/// </summary>
public sealed class TextOrderTests
{
    private static string Of(params int[] codes) => new([.. codes.Select(code => (char)code)]);

    /// <summary>
    /// A word is its letters each in the form for where it stands, a medial between two that join, and
    /// is turned round to be drawn left to right: <c>مرحبا</c>, meem initial, reh final, hah initial
    /// after a letter that does not join on, beh medial, alef final.
    /// </summary>
    [Fact]
    public void AnArabicWordIsJoinedAndTurnedRound()
    {
        Assert.Equal(Of(0xFE8E, 0xFE92, 0xFEA3, 0xFEAE, 0xFEE3), TextOrder.Visual("مرحبا"));

        // Persian's own letters, from Presentation Forms-A: keheh initial, teh medial, alef final,
        // beh alone after alef, which does not join on.
        Assert.Equal(Of(0xFE8F, 0xFE8E, 0xFE98, 0xFB90), TextOrder.Visual("کتاب"));
    }

    /// <summary>Lam then alef is their one letter, alone or joined to the letter before; the letter after stands apart.</summary>
    [Fact]
    public void LamAndAlefAreOneLetter()
    {
        Assert.Equal(Of(0xFEFB), TextOrder.Visual("لا"));
        Assert.Equal(Of(0xFEE1, 0xFEFC, 0xFEB3), TextOrder.Visual("سلام"));
    }

    /// <summary>
    /// Numbers read left to right inside right-to-left text, European digits and Arabic ones alike;
    /// a word of English keeps its order, and goes where the line's direction puts it.
    /// </summary>
    [Fact]
    public void NumbersAndEnglishKeepTheirOrder()
    {
        Assert.Equal("123 " + Of(0x05DD, 0x05D5, 0x05DC, 0x05E9), TextOrder.Visual("שלום 123"));
        Assert.Equal(Of(0x0661, 0x0662, 0x0663, 0x0020, 0xFEA9, 0xFEAA, 0xFECB), TextOrder.Visual("عدد ١٢٣"));

        string store = Of(0xFEAE, 0xFEA0, 0xFE98, 0xFEE3);
        Assert.Equal(store + " Steam", TextOrder.Visual("Steam متجر", rightToLeft: true));
        Assert.Equal("Steam " + store, TextOrder.Visual("Steam متجر"));
    }

    /// <summary>
    /// A bracket right to left is drawn mirrored, so it still opens where the text starts; a mark
    /// stays after its letter, which Dear ImGui draws it over; and the invisible direction marks are
    /// left out, as the editor's fonts would draw each as a box.
    /// </summary>
    [Fact]
    public void BracketsMirrorMarksFollowAndControlsGo()
    {
        Assert.Equal("(" + Of(0x05DD, 0x05D5, 0x05DC, 0x05E9) + ")", TextOrder.Visual("(שלום)"));
        Assert.Equal(Of(0x05DC, 0x05E9, 0x05B8), TextOrder.Visual(Of(0x05E9, 0x05B8, 0x05DC)));
        Assert.Equal("abc", TextOrder.Visual(Of(0x200F) + "abc"));
    }

    /// <summary>
    /// Text with nothing right to left in it is given back as it is, the same string; a line reads
    /// right to left by its first letter with a direction.
    /// </summary>
    [Fact]
    public void OtherTextIsLeftAsItIs()
    {
        const string Russian = "Hello, мир 42";
        Assert.False(TextOrder.NeedsOrder(Russian));
        Assert.Same(Russian, TextOrder.Visual(Russian));

        Assert.True(TextOrder.IsRightToLeft("123 שלום"));
        Assert.False(TextOrder.IsRightToLeft("abc שלום"));
        Assert.False(TextOrder.IsRightToLeft("123"));
    }

    /// <summary>
    /// The order is UAX #9's, as Unicode's own conformance data has it (BidiTest.txt, Unicode 17):
    /// a sample of its lines with no embeddings, each a run of classes, with the line's direction
    /// and the order its characters are seen in.
    /// </summary>
    [Theory]
    [InlineData("L WS R R", false, "0 1 3 2")]
    [InlineData("L WS R R", true, "3 2 1 0")]
    [InlineData("AL EN CS EN", true, "1 2 3 0")]
    [InlineData("L R EN", false, "0 2 1")]
    [InlineData("L R EN", true, "2 1 0")]
    [InlineData("R NSM L", false, "1 0 2")]
    [InlineData("R S L", true, "2 1 0")]
    [InlineData("AN CS EN", false, "0 1 2")]
    [InlineData("R WS R", false, "2 1 0")]
    [InlineData("R ET EN", false, "1 2 0")]
    [InlineData("L WS L", true, "0 1 2")]
    public void TheOrderIsUnicodes(string classes, bool rightToLeft, string seen)
    {
        var representative = new Dictionary<string, char>
        {
            ["L"] = 'a', ["R"] = (char)0x05D0, ["AL"] = (char)0x0627, ["EN"] = '1', ["ES"] = '+', ["ET"] = '$',
            ["AN"] = (char)0x0660, ["CS"] = ',', ["NSM"] = (char)0x0300, ["S"] = '\t', ["WS"] = ' ', ["ON"] = '!',
        };
        string text = new([.. classes.Split(' ').Select(name => representative[name])]);
        Assert.Equal(seen, string.Join(' ', TextOrder.Order(text, rightToLeft, marksAfterLetters: false).Select(each => each.At)));
    }
}
