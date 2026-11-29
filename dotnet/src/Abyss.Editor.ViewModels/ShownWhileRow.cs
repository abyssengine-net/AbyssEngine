using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A row shown only while what it is for is: Stretched's Speed Scale and Length Scale while the
/// emitter is stretched, the sorting of a flat one while it is flat, a sheet's Row while it goes
/// through a single row. The row inside is the one it would be, held and undone as ever.
/// </summary>
public sealed class ShownWhileRow : InspectorRow
{
    private readonly Func<bool> _shown;

    internal ShownWhileRow(InspectorRow inner, Func<bool> shown)
        : base(inner.Label, inner.Code)
    {
        Inner = inner;
        _shown = shown;
    }

    /// <summary>The row it shows.</summary>
    public InspectorRow Inner { get; }

    /// <summary>Whether it is shown now.</summary>
    public bool Shown => _shown();

    /// <inheritdoc/>
    internal override IReadOnlyList<InspectorRow> Within => [Inner];

    /// <inheritdoc/>
    internal override void Refresh() => Inner.Refresh();

    /// <inheritdoc/>
    internal override void Release() => Inner.Release();

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers) =>
        Inner.Compare([.. peers.OfType<ShownWhileRow>().Select(peer => peer.Inner)]);
}
