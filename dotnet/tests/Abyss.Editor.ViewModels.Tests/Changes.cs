using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What a panel asked the world for, collected.
/// </summary>
/// <remarks>
/// The inspector raises one event carrying a <see cref="Change"/>, which holds both the write a
/// person asked for and the write that puts it back. Most tests are about the first of those, so
/// these unwrap it - the alternative is a pattern match in every test that has nothing to do with
/// undo.
/// </remarks>
internal static class Changes
{
    /// <summary>The component writes a panel asked for, in order.</summary>
    internal static List<FieldEdit> Fields(InspectorViewModel inspector)
    {
        List<FieldEdit> edits = [];
        inspector.Changed += change =>
        {
            if (change is FieldChange field)
            {
                edits.Add(field.After);
            }
        };

        return edits;
    }

    /// <summary>The surface writes a panel asked for, in order.</summary>
    internal static List<MaterialEdit> Surfaces(InspectorViewModel inspector)
    {
        List<MaterialEdit> edits = [];
        inspector.Changed += change =>
        {
            if (change is SurfaceChange surface)
            {
                edits.Add(surface.After);
            }
        };

        return edits;
    }

    /// <summary>Everything a panel asked for, both directions kept.</summary>
    internal static List<Change> All(InspectorViewModel inspector)
    {
        List<Change> changes = [];
        inspector.Changed += changes.Add;
        return changes;
    }
}
