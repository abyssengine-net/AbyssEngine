namespace Abyss.NetDemo;

/// <summary>The lines over the field: the keys, and what the network is doing.</summary>
partial class StatusView
{
    /// <summary>The view shown, which the game's systems write to; null until it is.</summary>
    internal static StatusView? Current { get; private set; }

    partial void OnShown() => Current = this;

    partial void OnHidden() => Current = null;
}
