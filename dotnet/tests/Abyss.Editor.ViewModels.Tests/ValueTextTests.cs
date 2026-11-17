using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What a value box shows, and what typing into it does.
/// </summary>
/// <remarks>
/// A float holding 6.3 is really holding 6.30000019073486, and an inspector that showed that would
/// be unreadable — the digits carrying the meaning lost among the digits carrying the
/// representation. So the box shortens what it shows. The thing to be careful about is that
/// shortening the display must not shorten the value, and that text which is not a number must not
/// become one.
/// </remarks>
public sealed class ValueTextTests
{
    private const ulong Entity = 0x1_0000_0001;

    private static FieldValueViewModel Only(double value, FieldKind kind = FieldKind.F32)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Described(7, "Thing", 8, Snapshots.Field("amount", 0, value, kind))]));

        return inspector.Components[0].Fields[0].Values[0];
    }

    /// <summary>A float's representation noise is not shown.</summary>
    [Fact]
    public void AFloatIsShownShort()
    {
        Assert.Equal("6.3", Only((float)6.3).Text);
        Assert.Equal("-7.2", Only((float)-7.2).Text);
        Assert.Equal("1", Only(1).Text);
        Assert.Equal("0", Only(0).Text);
    }

    /// <summary>Shortening the display does not shorten the value.</summary>
    [Fact]
    public void TheValueKeepsWhatTheWorldSaid()
    {
        double exact = (float)6.3;
        FieldValueViewModel value = Only(exact);

        Assert.Equal("6.3", value.Text);
        Assert.Equal(exact, value.Value);
        Assert.NotEqual(6.3, value.Value);
    }

    /// <summary>Typing a number edits the value.</summary>
    [Fact]
    public void TypingANumberEdits()
    {
        FieldValueViewModel value = Only(1);

        value.Text = "20";

        Assert.Equal(20, value.Value);
        Assert.True(value.Held);
    }

    /// <summary>
    /// Text that is not a number changes nothing.
    /// </summary>
    /// <remarks>
    /// A box being typed into passes through "-", "1." and "" on the way to "-1.5". Each of those
    /// would parse as zero under a careless reading, and a write of zero into a live world is not
    /// something a person can see coming or easily undo.
    /// </remarks>
    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("  ")]
    [InlineData("twelve")]
    [InlineData("1,5")]
    public void TextThatIsNotANumberIsRefused(string text)
    {
        FieldValueViewModel value = Only(4);

        value.Text = text;

        Assert.Equal(4, value.Value);
        Assert.False(value.Held);
    }

    /// <summary>
    /// A box left showing text that is not a number is put right by the next capture.
    /// </summary>
    /// <remarks>
    /// Found by typing into the real thing. Refusing the edit is only half the job: the control is
    /// in the middle of pushing the property when the refusal happens, and a toolkit ignores a
    /// notification raised from inside that push rather than risk a loop. For a value nothing else
    /// writes — a spin speed, say — the box would then sit there showing <c>1.00a7</c> for ever.
    /// </remarks>
    [Fact]
    public void ARefusedEditIsPutRightByTheNextCapture()
    {
        var inspector = new InspectorViewModel();
        void Capture(long sequence) => inspector.Apply(Snapshots.Of(
            sequence,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Described(7, "Thing", 8, Snapshots.Field("amount", 0, 4))]));

        Capture(1);
        FieldValueViewModel value = inspector.Components[0].Fields[0].Values[0];

        var announced = new List<string>();
        value.PropertyChanged += (_, e) => announced.Add(e.PropertyName ?? string.Empty);

        value.Text = "1.00a7";
        announced.Clear();

        // The same value as before, so nothing about the world has changed — and the box still
        // has to be told.
        Capture(2);

        Assert.Contains("Text", announced);
        Assert.Equal("4", value.Text);
    }

    /// <summary>A partial number a person is still typing is refused, then accepted when finished.</summary>
    [Fact]
    public void AHalfTypedNumberSettles()
    {
        FieldValueViewModel value = Only(4);

        value.Text = "-";
        value.Text = "-1.";
        value.Text = "-1.5";

        Assert.Equal(-1.5, value.Value);
    }
}
