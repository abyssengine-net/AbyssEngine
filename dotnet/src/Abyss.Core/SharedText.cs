using System.Buffers;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Text a component holds: a handle to an immutable string the engine keeps, so copies share it
/// safely, as copies of a C# <see cref="string"/> do.
/// </summary>
/// <remarks>
/// <para>
/// A component is plain data copied as bytes, so it cannot hold a <see cref="string"/>; it holds this
/// instead. <see cref="World.Text(string?)"/> makes one, with equal strings sharing a handle, and
/// <see cref="World.TextOf"/> reads it. Changing a component's text means making another and storing
/// it; the old one is released once nothing holds it.
/// </para>
/// <para>
/// A text lives while a component or list item holds it, and through the frame it was made in. A
/// handle kept anywhere else (a class field, a static, a resource) does not hold it, and reads as gone
/// once the text is released: keep the <see cref="string"/> there and make the text when it goes into a
/// component. The build refuses a resource, animation event, project setting, data asset or window
/// state holding one (<c>ABYSS041</c>). For short text of known size, a <see cref="FixedText64"/> field
/// holds the bytes in the component itself.
/// </para>
/// </remarks>
/// <param name="Handle">The engine's handle: zero for no text, which reads as empty.</param>
[ProcessLocal]
public readonly record struct SharedText(ulong Handle)
{
    /// <summary>No text: what a new component holds where nothing gives it one, and reads as empty.</summary>
    public static SharedText Empty => default;

    /// <summary>Whether it holds no text.</summary>
    public bool IsEmpty => Handle == 0;
}

// Texts are made and read through the world's store, under the store's lock and the lock round
// what is remembered of it, never through the world itself: systems running on several threads
// make and read them at once with nothing in the world moved.
public sealed unsafe partial class World
{
    /// <summary>
    /// The texts read so far, by handle, which every use locks: a handle names one text until it is
    /// let go of, so what it read stays true until a sweep.
    /// </summary>
    private readonly Dictionary<ulong, string> _texts = [];

    /// <summary>How many texts are remembered before the memory of them is let go of and begun again.</summary>
    private const int TextsRemembered = 4096;

    /// <summary>How many sweeps the engine had let go of a text after when the texts remembered were read.</summary>
    private ulong _textsSwept;

    /// <summary>The world's store of texts, asked for the first time one is made or read; zero until then.</summary>
    private nint _textStore;

    /// <summary>The store, asked for once.</summary>
    private nint TextStore()
    {
        lock (_texts)
        {
            if (_textStore == 0)
            {
                nint store;
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_text_store(_handle, &store));
                _textStore = store;
            }

            return _textStore;
        }
    }

    /// <summary>Forgets the texts read so far once the engine has let go of any, as a frame ends: a handle read before may name none now.</summary>
    private void ForgetSweptTexts()
    {
        if (_textStore == 0)
        {
            return;
        }

        ulong swept;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_text_swept(_textStore, &swept));
        lock (_texts)
        {
            if (swept != _textsSwept)
            {
                _textsSwept = swept;
                _texts.Clear();
            }
        }
    }

    /// <summary>Lets go of the store as the world goes.</summary>
    private void LetGoOfTexts()
    {
        lock (_texts)
        {
            if (_textStore != 0)
            {
                AbyssFfi.abyss_text_store_release(_textStore);
                _textStore = 0;
            }

            _texts.Clear();
        }
    }

    /// <summary>
    /// A text holding <paramref name="text"/>, to put in a component's <see cref="SharedText"/>
    /// field: the one already made if an equal text is held, a new one otherwise; empty for an
    /// empty string. See <see cref="SharedText"/> for how long it lives.
    /// </summary>
    public SharedText Text(string? text)
    {
        ThrowIfDisposed();
        if (string.IsNullOrEmpty(text))
        {
            return SharedText.Empty;
        }

        SharedText made = Made(text);
        Remember(made.Handle, text);
        return made;
    }

    /// <summary>
    /// A text an interpolated string writes, <c>world.Text($"Score {score}")</c>, as <see cref="Text(string?)"/>
    /// makes one: written from a buffer it borrows, so no string is made, nor anything else.
    /// </summary>
    public SharedText Text(ref SharedTextHandler text)
    {
        try
        {
            return Text(text.Written);
        }
        finally
        {
            text.Free();
        }
    }

    /// <summary>A text holding <paramref name="text"/>, from a buffer of the caller's, as <see cref="Text(string?)"/> makes one: nothing is made in C#.</summary>
    public SharedText Text(scoped ReadOnlySpan<char> text)
    {
        ThrowIfDisposed();
        return text.IsEmpty ? SharedText.Empty : Made(text);
    }

    /// <summary>The text holding <paramref name="text"/> in the store, encoded on the stack, or in a buffer borrowed where it is long.</summary>
    private SharedText Made(scoped ReadOnlySpan<char> text)
    {
        nint store = TextStore();
        int most = Encoding.UTF8.GetMaxByteCount(text.Length);
        byte[]? rented = null;
        Span<byte> utf8 = most <= StackText ? stackalloc byte[StackText] : (rented = ArrayPool<byte>.Shared.Rent(most));
        try
        {
            int length = Encoding.UTF8.GetBytes(text, utf8);
            ulong handle;
            fixed (byte* bytes = utf8)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_text_make(store, bytes, (uint)length, &handle));
            }

            return new SharedText(handle);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>How many bytes of the stack a text is encoded on before a buffer is borrowed for it.</summary>
    private const int StackText = 1024;

    /// <summary>The string a text holds: empty for <see cref="SharedText.Empty"/>.</summary>
    /// <exception cref="AbyssException">Its text was let go of, nothing holding it; see <see cref="SharedText"/>.</exception>
    public string TextOf(SharedText text)
    {
        ThrowIfDisposed();
        if (text.IsEmpty)
        {
            return string.Empty;
        }

        lock (_texts)
        {
            if (_texts.TryGetValue(text.Handle, out string? known))
            {
                return known;
            }
        }

        // A text never changes, so its length asked first is its length when it is copied, unless
        // it went between the two, which the copy says.
        nint store = TextStore();
        uint length;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_text_read(store, text.Handle, null, 0, &length));
        byte[] bytes = new byte[length];
        fixed (byte* into = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_text_read(store, text.Handle, into, length, &length));
        }

        string read = Encoding.UTF8.GetString(bytes);
        Remember(text.Handle, read);
        return read;
    }

    /// <summary>The string a text holds, or null for one let go of.</summary>
    public string? TryTextOf(SharedText text)
    {
        try
        {
            return TextOf(text);
        }
        catch (AbyssException)
        {
            return null;
        }
    }

    private void Remember(ulong handle, string text)
    {
        lock (_texts)
        {
            if (_texts.Count >= TextsRemembered)
            {
                _texts.Clear();
            }

            _texts[handle] = text;
        }
    }
}
