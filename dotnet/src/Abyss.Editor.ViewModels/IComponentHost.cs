using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a <see cref="ComponentViewModel"/>'s rows are edited in: the Inspector, where they are a
/// component on the entities picked, or a page of Project Settings, where they are a project's
/// settings declared in code. Each edit is handed here to be made a change of the host's own.
/// </summary>
internal interface IComponentHost
{
    /// <summary>What a clip's curves write, <c>Component/field</c>, which its rows mark; empty where nothing is animated.</summary>
    IReadOnlySet<string> Animated { get; }

    /// <summary>Gathers what is done until it is disposed into one change called <paramref name="title"/>.</summary>
    IDisposable Together(string? title = null);

    /// <summary>Does <paramref name="act"/> to <paramref name="component"/>, and to the same component wherever else the host has it.</summary>
    void Across(ComponentViewModel component, Action<ComponentViewModel> act);

    /// <summary>A value of <paramref name="component"/>'s set in one of its rows.</summary>
    void Edited(ComponentId component, ValueEdit edit);

    /// <summary>An enum of Bevy's picked in one of <paramref name="component"/>'s rows, as JSON before and after.</summary>
    void Chose(ComponentId component, string path, string before, string after, string what);

    /// <summary>What the items of a list component are called, in order, as the last capture read them: a node's blend shapes' names; none where its items have no names.</summary>
    IReadOnlyList<string> ItemNames(string component) => [];

    /// <summary>The slider's ends of the item at <paramref name="index"/> of a list component, as the last capture read them, where they are its own: a node's blend shape's; null where they are its field's.</summary>
    FieldRange? ItemRange(string component, int index) => null;
}
