using System.Buffers.Binary;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// A test's videos: the header of an MP4, written box by box, with no samples - all the engine and the
/// editor read of a video before its decoder does, so no test needs a real movie or a tool to make one.
/// </summary>
internal static class TestMovies
{
    /// <summary>
    /// An MP4 <paramref name="seconds"/> long with a sound track named each of <paramref name="tracks"/>, in English,
    /// the first playing by default.
    /// </summary>
    public static byte[] Header(double seconds, params string[] tracks)
    {
        uint length = (uint)(seconds * 1000);

        // mvhd, version 0: its flags, two times, the time scale and the duration, then the rest of its 100 bytes.
        byte[] movie = Box("mvhd", Words(0, 0, 0, 1000, length), new byte[80]);
        List<byte> trak = [];
        for (int at = 0; at < tracks.Length; at++)
        {
            // tkhd, version 0, enabled for the first: its flags, two times, the track's id, a reserved word and the
            // duration, then the rest of its 84 bytes.
            byte[] header = Box("tkhd", Words(at == 0 ? 1u : 0u, 0, 0, (uint)at + 1, 0, length), new byte[60]);

            // mdhd, version 0: its flags, two times, the time scale and the duration, then "eng" as three letters of
            // 5 bits each, from 0x60.
            int english = (('e' - 0x60) << 10) | (('n' - 0x60) << 5) | ('g' - 0x60);
            byte[] media = Box("mdhd", Words(0, 0, 0, 1000, length), [(byte)(english >> 8), (byte)english, 0, 0]);

            // hdlr: its flags, a reserved word, the sound handler, 12 reserved bytes and its name.
            byte[] handler = Box("hdlr", Words(0, 0), "soun"u8.ToArray(), new byte[12], [.. Encoding.UTF8.GetBytes(tracks[at]), 0]);
            trak.AddRange(Box("trak", header, Box("mdia", media, handler)));
        }

        return [.. Box("ftyp", "isom"u8.ToArray(), Words(0)), .. Box("moov", movie, [.. trak])];
    }

    private static byte[] Box(string kind, params byte[][] parts)
    {
        byte[] box = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(kind), .. parts.SelectMany(part => part)];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        return box;
    }

    private static byte[] Words(params uint[] words)
    {
        byte[] bytes = new byte[words.Length * 4];
        for (int at = 0; at < words.Length; at++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at * 4), words[at]);
        }

        return bytes;
    }
}
