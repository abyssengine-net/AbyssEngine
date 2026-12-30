namespace Abyss.Core;

/// <summary>
/// An enum field's value as a file writes it, by name: the member it holds, <c>"Kinematic"</c>, or for a
/// <c>[Flags]</c> enum the members it holds together, <c>"Bold, Italic"</c>; and a name read back as the
/// number it is. A value no name covers is written as its number, which reads back too.
/// </summary>
/// <remarks>
/// A file keeps the name, not the number, so a member renumbered, or one put above the others without a
/// number of its own, still loads as itself; a member renamed is found by the names it had
/// (<see cref="FieldChoice.FormerNames"/>), the names members have now first.
/// </remarks>
internal static class EnumNames
{
    /// <summary>The hint naming the members of the enum field <paramref name="field"/>, or null for a field holding no enum.</summary>
    internal static FieldHint? EnumOf(IReadOnlyList<FieldHint> hints, string field)
    {
        foreach (FieldHint hint in hints)
        {
            if (hint.Field == field && hint.Choices.Count > 0)
            {
                return hint;
            }
        }

        return null;
    }

    /// <summary>
    /// The name a file writes <paramref name="value"/> by: the member that is it, or for a flags enum the
    /// members whose bits make it up, the largest first taken and written smallest first, as .NET's
    /// <see cref="Enum.ToString()"/> does; null where it is written as its number - no name covers it, or
    /// one that does reads back as a number (<c>NaN</c>, <c>Infinity</c>).
    /// </summary>
    /// <param name="hint">The field's hint, naming the enum's members.</param>
    /// <param name="kind">What the field holds the number as.</param>
    /// <param name="value">The field's value.</param>
    internal static string? Of(FieldHint hint, FieldKind kind, FieldValue value)
    {
        if (!value.IsWhole)
        {
            return null;
        }

        long bits = Bits(kind, value);
        foreach (FieldChoice choice in hint.Choices)
        {
            if (choice.Value == bits)
            {
                return Writable(choice.Name) ? choice.Name : null;
            }
        }

        if (!hint.Flags || bits == 0)
        {
            return null;
        }

        var held = new List<FieldChoice>();
        long left = bits;
        foreach (FieldChoice choice in hint.Choices.Where(static choice => choice.Value != 0).OrderByDescending(static choice => unchecked((ulong)choice.Value)))
        {
            if ((left & choice.Value) == choice.Value)
            {
                held.Add(choice);
                left &= ~choice.Value;
            }
        }

        if (left != 0 || held.Exists(choice => !Writable(choice.Name)))
        {
            return null;
        }

        held.Reverse();
        return string.Join(", ", held.Select(static choice => choice.Name));
    }

    /// <summary>
    /// The number <paramref name="said"/> names: a member's name now or one it had, or for a flags enum
    /// several, each part between commas; false for any word no member answers to.
    /// </summary>
    /// <param name="hint">The field's hint, naming the enum's members.</param>
    /// <param name="kind">What the field holds the number as.</param>
    /// <param name="said">What the file says.</param>
    /// <param name="value">The number, as the field holds it.</param>
    internal static bool TryValue(FieldHint hint, FieldKind kind, string said, out FieldValue value)
    {
        value = default;
        string[] parts = hint.Flags ? said.Split(',') : [said];
        long bits = 0;
        foreach (string part in parts)
        {
            if (Member(hint, part.Trim()) is not long one)
            {
                return false;
            }

            bits |= one;
        }

        value = Stored(kind, bits);
        return true;
    }

    /// <summary>The number of the member called <paramref name="name"/> now, else the one that was; null for neither.</summary>
    private static long? Member(FieldHint hint, string name)
    {
        foreach (FieldChoice choice in hint.Choices)
        {
            if (string.Equals(choice.Name, name, StringComparison.Ordinal))
            {
                return choice.Value;
            }
        }

        foreach (FieldChoice choice in hint.Choices)
        {
            if (choice.FormerNames.Contains(name, StringComparer.Ordinal))
            {
                return choice.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a name can stand in a file for its member: a file reads <c>NaN</c>, <c>Infinity</c> and
    /// <c>-Infinity</c> as the numbers JSON lacks (<c>SceneJson.ReadField</c>).
    /// </summary>
    private static bool Writable(string name) => name is not ("NaN" or "Infinity" or "-Infinity");

    /// <summary>The value's bits as <see cref="FieldChoice.Value"/> holds them: an unsigned field's past <see cref="long.MaxValue"/> wrapped.</summary>
    private static long Bits(FieldKind kind, FieldValue value) =>
        Unsigned(kind) ? unchecked((long)value.ToUInt64()) : value.ToInt64();

    /// <summary>A member's number as a value of a field of <paramref name="kind"/>.</summary>
    private static FieldValue Stored(FieldKind kind, long bits) =>
        Unsigned(kind) ? FieldValue.Whole(unchecked((ulong)bits)) : FieldValue.Whole(bits);

    private static bool Unsigned(FieldKind kind) => kind is FieldKind.U8 or FieldKind.U16 or FieldKind.U32 or FieldKind.U64;
}
