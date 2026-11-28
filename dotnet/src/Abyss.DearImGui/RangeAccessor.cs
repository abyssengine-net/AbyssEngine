using System.Runtime.CompilerServices;
using System.Text;

namespace Abyss.DearImGui;

/// <summary>A struct's array field through the struct's wrapper: <c>Count</c> elements of <typeparamref name="T"/> from <c>Data</c>, each by reference.</summary>
public readonly unsafe struct RangeAccessor<T>
    where T : struct
{
    /// <summary>Where the first element is.</summary>
    public readonly void* Data;

    /// <summary>How many elements there are.</summary>
    public readonly int Count;

    /// <summary>The <paramref name="count"/> elements from <paramref name="data"/>.</summary>
    public RangeAccessor(nint data, int count)
        : this(data.ToPointer(), count)
    {
    }

    /// <summary>The <paramref name="count"/> elements from <paramref name="data"/>.</summary>
    public RangeAccessor(void* data, int count)
    {
        Data = data;
        Count = count;
    }

    /// <summary>The element at <paramref name="index"/>, by reference.</summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is before the first element or past the last.</exception>
    public ref T this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
            {
                throw new IndexOutOfRangeException();
            }

            return ref Unsafe.AsRef<T>((byte*)Data + (Unsafe.SizeOf<T>() * index));
        }
    }
}

/// <summary>What a struct's array field of text holds.</summary>
public static class RangeAccessorExtensions
{
    /// <summary>The ASCII text <paramref name="range"/> holds, every byte of it.</summary>
    public static unsafe string GetStringASCII(this RangeAccessor<byte> range) => Encoding.ASCII.GetString((byte*)range.Data, range.Count);
}

/// <summary>A struct's field of text through the struct's wrapper, the library's bytes up to the first zero.</summary>
public readonly unsafe struct NullTerminatedString
{
    /// <summary>Where the text's first byte is.</summary>
    public readonly byte* Data;

    /// <summary>The text from <paramref name="data"/> to its first zero.</summary>
    public NullTerminatedString(byte* data) => Data = data;

    /// <summary>The text, as ASCII.</summary>
    public override string ToString()
    {
        int length = 0;
        while (Data[length] != 0)
        {
            length++;
        }

        return Encoding.ASCII.GetString(Data, length);
    }

    /// <summary>The text, as ASCII.</summary>
    public static implicit operator string(NullTerminatedString text) => text.ToString();
}

/// <summary>A struct's array field of pointers through the struct's wrapper: <c>Count</c> pointers from <c>Data</c>, each as <typeparamref name="T"/>, the wrapper of what it points at.</summary>
public readonly unsafe struct RangePtrAccessor<T>
    where T : struct
{
    /// <summary>Where the first pointer is.</summary>
    public readonly void* Data;

    /// <summary>How many pointers there are.</summary>
    public readonly int Count;

    /// <summary>The <paramref name="count"/> pointers from <paramref name="data"/>.</summary>
    public RangePtrAccessor(void* data, int count)
    {
        Data = data;
        Count = count;
    }

    /// <summary>The pointer at <paramref name="index"/>, wrapped.</summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is before the first pointer or past the last.</exception>
    public T this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
            {
                throw new IndexOutOfRangeException();
            }

            return Unsafe.Read<T>((byte*)Data + (sizeof(void*) * index));
        }
    }
}
