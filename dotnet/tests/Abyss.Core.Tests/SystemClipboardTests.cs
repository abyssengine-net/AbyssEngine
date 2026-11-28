namespace Abyss.Core.Tests;

/// <summary>
/// The platform's clipboard, reached through the engine.
/// </summary>
/// <remarks>
/// Nothing here writes to it: a test that did would take the place of whatever the person running
/// it had copied. The driven editor copies and pastes through it; the engine's own tests read it
/// across the boundary, and see a text that is not UTF-8 refused before it is asked anything.
/// </remarks>
public sealed class SystemClipboardTests
{
    /// <summary>Null is not a text, and is refused before the clipboard is asked anything.</summary>
    [Fact]
    public void NullIsNotAText() => Assert.Throws<ArgumentNullException>(() => SystemClipboard.Text = null);

    /// <summary>
    /// Read, the clipboard is a text, or none, or refused - another program holding it, or no
    /// clipboard to reach - and never anything else.
    /// </summary>
    [Fact]
    public void TheClipboardIsReadAcrossTheBoundary()
    {
        try
        {
            string? text = SystemClipboard.Text;
            Assert.True(text is null || !text.Contains('\0'), "a text read whole, not cut short at its end");
        }
        catch (IOException refused)
        {
            Assert.StartsWith("the clipboard refused: ", refused.Message);
        }
    }
}
