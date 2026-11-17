using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// Reading and writing a component field as a number.
/// </summary>
/// <remarks>
/// <b>This is what lets a tool edit a component it has never heard of.</b> The engine describes
/// ten number kinds and a flag, and an entity it only reads; a panel that can read and write any
/// of them as a double needs no case per
/// component, no generated editor and no mirror of anybody's struct. What it costs is the
/// rounding, which is why the round trip is part of the contract rather than an implementation
/// detail — anything comparing what it wrote against what the world reports has to compare against
/// what the kind can actually hold.
/// </remarks>
public sealed class FieldCodecTests
{
    private static double Through(FieldKind kind, double value)
    {
        Span<byte> bytes = stackalloc byte[8];
        Span<byte> slot = bytes[..kind.SizeOf()];
        kind.Encode(value, slot);
        return kind.Decode(slot).Number;
    }

    /// <summary>Every kind carries a small whole number unharmed.</summary>
    [Theory]
    [InlineData(FieldKind.F32)]
    [InlineData(FieldKind.F64)]
    [InlineData(FieldKind.I32)]
    [InlineData(FieldKind.U32)]
    [InlineData(FieldKind.I64)]
    [InlineData(FieldKind.U64)]
    [InlineData(FieldKind.U8)]
    [InlineData(FieldKind.I8)]
    [InlineData(FieldKind.I16)]
    [InlineData(FieldKind.U16)]
    public void EveryKindCarriesASmallNumber(FieldKind kind)
    {
        Assert.Equal(7, Through(kind, 7));
        Assert.Equal(0, Through(kind, 0));
    }

    /// <summary>A float keeps what a float can keep, and says so.</summary>
    [Fact]
    public void AFloatRoundsAndTheRoundingIsKnowable()
    {
        double stored = Through(FieldKind.F32, 0.1);

        Assert.NotEqual(0.1, stored);
        Assert.Equal((float)0.1, (float)stored);
        Assert.Equal(stored, FieldKind.F32.Roundtrip(0.1));
    }

    /// <summary>A double keeps everything.</summary>
    [Fact]
    public void ADoubleKeepsWhatItIsGiven()
    {
        Assert.Equal(0.1, Through(FieldKind.F64, 0.1));
        Assert.Equal(0.1, FieldKind.F64.Roundtrip(0.1));
    }

    /// <summary>An integer truncates towards zero, and the round trip agrees.</summary>
    [Fact]
    public void AnIntegerTruncates()
    {
        Assert.Equal(3, Through(FieldKind.I32, 3.7));
        Assert.Equal(-3, Through(FieldKind.I32, -3.7));
        Assert.Equal(3, FieldKind.I32.Roundtrip(3.7));
    }

    /// <summary>
    /// An integer clamps rather than wrapping, at both ends.
    /// </summary>
    /// <remarks>
    /// A drag that went one pixel too far and wrapped a counter to its minimum would be a
    /// memorable bug, and casting a double past an integer's range is undefined in C and
    /// saturating in .NET — neither of which is a decision a person editing a value made.
    /// </remarks>
    [Fact]
    public void AnIntegerClampsRatherThanWrapping()
    {
        Assert.Equal(int.MaxValue, Through(FieldKind.I32, 1e30));
        Assert.Equal(int.MinValue, Through(FieldKind.I32, -1e30));
        Assert.Equal(0, Through(FieldKind.U32, -5));
        Assert.Equal(255, Through(FieldKind.U8, 900));
        Assert.Equal(0, Through(FieldKind.U8, -1));
    }

    /// <summary>
    /// An sbyte, a short and a ushort are as wide as C# keeps them, little end first, and clamp at
    /// their own ends: an sbyte's -5 is the one byte C# writes for it, and 200 is 127.
    /// </summary>
    [Theory]
    [InlineData(FieldKind.I8, 1, sbyte.MinValue, sbyte.MaxValue)]
    [InlineData(FieldKind.I16, 2, short.MinValue, short.MaxValue)]
    [InlineData(FieldKind.U16, 2, ushort.MinValue, ushort.MaxValue)]
    public void ASmallWholeNumberIsItsOwnWidth(FieldKind kind, int size, double least, double most)
    {
        Assert.Equal(size, kind.SizeOf());
        Assert.Equal(most, Through(kind, most));
        Assert.Equal(least, Through(kind, least));
        Assert.Equal(most, Through(kind, most + 1));
        Assert.Equal(least, Through(kind, least - 1));
        Assert.Equal(most, Through(kind, 1e30));
        Assert.Equal(least, Through(kind, -1e30));
        Assert.Equal(least == 0 ? 0 : -5, Through(kind, -5));
        Assert.True(kind.Decode(Bytes(kind, 7)).IsWhole);
    }

    /// <summary>Each small kind reads the bytes C# itself writes for one.</summary>
    [Fact]
    public void ASmallWholeNumberReadsAsCSharpWritesIt()
    {
        Assert.Equal(-5, FieldKind.I8.Decode([unchecked((byte)(sbyte)-5)]).ToInt64());
        Assert.Equal(-1234, FieldKind.I16.Decode(BitConverter.GetBytes((short)-1234)).ToInt64());
        Assert.Equal(60000UL, FieldKind.U16.Decode(BitConverter.GetBytes((ushort)60000)).ToUInt64());

        Assert.Equal(BitConverter.GetBytes((short)-1234), Bytes(FieldKind.I16, -1234));
        Assert.Equal(BitConverter.GetBytes((ushort)60000), Bytes(FieldKind.U16, 60000));
        Assert.Equal([unchecked((byte)(sbyte)-5)], Bytes(FieldKind.I8, -5));
        Assert.Equal(typeof(sbyte), FieldKind.I8.ClrType());
        Assert.Equal(typeof(short), FieldKind.I16.ClrType());
        Assert.Equal(typeof(ushort), FieldKind.U16.ClrType());
    }

    private static byte[] Bytes(FieldKind kind, double value)
    {
        byte[] bytes = new byte[kind.SizeOf()];
        kind.Encode(value, bytes);
        return bytes;
    }

    /// <summary>A boolean is zero or one, and anything else is true.</summary>
    [Fact]
    public void ABooleanIsZeroOrOne()
    {
        Assert.Equal(1, Through(FieldKind.Bool, 1));
        Assert.Equal(1, Through(FieldKind.Bool, 0.5));
        Assert.Equal(0, Through(FieldKind.Bool, 0));
    }

    /// <summary>
    /// A 64-bit integer stops being exact past what a double can hold, which is a real limit.
    /// </summary>
    /// <remarks>
    /// Recorded rather than hidden: 2^53 + 1 cannot be represented as a double, so a counter that
    /// large shown in a numeric control is the nearest value it can be. Anything needing to edit
    /// one exactly needs a path that is not a number box.
    /// </remarks>
    [Fact]
    public void ALargeIntegerLosesPrecision()
    {
        const long Large = (1L << 53) + 1;

        Assert.NotEqual(Large, (long)Through(FieldKind.I64, Large));
        Assert.Equal(1L << 53, (long)Through(FieldKind.I64, Large));
    }

    /// <summary>An unknown kind is refused rather than guessed at.</summary>
    [Fact]
    public void AnUnknownKindIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((FieldKind)99).Roundtrip(1));
    }
}
