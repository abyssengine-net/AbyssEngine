using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The Inspector of a file an importer of the game's or a package's reads: the importer and its
/// assembly, its settings drawn by the importer with the editor's rows (<see cref="EditorUi"/>), Apply
/// and Revert, what the import made, said or failed with, and the preview of what it made that is
/// picked out.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The rows of the settings of the file shown, by its key and the settings' struct.</summary>
    private readonly Dictionary<(string Window, ComponentId Struct), StructFieldsViewModel> _importFields = [];

    /// <summary>Which of <see cref="_importFields"/> were drawn this frame.</summary>
    private readonly HashSet<(string Window, ComponentId Struct)> _importFieldsDrawn = [];

    /// <summary>The file whose settings <see cref="_importFields"/> are of.</summary>
    private string? _importFieldsOf;

    /// <summary>A file an importer of the game's or a package's reads, picked in the Project panel; see <see cref="ImportedFileViewModel"/>.</summary>
    private void DrawImportedFile(ImportedFileViewModel file)
    {
        ImGui.PushID("imported-file");

        ImGui.TextUnformatted(Icons.FileArrowDown);
        ImGui.SameLine();
        ImGui.TextUnformatted(file.ShownName);
        ImGui.SameLine();
        Said(file.Kind);

        if (file.Importer is { } importer)
        {
            Said(importer.Assembly);
        }
        else
        {
            Wrapped("No importer reads it: its package may be gone, or the game's code may not have built.", WarningColor);
        }

        if (file.Importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            Said("Importing", WarningColor);
        }
        else if (file.Problem is { } problem)
        {
            Wrapped($"Could not be imported: {problem}", ErrorColor);
        }

        (string Label, ImportedKind Kind)? previewed = file.Previewed;
        BeginSettings(applied: true, previewed: previewed is not null);
        if (_importFieldsOf != file.Asset)
        {
            _importFields.Clear();
            _importFieldsOf = file.Asset;
        }

        if (file is { HasSettings: true, Importer: { } shown } && World is { } world)
        {
            _importFieldsDrawn.Clear();
            var ui = new WindowUi(this, world, "import:" + file.Asset, _importFields, _importFieldsDrawn);
            world.DrawImportSettings(shown.Name, ui, file.Settings);
        }

        // What it made, a row each: an image as its picture, its size and how it is imported.
        IReadOnlyList<ProjectItemViewModel> parts = _editor.Project.ImportedOf(file.Path);
        float side = ImGui.GetTextLineHeight() * 3f;
        foreach ((string label, ImportedKind kind) in file.Made)
        {
            ImGui.PushID(label);
            bool focused = label == file.Focused;
            DataAssetFileViewModel? data = kind == ImportedKind.Data ? file.DataOf(label) : null;
            if (focused)
            {
                Vector2 from = ImGui.GetCursorScreenPos();
                float width = ImGui.GetContentRegionAvail().X;
                float tall = kind == ImportedKind.Image ? side : ImGui.GetTextLineHeight();
                ImGui.GetWindowDrawList().AddRectFilled(from - new Vector2(2f, 2f), from + new Vector2(width + 2f, tall + 2f), ImGui.GetColorU32(SliceTile), 4f);
            }

            ImportedImageInfo? image = kind == ImportedKind.Image ? file.ImageOf(label) : null;
            if (image is not null && parts.OfType<ImportedPartViewModel>().FirstOrDefault(part => part.Label == label) is { } part)
            {
                Vector2 at = ImGui.GetCursorScreenPos();
                if (!Thumbnail(ImGui.GetWindowDrawList(), _editor.Project, part, at, side, cut: false))
                {
                    ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(ImGuiCol.Text), Icons.Image);
                }

                ImGui.Dummy(new Vector2(side, side));
                Placed(_inspectorPlaces, $"made-picture:{label}");
                ImGui.SameLine();

                // Its three lines meet, so they are as tall as its picture and its highlight.
                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 0f));
                ImGui.BeginGroup();
                ImGui.TextUnformatted(label);
                Said(image.Sheet.Slices.Count > 0
                    ? $"Image, {image.Width} x {image.Height}, {image.Sheet.Slices.Count} slices"
                    : $"Image, {image.Width} x {image.Height}");
                Said($"{image.Settings.TextureType} · {image.Settings.Filter} filter · {image.Settings.Color} · {image.Settings.Wrap} wrap");

                // Taken off before the group ends, which spaces the next row from this one by it.
                ImGui.PopStyleVar();
                ImGui.EndGroup();
                Placed(_inspectorPlaces, $"made-text:{label}");
            }
            else
            {
                ImGui.TextUnformatted(kind switch
                {
                    ImportedKind.Font => Icons.TextAa,
                    ImportedKind.Image => Icons.Image,
                    ImportedKind.Data => Icons.Blueprint,
                    ImportedKind.Mesh => Icons.CubeTransparent,
                    ImportedKind.Material => Icons.Sphere,
                    ImportedKind.Clip => Icons.FilmStrip,
                    ImportedKind.Prefab => Icons.Cube,
                    _ => Icons.File,
                });
                ImGui.SameLine();
                ImGui.TextUnformatted(label);
                ImGui.SameLine();
                Said(kind switch
                {
                    ImportedKind.Sound when file.SoundOf(label) is { } sound => $"Sound, {sound.Length.TotalSeconds:0.##} s, {sound.SampleRate} Hz, {(sound.Channels == 1 ? "mono" : "stereo")} · {Words.Of(sound.Compression.ToString())} · {Words.Of(sound.LoadType.ToString())}",
                    ImportedKind.Mesh when file.MeshOf(label) is { } mesh => $"Mesh, {mesh.Vertices} vertices, {mesh.Triangles} triangles",
                    ImportedKind.Material => $"Material, {file.ShaderOf(label) ?? "Standard"}",
                    ImportedKind.Clip when file.ClipOf(label) is { } clip => clip.Frames.Count > 0
                        ? $"Clip, {clip.Length:0.##} s, {clip.Frames.Count} frames{(clip.Loop ? ", looping" : string.Empty)}"
                        : $"Clip, {clip.Length:0.##} s{(clip.Loop ? ", looping" : string.Empty)}",
                    ImportedKind.Prefab when file.EntitiesOf(label) is { } entities => $"Prefab, {entities} {(entities == 1 ? "entity" : "entities")}",
                    _ => data?.Kind ?? kind.ToString(),
                });
            }

            // A data asset picked out shows its fields, which its next import makes again.
            if (focused && data is not null)
            {
                ImGui.Indent();
                DrawDataAssetFile(data);
                ImGui.Unindent();
            }

            ImGui.PopID();
        }

        foreach (string warning in file.Warnings)
        {
            Wrapped(warning, WarningColor);
        }

        ImGui.EndChild();
        DrawPinnedApply(file);
        if (previewed is { } picked)
        {
            DrawImportedPreview(file, picked.Label, picked.Kind);
        }

        ImGui.PopID();
    }

    /// <summary>
    /// The preview at the Inspector's foot of what an importer made that is picked out, as a file of
    /// its kind has one: an image's picture, a sound's waveform and Play, a mesh and a material turned
    /// round by dragging. See <see cref="ImportedFileViewModel.Previewed"/>.
    /// </summary>
    private void DrawImportedPreview(ImportedFileViewModel file, string label, ImportedKind kind)
    {
        int version = file.Version;
        string path = file.PathOf(label);
        switch (kind)
        {
            case ImportedKind.Image:
                DrawImportedImage(path, file.ImagePreviewOf(label));
                break;
            case ImportedKind.Sound when file.SoundFileOf(label) is { } sound:
                DrawSound(preview => preview.Follow(path, sound, version));
                break;
            case ImportedKind.Mesh:
                DrawMaterialPreview(preview => preview.FollowMesh(path, version));
                break;
            case ImportedKind.Material:
                DrawMaterialPreview(preview => preview.FollowImported(path, file.ShaderOf(label), version));
                break;
        }
    }

    /// <summary>
    /// The picture of an image an importer made, at its Inspector's foot, as a texture's is shown
    /// (<see cref="DrawPreview"/>): its row - which channel, and the mipmap - the picture fitted into
    /// the rest, and what it is in words under the picture.
    /// </summary>
    private void DrawImportedImage(string path, ImportedImagePreview? image)
    {
        ImGui.PushID("texture-preview");
        if (!PreviewRow() || image is null)
        {
            ImGui.PopID();
            return;
        }

        foreach (PreviewChannel channel in ImportViewModel.ChannelOptions)
        {
            if (PreviewChoice(channel == PreviewChannel.Rgb ? "RGB" : channel.ToString()[..1], image.Channel == channel))
            {
                image.Channel = channel;
            }
        }

        if (image.Levels > 1)
        {
            int level = (int)image.Level;
            if (PreviewSlider("##mip", "preview:mip", ref level, (int)image.Levels - 1, "mip %d"))
            {
                image.Level = (uint)level;
            }
        }

        // Asked for after the buttons and the slider, which may have just made a new picture.
        if (image.Picture is { } picture && UploadPreview(image, image.Version, picture, path))
        {
            ImGui.Image((IntPtr)PreviewTexture, FittedPicture(picture.Width, picture.Height, ImGui.GetTextLineHeightWithSpacing()));
            Placed(_inspectorPlaces, "preview");
        }

        PreviewLine(image.Info, "preview-info");
        ImGui.PopID();
    }
}
