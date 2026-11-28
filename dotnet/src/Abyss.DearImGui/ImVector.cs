using System.Runtime.CompilerServices;

namespace Abyss.DearImGui;

/// <summary>
/// One of the library's vectors, whatever it holds: its count, its capacity and where its first
/// element is (imgui.h, <c>ImVector</c>). A struct's field of one is this; through the struct's
/// wrapper it is an <see cref="ImVector{T}"/> or an <see cref="ImPtrVector{T}"/> of its elements.
/// </summary>
public readonly unsafe struct ImVector
{
    /// <summary>How many elements it holds.</summary>
    public readonly int Size;

    /// <summary>How many it has room for.</summary>
    public readonly int Capacity;

    /// <summary>Where its first element is.</summary>
    public readonly nint Data;

    /// <summary>A vector of <paramref name="size"/> elements at <paramref name="data"/>, with room for <paramref name="capacity"/>.</summary>
    public ImVector(int size, int capacity, nint data)
    {
        Size = size;
        Capacity = capacity;
        Data = data;
    }

    /// <summary>The element at <paramref name="index"/>, taken as a <typeparamref name="T"/>, by reference.</summary>
    public ref T Ref<T>(int index) => ref Unsafe.AsRef<T>((byte*)Data + (index * Unsafe.SizeOf<T>()));

    /// <summary>Where the element at <paramref name="index"/> is, taken as a <typeparamref name="T"/>.</summary>
    public nint Address<T>(int index) => (nint)((byte*)Data + (index * Unsafe.SizeOf<T>()));
}

/// <summary>One of the library's vectors of <typeparamref name="T"/>, each element by reference.</summary>
public readonly unsafe struct ImVector<T>
{
    /// <summary>How many elements it holds.</summary>
    public readonly int Size;

    /// <summary>How many it has room for.</summary>
    public readonly int Capacity;

    /// <summary>Where its first element is.</summary>
    public readonly nint Data;

    /// <summary>The elements of <paramref name="vector"/>, taken as <typeparamref name="T"/>.</summary>
    public ImVector(ImVector vector)
    {
        Size = vector.Size;
        Capacity = vector.Capacity;
        Data = vector.Data;
    }

    /// <summary>A vector of <paramref name="size"/> elements at <paramref name="data"/>, with room for <paramref name="capacity"/>.</summary>
    public ImVector(int size, int capacity, nint data)
    {
        Size = size;
        Capacity = capacity;
        Data = data;
    }

    /// <summary>The element at <paramref name="index"/>, by reference.</summary>
    public ref T this[int index] => ref Unsafe.AsRef<T>((byte*)Data + (index * Unsafe.SizeOf<T>()));
}

/// <summary>
/// One of the library's vectors of structs, each element as its pointer's wrapper
/// (<typeparamref name="T"/>, <c>ImDrawCmdPtr</c> for a vector of <c>ImDrawCmd</c>), <c>stride</c>
/// bytes apart.
/// </summary>
public readonly unsafe struct ImPtrVector<T>
{
    /// <summary>How many elements it holds.</summary>
    public readonly int Size;

    /// <summary>How many it has room for.</summary>
    public readonly int Capacity;

    /// <summary>Where its first element is.</summary>
    public readonly nint Data;

    private readonly int _stride;

    /// <summary>The elements of <paramref name="vector"/>, each <paramref name="stride"/> bytes on from the one before.</summary>
    public ImPtrVector(ImVector vector, int stride)
        : this(vector.Size, vector.Capacity, vector.Data, stride)
    {
    }

    /// <summary>A vector of <paramref name="size"/> elements at <paramref name="data"/>, <paramref name="stride"/> bytes apart, with room for <paramref name="capacity"/>.</summary>
    public ImPtrVector(int size, int capacity, nint data, int stride)
    {
        Size = size;
        Capacity = capacity;
        Data = data;
        _stride = stride;
    }

    /// <summary>The element at <paramref name="index"/>, as the wrapper of a pointer to it.</summary>
    public T this[int index]
    {
        get
        {
            byte* address = (byte*)Data + (index * _stride);
            return Unsafe.Read<T>(&address);
        }
    }
}

/// <summary>One of the library's pools of the internal header, whatever it holds (imgui_internal.h, <c>ImPool</c>): its items, a storage of their ids, and the free and live counts.</summary>
public struct ImPool
{
    /// <summary>The items.</summary>
    public ImVector Buf;

    /// <summary>Each item's index by its id.</summary>
    public ImGuiStorage Map;

    /// <summary>The next free item's index.</summary>
    public int FreeIdx;

    /// <summary>How many items are live.</summary>
    public int AliveCount;
}

/// <summary>One of the library's streams of chunks of the internal header, whatever they hold (imgui_internal.h, <c>ImChunkStream</c>): their bytes.</summary>
public struct ImChunkStream
{
    /// <summary>The chunks' bytes, each chunk after its size.</summary>
    public ImVector Buf;
}

/// <summary>A span of the library's of the internal header, whatever it holds (imgui_internal.h, <c>ImSpan</c>): where its first element is and where its end is.</summary>
public unsafe struct ImSpan
{
    /// <summary>Where its first element is.</summary>
    public void* Data;

    /// <summary>Where the element after its last would be.</summary>
    public void* DataEnd;
}
