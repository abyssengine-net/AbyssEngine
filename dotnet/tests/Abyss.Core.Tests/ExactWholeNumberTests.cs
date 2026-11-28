using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A game's component with whole numbers too big for a double to hold every one of.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Tally
{
    /// <summary>A signed one.</summary>
    public long Balance;

    /// <summary>One with no sign, past the largest signed one.</summary>
    public ulong Serial;
}

/// <summary>
/// A whole number is carried as the whole number it is - read, compared, written into a scene file
/// and back, and loaded - every one of a 64-bit one's bits, where a double past 2^53 skips some.
/// </summary>
public sealed class ExactWholeNumberTests
{
    /// <summary>2^53 + 1: the first whole number a double cannot hold.</summary>
    private const long PastDouble = (1L << 53) + 1;

    private static FieldValue Through(FieldKind kind, FieldValue value)
    {
        Span<byte> bytes = stackalloc byte[8];
        Span<byte> slot = bytes[..kind.SizeOf()];
        kind.Encode(value, slot);
        return kind.Decode(slot);
    }

    /// <summary>
    /// A 64-bit field keeps every bit of what it is given, at either end of its range and past where
    /// a double stops; a fraction is cut toward zero into a whole field, as it always was.
    /// </summary>
    [Fact]
    public void A64BitFieldKeepsEveryBit()
    {
        Assert.Equal(FieldValue.Whole(PastDouble), Through(FieldKind.I64, FieldValue.Whole(PastDouble)));
        Assert.Equal(PastDouble, Through(FieldKind.I64, FieldValue.Whole(PastDouble)).ToInt64());
        Assert.Equal(long.MinValue, Through(FieldKind.I64, FieldValue.Whole(long.MinValue)).ToInt64());
        Assert.Equal(ulong.MaxValue, Through(FieldKind.U64, FieldValue.Whole(ulong.MaxValue)).ToUInt64());
        Assert.Equal(ulong.MaxValue - 1, Through(FieldKind.U64, FieldValue.Whole(ulong.MaxValue - 1)).ToUInt64());

        Assert.Equal(5, Through(FieldKind.I32, 5.7).ToInt64());
        Assert.Equal(byte.MaxValue, Through(FieldKind.U8, FieldValue.Whole(300UL)).ToUInt64());
        Assert.Equal(0UL, Through(FieldKind.U64, FieldValue.Whole(-4L)).ToUInt64());
        Assert.Equal(0.1f, (float)Through(FieldKind.F32, 0.1).Number);
    }

    /// <summary>
    /// Two values are the same number exactly where both are whole, the sign minded, and as
    /// doubles where either is not; a whole one is written as all its digits.
    /// </summary>
    [Fact]
    public void AValueIsTheNumberItHolds()
    {
        Assert.Equal(FieldValue.Whole(5L), FieldValue.Of(5.0));
        Assert.Equal(FieldValue.Whole(5L), FieldValue.Whole(5UL));
        Assert.Equal(FieldValue.Of(5.0).GetHashCode(), FieldValue.Whole(5L).GetHashCode());
        Assert.NotEqual(FieldValue.Whole(PastDouble), FieldValue.Whole(PastDouble - 1));
        Assert.NotEqual(FieldValue.Whole(-1L), FieldValue.Whole(ulong.MaxValue));

        Assert.Equal("9007199254740993", FieldValue.Whole(PastDouble).ToString());
        Assert.Equal("18446744073709551615", FieldValue.Whole(ulong.MaxValue).ToString());
        Assert.Equal("0.1", FieldValue.Of(0.1).ToString());
        Assert.Equal(long.MaxValue, FieldValue.Whole(ulong.MaxValue).ToInt64());
        Assert.Equal(-7, FieldValue.Whole(ulong.MaxValue).ToInt64(-7, -7));
        Assert.Equal(-7, FieldValue.Whole(3UL).ToInt64(-7, -7));
        Assert.Equal(-1.0, FieldValue.Whole(-1L).Number);
        Assert.Equal("-5", FieldValue.Whole(-5L).ToString());
        Assert.Equal(0UL, FieldValue.Whole(long.MinValue).ToUInt64());
        Assert.True(FieldValue.Whole(3L).IsWhole);
        Assert.False(FieldValue.Of(3.0).IsWhole);
    }

    /// <summary>A scene file writes a whole number as its digits and reads it back as itself; a fraction is still a fraction.</summary>
    [Fact]
    public void AFileWritesAndReadsAWholeNumberExactly()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent
                {
                    Name = "Tally",
                    Fields =
                    [
                        new SceneField("Balance", [FieldValue.Whole(PastDouble)]),
                        new SceneField("Serial", [FieldValue.Whole(ulong.MaxValue)]),
                        new SceneField("Spread", [FieldValue.Whole(long.MinValue), 0.1]),
                    ],
                },
            ],
        });

        string json = SceneJson.ToJson(document);
        Assert.Contains("9007199254740993", json, StringComparison.Ordinal);
        Assert.Contains("18446744073709551615", json, StringComparison.Ordinal);

        SceneComponent read = SceneJson.Parse(json).Entities[0].Components[0];
        Assert.Equal(PastDouble, read.Fields[0].Values[0].ToInt64());
        Assert.Equal(ulong.MaxValue, read.Fields[1].Values[0].ToUInt64());
        Assert.Equal(long.MinValue, read.Fields[2].Values[0].ToInt64());
        Assert.False(read.Fields[2].Values[1].IsWhole);
        Assert.Equal(0.1, read.Fields[2].Values[1].Number);
    }

    /// <summary>A game's 64-bit fields saved in one world and loaded in another come back as every bit they were.</summary>
    [Fact]
    public void AGamesWholeNumbersSurviveASaveAndALoad()
    {
        SceneDocument document;
        using (World source = World.Create())
        {
            ComponentType<Tally> tally = Tally.Register(source);
            CommandBuffer commands = source.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(source.CreateArchetype(tally.Id), 1);
            batch.GetSpan<Tally>(0)[0] = new Tally { Balance = -PastDouble, Serial = ulong.MaxValue - 2 };
            ulong entity = batch.Entities[0];
            source.Apply(commands);

            document = SceneJson.Parse(SceneJson.ToJson(SceneFile.Capture(source, [entity]).Document));
        }

        using World target = World.Create();
        ComponentType<Tally> again = Tally.Register(target);
        SceneLoad load = SceneFile.Apply(target, document);

        var bytes = new byte[Marshal.SizeOf<Tally>()];
        target.ReadComponent(load.Entities[0], again.Id, bytes);
        Tally read = MemoryMarshal.Read<Tally>(bytes);

        Assert.Equal(-PastDouble, read.Balance);
        Assert.Equal(ulong.MaxValue - 2, read.Serial);
    }
}
