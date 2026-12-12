namespace Abyss.Core;

/// <summary>
/// The code names the build gives a game's addressable assets (<c>Addresses.Scenes.Moons</c>,
/// <c>Addresses.Fox.Walk</c>, <c>Labels.Animals</c>), computed here for both the source generator that
/// writes them and the editor that shows them.
/// </summary>
/// <remarks>
/// <para>
/// Names come from the address, not the path: each folder of an address is a class nested in the one
/// before, and the last part, without extension and written as words, is the key's name
/// (<c>scenes/moons.scene</c> is <c>Scenes.Moons</c>, <c>pyramid</c> is <c>Pyramid</c>).
/// </para>
/// <para>
/// A taken name (by a folder's class, by another file differing only in extension, or by the enclosing
/// class, which C# forbids, CS0542) gets the file's kind appended (<c>FoxImage</c>), then a number if
/// still taken. A model's clips hang off its key: the model gets its own type, named after it with
/// <c>Address</c> appended, which is a <c>PrefabAddress</c> with a <c>ClipAddress</c> per clip
/// (<c>Fox.Walk</c>).
/// </para>
/// <para>
/// The source generator also compiles this, for .NET Standard 2.0, so nothing here may need more than
/// that.
/// </para>
/// </remarks>
internal static class AddressCodeNames
{
    /// <summary>The class the keys are under.</summary>
    internal const string Root = "Addresses";

    /// <summary>The class the labels are under.</summary>
    internal const string Labels = "Labels";

    /// <summary>The class the shaders' keys are under: <c>Shaders.Glow</c>.</summary>
    internal const string Shaders = "Shaders";

    /// <summary>What the keys of Bevy's own surface are under in <see cref="Shaders"/>: <c>Shaders.Standard.Color</c>.</summary>
    internal const string Standard = "Standard";

    /// <summary>
    /// Each key of Bevy's own surface, by its name and the type it holds, as the engine's
    /// <c>Abyss.Core.Shaders.Standard</c> declares it: what a game's or a package's <c>Shaders.Standard</c> forwards.
    /// A test holds the two the same.
    /// </summary>
    internal static readonly (string Name, string Type)[] StandardValues =
    [
        ("Color", "global::System.Numerics.Vector4"),
        ("Emissive", "global::System.Numerics.Vector4"),
        ("Metallic", "float"),
        ("Roughness", "float"),
        ("Reflectance", "float"),
        ("AlphaCutoff", "float"),
        ("Tiling", "global::System.Numerics.Vector2"),
        ("Offset", "global::System.Numerics.Vector2"),
    ];

    /// <summary>What a model's or a shader's own type is named for it with after: <c>FoxAddress</c>, <c>GlowAddress</c>.</summary>
    internal const string ModelType = "Address";

    /// <summary>What a model's key holds its meshes' keys under: <c>Addresses.Models.Door.Meshes.Frame</c>.</summary>
    internal const string Meshes = "Meshes";

    /// <summary>What a sliced image's own key keeps its slices' keys under: <c>Addresses.Hero.Slices.Run0</c>.</summary>
    internal const string Slices = "Slices";

    /// <summary>The class of a sliced image's slices' keys.</summary>
    internal const string SliceKeys = "SliceKeys";

    /// <summary>What an imported file's own key keeps the keys of the images its import made under: <c>Addresses.Hero.Images.Sheet</c>.</summary>
    internal const string ImageParts = "Images";

    /// <summary>The class of an imported file's images' keys.</summary>
    internal const string ImageKeys = "ImageKeys";

    /// <summary>What an imported file's own key keeps the keys of the data assets its import made under: <c>Addresses.Items.Data.Sword</c>.</summary>
    internal const string DataParts = "Data";

    /// <summary>The class of an imported file's data assets' keys.</summary>
    internal const string DataKeys = "DataKeys";

    /// <summary>What an imported file's own key keeps the keys of the sounds its import made under: <c>Addresses.Sfx.Bank.Sounds.Jump</c>.</summary>
    internal const string SoundParts = "Sounds";

    /// <summary>The class of an imported file's sounds' keys.</summary>
    internal const string SoundKeys = "SoundKeys";

    /// <summary>What an imported file's own key keeps the keys of the prefabs its import made under: <c>Addresses.Levels.One.Prefabs.Arena</c>.</summary>
    internal const string PrefabParts = "Prefabs";

    /// <summary>The class of an imported file's prefabs' keys.</summary>
    internal const string PrefabKeys = "PrefabKeys";

    /// <summary>The type of what a model's key holds its meshes' keys under, inside the model's own type.</summary>
    internal const string MeshKeys = "MeshKeys";

    /// <summary>What a model's key holds its materials' keys under: <c>Addresses.Models.Door.Materials.Stone</c>.</summary>
    internal const string Materials = "Materials";

    /// <summary>The type of what a model's key holds its materials' keys under, inside the model's own type.</summary>
    internal const string MaterialKeys = "MaterialKeys";

    /// <summary>What a model's key holds its blend shapes' keys under: <c>Addresses.Face.BlendShapes.Smile</c>.</summary>
    internal const string BlendShapes = "BlendShapes";

    /// <summary>The type of what a model's key holds its blend shapes' keys under, inside the model's own type.</summary>
    internal const string BlendShapeKeys = "BlendShapeKeys";

    /// <summary>What a video's key holds its sound tracks' keys under: <c>Addresses.Cutscenes.Intro.Tracks.Music</c>.</summary>
    internal const string Tracks = "Tracks";

    /// <summary>The type of what a video's key holds its sound tracks' keys under, inside the video's own type.</summary>
    internal const string TrackKeys = "TrackKeys";

    /// <summary>The members every key has, which a clip of a model cannot be named: what it inherits.</summary>
    private static readonly string[] Inherited =
        ["Address", "Id", "ToString", "Equals", "GetHashCode", "GetType", "MemberwiseClone", "ReferenceEquals", "Finalize"];

    private static readonly string[] Models = [".gltf", ".glb", ".fbx", ".obj"];

    private static readonly string[] Images = [".png", ".jpg", ".jpeg", ".bmp", ".tga", ".webp", ".hdr", ".exr", ".noise", ".texture"];

    private static readonly string[] Sounds = [".wav", ".ogg", ".mp3", ".flac"];

    /// <summary>A video's extensions, as <c>VideoFiles.Extensions</c> has them; a test holds the two the same.</summary>
    internal static readonly string[] Videos = [".mp4", ".m4v"];

    /// <summary>A font's extensions, as <c>FontFiles.Extensions</c> has them.</summary>
    private static readonly string[] Fonts = [".ttf", ".otf"];

    /// <summary>A localized asset's extension.</summary>
    internal const string Localized = ".localized";

    /// <summary>
    /// What kind of key a file is loaded by, by its extension, and the word its name takes after it
    /// where its name is taken; null for a file nothing loads by a key - a stylesheet, a UI document,
    /// a controller - which a UI Document or a slot names instead. A localized asset is loaded as its
    /// default is, <paramref name="localizes"/>, an image's or a sound's key, and a localized font by none.
    /// </summary>
    internal static (AddressKind Kind, string Word)? KindOf(string path, string? localizes = null)
    {
        string extension = Extension(path);
        if (extension == Localized)
        {
            return localizes is null || Extension(localizes) == Localized ? null
                : KindOf(localizes) is { Kind: AddressKind.Image or AddressKind.Audio } shown ? (shown.Kind, "Localized")
                : null;
        }

        if (System.Array.IndexOf(Models, extension) >= 0)
        {
            return (AddressKind.Prefab, "Model");
        }

        if (System.Array.IndexOf(Images, extension) >= 0)
        {
            return (AddressKind.Image, "Image");
        }

        if (System.Array.IndexOf(Sounds, extension) >= 0)
        {
            return (AddressKind.Audio, "Sound");
        }

        if (System.Array.IndexOf(Videos, extension) >= 0)
        {
            return (AddressKind.Video, "Video");
        }

        if (System.Array.IndexOf(Fonts, extension) >= 0)
        {
            return (AddressKind.Font, "Font");
        }

        switch (extension)
        {
            case ".prefab": return (AddressKind.Prefab, "Prefab");
            case ".mat": return (AddressKind.Material, "Material");
            case ".scene": return (AddressKind.Scene, "Scene");
            case ".anim": return (AddressKind.Clip, "Clip");
            case ".asset": return (AddressKind.Data, "Data");
            default: return null;
        }
    }

    /// <summary>
    /// What kind of key a file a package's or the game's importer reads is loaded by, by the kind of
    /// the first thing its import made as its sidecar says it (<c>Font</c>), which is what its address
    /// loads; null for one whose import made nothing yet, or nothing a key loads.
    /// </summary>
    internal static (AddressKind Kind, string Word)? KindOfMade(string? made) => made switch
    {
        "Font" => (AddressKind.Font, "Font"),
        "Image" => (AddressKind.Image, "Image"),
        "Data" => (AddressKind.Data, "Data"),
        "Sound" => (AddressKind.Audio, "Sound"),
        "Mesh" => (AddressKind.Mesh, "Mesh"),
        "Material" => (AddressKind.Material, "Material"),
        "Clip" => (AddressKind.Clip, "Clip"),
        "Prefab" => (AddressKind.Prefab, "Prefab"),
        _ => null,
    };

    /// <summary>
    /// The type a key of <paramref name="entry"/> is, as a game's code names it in full:
    /// <c>global::Abyss.Core.ImageAddress</c>, a data asset's typed by its kind,
    /// <c>global::Abyss.Core.DataAddress&lt;global::Game.Weapon&gt;</c>.
    /// </summary>
    internal static string KeyTypeOf(AddressEntry entry) => entry.Kind == AddressKind.Data
        ? "global::Abyss.Core.DataAddress<" + entry.DataType + ">"
        : "global::Abyss.Core." + TypeOf(entry.Kind);

    /// <summary>
    /// A data asset's kind as a key's type names it, <c>global::Game.Weapon</c>, from its struct's full
    /// name as a file or a sidecar keeps it, <c>Game.Weapon</c> or a nested <c>Game.Items+Weapon</c>;
    /// null for a name that is no type's.
    /// </summary>
    internal static string? DataTypeName(string? name)
    {
        if (name is null || name.Length == 0)
        {
            return null;
        }

        string[] parts = name.Replace('+', '.').Split('.');
        foreach (string part in parts)
        {
            if (part.Length == 0 || !(char.IsLetter(part[0]) || part[0] == '_'))
            {
                return null;
            }

            foreach (char letter in part)
            {
                if (!char.IsLetterOrDigit(letter) && letter != '_')
                {
                    return null;
                }
            }
        }

        return "global::" + string.Join(".", parts);
    }

    /// <summary>The type a key of <paramref name="kind"/> is, as the engine names it; a data asset's, generic over its kind, by its name alone.</summary>
    internal static string TypeOf(AddressKind kind) => kind switch
    {
        AddressKind.Prefab => "PrefabAddress",
        AddressKind.Clip => "ClipAddress",
        AddressKind.Material => "MaterialAddress",
        AddressKind.Image => "ImageAddress",
        AddressKind.Audio => "AudioAddress",
        AddressKind.Shader => "ShaderAddress",
        AddressKind.Video => "VideoAddress",
        AddressKind.Font => "FontAddress",
        AddressKind.Data => "DataAddress",
        AddressKind.Mesh => "MeshAddress",
        _ => "SceneAddress",
    };

    /// <summary>
    /// <paramref name="text"/> written as a name, each word starting with a capital: anything but a
    /// letter or a digit is between words, and a name that would start with a digit has an underscore
    /// first - <c>main menu</c> is <c>MainMenu</c>, <c>frames_angle_0</c> <c>FramesAngle0</c>,
    /// <c>16</c> <c>_16</c>.
    /// </summary>
    internal static string Word(string text)
    {
        var built = new System.Text.StringBuilder(text.Length);
        bool starts = true;
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                built.Append(starts ? char.ToUpperInvariant(c) : c);
                starts = false;
            }
            else
            {
                starts = true;
            }
        }

        if (built.Length == 0 || char.IsDigit(built[0]))
        {
            built.Insert(0, '_');
        }

        return built.ToString();
    }

    /// <summary>
    /// What an address is named by: itself, or, for a package's file named by its path,
    /// <c>acme.demo://models/rock.glb</c>, its path in the package, whose own keys are in the
    /// package's namespace.
    /// </summary>
    internal static string Named(string address)
    {
        int at = address.IndexOf("://", System.StringComparison.Ordinal);
        return at < 0 ? address : address.Substring(at + 3);
    }

    /// <summary>
    /// The keys of <paramref name="entries"/>, laid out as the build writes them: a class for each
    /// folder of their addresses, in it a key for each file, named as the remarks above say. Each
    /// address once, the first of the entries that has it; in order of the addresses.
    /// </summary>
    internal static AddressClass Layout(System.Collections.Generic.IEnumerable<AddressEntry> entries, string root = Root)
    {
        var top = new AddressClass(root);
        if (root == Shaders)
        {
            // The keys of Bevy's own surface are under it too, so no shader of the game's takes their name.
            top.Reserve(Standard);
        }

        var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        var sorted = new System.Collections.Generic.List<AddressEntry>(entries);
        sorted.Sort((a, b) =>
        {
            int by = string.CompareOrdinal(Sorted(a), Sorted(b));
            return by != 0 ? by : string.Compare(a.Path, b.Path, System.StringComparison.OrdinalIgnoreCase);
        });

        // Each folder's class first, so a file is named round the folders beside it.
        foreach (AddressEntry entry in sorted)
        {
            string[] parts = Named(entry.Address).Split('/');
            AddressClass at = top;
            for (int part = 0; part < parts.Length - 1; part++)
            {
                at = at.Folder(parts[part]);
            }
        }

        foreach (AddressEntry entry in sorted)
        {
            if (!seen.Add(entry.Address))
            {
                continue;
            }

            string[] parts = Named(entry.Address).Split('/');
            AddressClass at = top;
            for (int part = 0; part < parts.Length - 1; part++)
            {
                at = at.Folder(parts[part]);
            }

            at.Add(entry, Stem(parts[parts.Length - 1]));
        }

        return top;
    }

    /// <summary>
    /// Each key of <paramref name="root"/> as a game's code names it, by the address it loads:
    /// <c>scenes/moons.scene</c> is <c>Addresses.Scenes.Moons</c>, and a model's clip,
    /// <c>fox#Walk</c>, <c>Addresses.Fox.Walk</c>.
    /// </summary>
    internal static System.Collections.Generic.Dictionary<string, string> KeysByAddress(AddressClass root)
    {
        var keys = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
        Each(root, (key, named) =>
        {
            keys[key.Entry.Address] = named;
            foreach ((string clip, string name) in key.Clips)
            {
                keys[key.Entry.Address + "#" + clip] = named + "." + name;
            }

            foreach ((string label, string name) in key.Meshes)
            {
                keys[key.Entry.Address + "#" + label] = named + "." + Meshes + "." + name;
            }

            foreach ((string label, string name) in key.Materials)
            {
                keys[key.Entry.Address + "#" + label] = named + "." + Materials + "." + name;
            }
        });
        return keys;
    }

    /// <summary>
    /// The members a model's meshes' parts are named by under <c>Meshes</c>: a mesh drawn with one
    /// material by the mesh's name, <c>Frame</c>, and each part of one drawn with several by the
    /// mesh's and the material's, <c>BodySkin</c>; a mesh named nothing by its label, <c>Mesh0</c>.
    /// </summary>
    internal static System.Collections.Generic.List<(string Label, string Name)> MeshNames(System.Collections.Generic.IReadOnlyList<AddressMesh> parts)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal) { MeshKeys };
        var counts = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        foreach (AddressMesh part in parts)
        {
            string mesh = MeshOf(part.Label);
            counts[mesh] = counts.TryGetValue(mesh, out int count) ? count + 1 : 1;
        }

        var named = new System.Collections.Generic.List<(string Label, string Name)>(parts.Count);
        foreach (AddressMesh part in parts)
        {
            string mesh = MeshOf(part.Label);
            string word = Word(part.Mesh.Length > 0 ? part.Mesh : mesh);
            if (counts[mesh] > 1)
            {
                string piece = part.Label.Length > mesh.Length + 1 ? part.Label.Substring(mesh.Length + 1) : part.Label;
                word += Word(part.Material ?? piece).TrimStart('_');
            }

            named.Add((part.Label, Free(word, taken)));
        }

        return named;
    }

    /// <summary>
    /// The members a model's blend shapes are named by under <c>BlendShapes</c>: each by its name,
    /// <c>Smile</c>; a name two shapes have once made a word, or one a key inherits, numbered.
    /// </summary>
    internal static System.Collections.Generic.List<(string Shape, string Name)> ShapeNames(System.Collections.Generic.IReadOnlyList<AddressShape> shapes)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal) { BlendShapeKeys };
        var named = new System.Collections.Generic.List<(string Shape, string Name)>(shapes.Count);
        foreach (AddressShape shape in shapes)
        {
            named.Add((shape.Name, Free(Word(shape.Name), taken)));
        }

        return named;
    }

    /// <summary>
    /// The members a video's sound tracks are named by under <c>Tracks</c>, in the file's order: each by
    /// its name where no other track has it, <c>Music</c>; one whose name another has, by its name and
    /// its language where that tells it apart, <c>DialogueDeu</c>, or its name and its number,
    /// <c>Mono3</c>; one named nothing, or what every track is named, by its number, <c>Track0</c>. The
    /// number is its place among the sound tracks, from 0, as the Inspector and <c>world.Videos</c> count.
    /// </summary>
    internal static System.Collections.Generic.List<(int Index, string Name)> TrackNames(System.Collections.Generic.IReadOnlyList<AddressTrack> tracks)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal) { TrackKeys };
        var names = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        var spoken = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        foreach (AddressTrack track in tracks)
        {
            names[track.Name] = names.TryGetValue(track.Name, out int count) ? count + 1 : 1;
            string pair = track.Name + "\n" + track.Language;
            spoken[pair] = spoken.TryGetValue(pair, out int said) ? said + 1 : 1;
        }

        var named = new System.Collections.Generic.List<(int Index, string Name)>(tracks.Count);
        for (int index = 0; index < tracks.Count; index++)
        {
            AddressTrack track = tracks[index];
            string number = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            bool told = track.Name.Length > 0 && (tracks.Count == 1 || names[track.Name] < tracks.Count);
            string word = !told ? "Track" + number
                : names[track.Name] == 1 ? Word(track.Name)
                : track.Language.Length > 0 && track.Language != "und" && spoken[track.Name + "\n" + track.Language] == 1 ? Word(track.Name) + Word(track.Language).TrimStart('_')
                : Word(track.Name) + number;
            named.Add((index, Free(word, taken)));
        }

        return named;
    }

    /// <summary>The mesh a part's label names: <c>Mesh0</c> of <c>Mesh0/Primitive1</c>.</summary>
    private static string MeshOf(string label)
    {
        int slash = label.IndexOf('/');
        return slash > 0 ? label.Substring(0, slash) : label;
    }

    /// <summary>
    /// The members a model's materials are named by under <c>Materials</c>: each by its name,
    /// <c>Stone</c>, or by its label where the model names it nothing, <c>Material1</c>; a name two
    /// materials have, or one a key inherits, numbered.
    /// </summary>
    internal static System.Collections.Generic.List<(string Label, string Name)> MaterialNames(System.Collections.Generic.IReadOnlyList<AddressMaterial> materials)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal) { MaterialKeys };
        var named = new System.Collections.Generic.List<(string Label, string Name)>(materials.Count);
        foreach (AddressMaterial material in materials)
        {
            named.Add((material.Label, Free(Word(material.Name is { Length: > 0 } name ? name : material.Label), taken)));
        }

        return named;
    }

    /// <summary>
    /// Each key of <paramref name="root"/> as a game's code names it, by the file it loads:
    /// <c>scenes/moons.scene</c> is <c>Addresses.Scenes.Moons</c>, and a model's clip or mesh by the
    /// file and the piece after <c>#</c>, <c>models/door.gltf#Mesh0/Primitive0</c>
    /// <c>Addresses.Models.Door.Meshes.Frame</c>. A file whose address another has before it has none.
    /// </summary>
    internal static System.Collections.Generic.Dictionary<string, string> KeysByPath(AddressClass root)
    {
        var keys = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        Each(root, (key, named) =>
        {
            keys[key.Entry.Path] = named;
            foreach ((string clip, string name) in key.Clips)
            {
                keys[key.Entry.Path + "#" + clip] = named + "." + name;
            }

            foreach ((string label, string name) in key.Meshes)
            {
                keys[key.Entry.Path + "#" + label] = named + "." + Meshes + "." + name;
            }

            foreach ((string label, string name) in key.Materials)
            {
                keys[key.Entry.Path + "#" + label] = named + "." + Materials + "." + name;
            }
        });
        return keys;
    }

    /// <summary>Each key of <paramref name="root"/> and the classes inside it, with what a game's code names it.</summary>
    /// <summary>
    /// Every value and texture the shaders under <paramref name="root"/> take, by its name in the shader: the
    /// shader's path, whether it is a texture, and its key in full - <c>Shaders.Glow.Speed</c>.
    /// </summary>
    internal static System.Collections.Generic.List<(string Name, string Shader, bool Texture, string Key)> ShaderKeys(AddressClass root)
    {
        var found = new System.Collections.Generic.List<(string Name, string Shader, bool Texture, string Key)>();
        Each(root, (key, named) =>
        {
            foreach ((string value, string name, string _) in key.Values)
            {
                found.Add((value, key.Entry.Path, false, named + "." + name));
            }

            foreach ((string texture, string name) in key.Textures)
            {
                found.Add((texture, key.Entry.Path, true, named + "." + name));
            }
        });
        return found;
    }

    private static void Each(AddressClass root, System.Action<AddressKey, string> each)
    {
        Walk(root, root.Name);

        void Walk(AddressClass at, string prefix)
        {
            foreach (AddressKey key in at.Keys)
            {
                each(key, prefix + "." + key.Name);
            }

            foreach (AddressClass inner in at.Classes)
            {
                Walk(inner, prefix + "." + inner.Name);
            }
        }
    }

    /// <summary>
    /// Of <paramref name="candidates"/>, the one <paramref name="name"/> was most likely meant to be:
    /// the fewest letters added, taken away or changed from it, ignoring case - no more than a third
    /// of it, and at least two; null where none is that near.
    /// </summary>
    internal static string? Nearest(string name, System.Collections.Generic.IEnumerable<string> candidates)
    {
        int most = System.Math.Max(2, name.Length / 3);
        string? best = null;
        int closest = int.MaxValue;
        foreach (string candidate in candidates)
        {
            int distance = Distance(name.ToLowerInvariant(), candidate.ToLowerInvariant());
            if (distance <= most && (distance < closest || (distance == closest && string.CompareOrdinal(candidate, best) < 0)))
            {
                best = candidate;
                closest = distance;
            }
        }

        return best;
    }

    /// <summary>How many letters are added, taken away or changed to make <paramref name="a"/> <paramref name="b"/>.</summary>
    private static int Distance(string a, string b)
    {
        int[] row = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
        {
            row[j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = System.Math.Min(System.Math.Min(row[j] + 1, row[j - 1] + 1), corner + (a[i - 1] == b[j - 1] ? 0 : 1));
                corner = above;
            }
        }

        return row[b.Length];
    }

    /// <summary>The names the labels are written as, each once, in order: <c>Animals</c>.</summary>
    /// <summary>
    /// Names in the order given, each written as a word and made free of the others and of what every
    /// key and <paramref name="kept"/> have: a sliced image's slices, an imported file's images.
    /// </summary>
    internal static System.Collections.Generic.List<(string Given, string Name)> InOrder(System.Collections.Generic.IEnumerable<string> names, string kept)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal) { kept, Slices, SliceKeys, ImageParts, ImageKeys };
        var named = new System.Collections.Generic.List<(string, string)>();
        var met = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (met.Add(name))
            {
                named.Add((name, Free(Word(name), taken)));
            }
        }

        return named;
    }

    internal static System.Collections.Generic.List<(string Label, string Name)> LabelNames(System.Collections.Generic.IEnumerable<string> labels)
    {
        var sorted = new System.Collections.Generic.List<string>(new System.Collections.Generic.HashSet<string>(labels, System.StringComparer.Ordinal));
        sorted.Sort(string.CompareOrdinal);
        var taken = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { Labels };
        var named = new System.Collections.Generic.List<(string, string)>();
        foreach (string label in sorted)
        {
            named.Add((label, Free(Word(label), taken)));
        }

        return named;
    }

    /// <summary><paramref name="name"/>, or it and the first number after it that is not taken; taken from then on.</summary>
    internal static string Free(string name, System.Collections.Generic.HashSet<string> taken)
    {
        string attempt = name;
        for (int number = 2; taken.Contains(attempt); number++)
        {
            attempt = name + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        taken.Add(attempt);
        return attempt;
    }

    /// <summary>A file's name without its extension: <c>moons</c> of <c>moons.scene</c>.</summary>
    private static string Stem(string file)
    {
        int dot = file.LastIndexOf('.');
        return dot > 0 ? file.Substring(0, dot) : file;
    }

    /// <summary>
    /// What an entry is named in the order of: its address, a localized asset's after every other of its
    /// name, so the file it was made of keeps its key, <c>Flag</c>, and it takes <c>FlagLocalized</c>.
    /// </summary>
    private static string Sorted(AddressEntry entry)
    {
        if (entry.Word != "Localized")
        {
            return entry.Address;
        }

        int dot = entry.Address.LastIndexOf('.');
        return dot > 0 ? entry.Address.Substring(0, dot) + char.MaxValue + entry.Address.Substring(dot) : entry.Address;
    }

    /// <summary>A path's extension, small: <c>.glb</c>; empty for none.</summary>
    private static string Extension(string path)
    {
        int dot = path.LastIndexOf('.');
        int slash = path.LastIndexOf('/');
        return dot > slash + 1 ? path.Substring(dot).ToLowerInvariant() : string.Empty;
    }

    /// <summary>The names a clip of a model cannot be given in its type: what a key inherits, the type's own, and what its meshes are under.</summary>
    internal static System.Collections.Generic.HashSet<string> ClipsTaken(string type)
    {
        // And what an imported file's own type keeps the keys of the rest its import made under.
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal)
        {
            type, Meshes, MeshKeys, Materials, MaterialKeys, BlendShapes, BlendShapeKeys,
            Slices, SliceKeys, ImageParts, ImageKeys, DataParts, DataKeys, SoundParts, SoundKeys, PrefabParts, PrefabKeys,
        };
        return taken;
    }

    /// <summary>
    /// A shader's values' and textures' member names in its type, each its name in the shader as a word
    /// (<c>glow_color</c> is <c>GlowColor</c>), past what a key inherits - <c>FromId</c> among it - and the type's own.
    /// </summary>
    internal static (System.Collections.Generic.List<(string Value, string Name, string Type)> Values, System.Collections.Generic.List<(string Texture, string Name)> Textures) ShaderNames(AddressEntry entry, string type)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Inherited, System.StringComparer.Ordinal) { type, "FromId" };
        var values = new System.Collections.Generic.List<(string Value, string Name, string Type)>();
        foreach (AddressShaderValue value in entry.Values)
        {
            string member = Word(value.Name);
            values.Add((value.Name, taken.Contains(member) ? Free(member + "Value", taken) : Free(member, taken), value.Type));
        }

        var textures = new System.Collections.Generic.List<(string Texture, string Name)>();
        foreach (string texture in entry.Textures)
        {
            string member = Word(texture);
            textures.Add((texture, taken.Contains(member) ? Free(member + "Texture", taken) : Free(member, taken)));
        }

        return (values, textures);
    }
}

/// <summary>What kind of asset a key loads, which says which load takes it.</summary>
internal enum AddressKind
{
    /// <summary>A prefab or a model: <c>LoadPrefab</c>.</summary>
    Prefab,

    /// <summary>A clip, a model's or a clip file: <c>LoadClip</c>.</summary>
    Clip,

    /// <summary>A material: <c>LoadMaterial</c>.</summary>
    Material,

    /// <summary>An image: <c>LoadImage</c>.</summary>
    Image,

    /// <summary>A sound: <c>LoadAudioClip</c>.</summary>
    Audio,

    /// <summary>A scene: <c>Scenes.Load</c>.</summary>
    Scene,

    /// <summary>A shader, a game's or a package's, every one of which has a key: <c>LoadShader</c>.</summary>
    Shader,

    /// <summary>A video, which a Video Player plays: <c>world.Videos.Play</c>.</summary>
    Video,

    /// <summary>A font, a <c>.ttf</c>'s or what an importer made: <c>UiElement.SetFont</c>.</summary>
    Font,

    /// <summary>A data asset, a <c>.asset</c> file's or what an importer made, its key typed by its kind: <c>World.Data</c>.</summary>
    Data,

    /// <summary>A mesh an importer made first, which its file's own key loads: <c>LoadMesh</c>.</summary>
    Mesh,
}

/// <summary>An addressable file, as the build reads it from its sidecar.</summary>
/// <param name="Address">What it is loaded by.</param>
/// <param name="Path">Where it is under the assets.</param>
/// <param name="Id">Its identity, thirty-two hexadecimal digits.</param>
/// <param name="Kind">What kind of key loads it.</param>
/// <param name="Word">What its name has after it where its name is taken.</param>
/// <param name="Clips">A model's clips, by their names in it; empty for none.</param>
/// <param name="Meshes">A model's meshes' parts, by their labels and names in it; empty for none.</param>
/// <param name="Materials">A model's materials, by their labels and names in it; empty for none.</param>
internal sealed record AddressEntry(
    string Address,
    string Path,
    string Id,
    AddressKind Kind,
    string Word,
    System.Collections.Generic.IReadOnlyList<string> Clips,
    System.Collections.Generic.IReadOnlyList<AddressMesh> Meshes,
    System.Collections.Generic.IReadOnlyList<AddressMaterial> Materials)
{
    /// <summary>A model's blend shapes, by their names and places in it; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<AddressShape> Shapes { get; init; } = System.Array.Empty<AddressShape>();

    /// <summary>A shader's values, by their names in it and the C# types they hold; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<AddressShaderValue> Values { get; init; } = System.Array.Empty<AddressShaderValue>();

    /// <summary>A shader's textures, by their names in it; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<string> Textures { get; init; } = System.Array.Empty<string>();

    /// <summary>A video's sound tracks, in the file's order; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<AddressTrack> Tracks { get; init; } = System.Array.Empty<AddressTrack>();

    /// <summary>A sliced image's slices, by their names in order: an image file's, or the image an import made first's; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<string> Slices { get; init; } = System.Array.Empty<string>();

    /// <summary>The images an importer made of the file, in order, each by its label and its slices' names; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<AddressImage> Images { get; init; } = System.Array.Empty<AddressImage>();

    /// <summary>A data asset's kind as its key's type names it, <c>global::Game.Weapon</c>; null for anything but a data asset.</summary>
    internal string? DataType { get; init; }

    /// <summary>The data assets an importer made of the file, in order, each by its label and its kind; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<AddressData> Data { get; init; } = System.Array.Empty<AddressData>();

    /// <summary>The sounds an importer made of the file, by their labels in order; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<string> Sounds { get; init; } = System.Array.Empty<string>();

    /// <summary>The prefabs an importer made of the file, by their labels in order; empty for none.</summary>
    internal System.Collections.Generic.IReadOnlyList<string> Prefabs { get; init; } = System.Array.Empty<string>();

    /// <summary>Whether an importer made images, data assets, sounds or prefabs of the file, which its own key carries the keys of.</summary>
    internal bool MadeParts => Images.Count > 0 || Data.Count > 0 || Sounds.Count > 0 || Prefabs.Count > 0;
}

/// <summary>A data asset an importer made of a file, as its sidecar keeps it: what a load takes after <c>#</c>, and its kind.</summary>
/// <param name="Label"><c>Sword</c>.</param>
/// <param name="Type">Its kind as its key's type names it: <c>global::Game.Weapon</c>.</param>
internal sealed record AddressData(string Label, string Type);

/// <summary>An image an importer made of a file, as its sidecar keeps it: what a load takes after <c>#</c>, and its slices' names.</summary>
/// <param name="Label"><c>Sheet</c>.</param>
/// <param name="Slices">Its slices' names, in order; empty for none.</param>
internal sealed record AddressImage(string Label, System.Collections.Generic.IReadOnlyList<string> Slices);

/// <summary>One of a video's sound tracks, as its sidecar keeps it: what the file calls it, its language, and whether it plays by default.</summary>
/// <param name="Name">What the file calls it; empty for nothing.</param>
/// <param name="Language">Its language as the file says it, <c>eng</c> or <c>en-US</c>; <c>und</c> or empty for none.</param>
/// <param name="ByDefault">Whether it plays by default; the others start muted.</param>
internal sealed record AddressTrack(string Name, string Language, bool ByDefault);

/// <summary>A value a shader takes, as the build reads it from the shader: its name there, and the C# type that holds it.</summary>
/// <param name="Name">What the shader calls it: <c>glow_color</c>.</param>
/// <param name="Type">The C# type, written as the keys write it: <c>float</c>, <c>global::System.Numerics.Vector4</c>.</param>
internal sealed record AddressShaderValue(string Name, string Type);

/// <summary>One of a model's blend shapes, as its sidecar keeps it: its name, and its place among its mesh's shapes, or -1 where two meshes have it in different places.</summary>
/// <param name="Name">What the model calls it.</param>
/// <param name="Index">Its place among its mesh's shapes; -1 where it differs between meshes.</param>
internal sealed record AddressShape(string Name, int Index);

/// <summary>A part of a model's mesh, as its sidecar keeps it: what a load takes after <c>#</c>, and the names its key is made of.</summary>
/// <param name="Label"><c>Mesh0/Primitive0</c>.</param>
/// <param name="Mesh">What the model calls its mesh; empty for nothing.</param>
/// <param name="Material">What the model calls its material; null for the default.</param>
internal sealed record AddressMesh(string Label, string Mesh, string? Material);

/// <summary>One of a model's materials, as its sidecar keeps it: what a load takes after <c>#</c>, and the name its key is made of.</summary>
/// <param name="Label"><c>Material0</c>.</param>
/// <param name="Name">What the model calls it; null for nothing.</param>
internal sealed record AddressMaterial(string Label, string? Name);

/// <summary>A class of keys: the keys' root, or a folder of their addresses.</summary>
internal sealed class AddressClass
{
    private readonly System.Collections.Generic.HashSet<string> _taken = new(System.StringComparer.Ordinal);
    private readonly System.Collections.Generic.Dictionary<string, AddressClass> _byFolder = new(System.StringComparer.Ordinal);

    internal AddressClass(string name)
    {
        Name = name;
        _taken.Add(name);
    }

    /// <summary>Its name: the root's, or its folder's written as a word.</summary>
    internal string Name { get; }

    /// <summary>Its folders' classes, in the order they were met.</summary>
    internal System.Collections.Generic.List<AddressClass> Classes { get; } = [];

    /// <summary>Its keys, in order of their addresses.</summary>
    internal System.Collections.Generic.List<AddressKey> Keys { get; } = [];

    /// <summary>Keeps <paramref name="name"/> from every key and folder in it, for what is written beside them.</summary>
    internal void Reserve(string name) => _taken.Add(name);

    /// <summary>The class of the folder <paramref name="folder"/> inside it, made the first time.</summary>
    internal AddressClass Folder(string folder)
    {
        if (!_byFolder.TryGetValue(folder, out AddressClass? found))
        {
            found = new AddressClass(AddressCodeNames.Free(AddressCodeNames.Word(folder), _taken));
            _byFolder[folder] = found;
            Classes.Add(found);
        }

        return found;
    }

    /// <summary>Gives <paramref name="entry"/> a key in it, named for <paramref name="stem"/>.</summary>
    internal void Add(AddressEntry entry, string stem)
    {
        string word = AddressCodeNames.Word(stem);
        string name = _taken.Contains(word) ? AddressCodeNames.Free(word + entry.Word, _taken) : AddressCodeNames.Free(word, _taken);
        string? type = null;
        var clips = new System.Collections.Generic.List<(string Clip, string Name)>();
        var meshes = new System.Collections.Generic.List<(string Label, string Name)>();
        var materials = new System.Collections.Generic.List<(string Label, string Name)>();
        var shapes = new System.Collections.Generic.List<(string Shape, string Name)>();
        if (entry.Clips.Count > 0 || entry.Meshes.Count > 0 || entry.Materials.Count > 0 || entry.Shapes.Count > 0)
        {
            type = AddressCodeNames.Free(name + AddressCodeNames.ModelType, _taken);
            System.Collections.Generic.HashSet<string> taken = AddressCodeNames.ClipsTaken(type);
            foreach (string clip in entry.Clips)
            {
                string member = AddressCodeNames.Word(clip);
                clips.Add((clip, taken.Contains(member) ? AddressCodeNames.Free(member + "Clip", taken) : AddressCodeNames.Free(member, taken)));
            }

            meshes = AddressCodeNames.MeshNames(entry.Meshes);
            materials = AddressCodeNames.MaterialNames(entry.Materials);
            shapes = AddressCodeNames.ShapeNames(entry.Shapes);
        }

        var values = new System.Collections.Generic.List<(string Value, string Name, string Type)>();
        var textures = new System.Collections.Generic.List<(string Texture, string Name)>();
        if (entry.Values.Count > 0 || entry.Textures.Count > 0)
        {
            type = AddressCodeNames.Free(name + AddressCodeNames.ModelType, _taken);
            (values, textures) = AddressCodeNames.ShaderNames(entry, type);
        }

        var tracks = new System.Collections.Generic.List<(int Index, string Name)>();
        if (entry.Tracks.Count > 0)
        {
            type = AddressCodeNames.Free(name + AddressCodeNames.ModelType, _taken);
            tracks = AddressCodeNames.TrackNames(entry.Tracks);
        }

        var slices = new System.Collections.Generic.List<(string Slice, string Name)>();
        var images = new System.Collections.Generic.List<AddressImageKey>();
        var data = new System.Collections.Generic.List<(string Label, string Name, string Type)>();
        var sounds = new System.Collections.Generic.List<(string Label, string Name)>();
        var prefabs = new System.Collections.Generic.List<(string Label, string Name)>();
        if ((entry.Kind == AddressKind.Image && entry.Slices.Count > 0) || entry.MadeParts)
        {
            type ??= AddressCodeNames.Free(name + AddressCodeNames.ModelType, _taken);
            slices = AddressCodeNames.InOrder(entry.Slices, AddressCodeNames.SliceKeys);
            sounds = AddressCodeNames.InOrder(entry.Sounds, AddressCodeNames.SoundKeys);
            prefabs = AddressCodeNames.InOrder(entry.Prefabs, AddressCodeNames.PrefabKeys);
            foreach ((string label, string member) in AddressCodeNames.InOrder(System.Linq.Enumerable.Select(entry.Data, made => made.Label), AddressCodeNames.DataKeys))
            {
                data.Add((label, member, System.Linq.Enumerable.First(entry.Data, found => found.Label == label).Type));
            }

            foreach ((string label, string member) in AddressCodeNames.InOrder(System.Linq.Enumerable.Select(entry.Images, image => image.Label), AddressCodeNames.ImageKeys))
            {
                AddressImage image = System.Linq.Enumerable.First(entry.Images, found => found.Label == label);
                images.Add(new AddressImageKey(label, member, image.Slices.Count > 0 ? member + "Image" : null, AddressCodeNames.InOrder(image.Slices, AddressCodeNames.SliceKeys)));
            }
        }

        Keys.Add(new AddressKey(entry, name, type, clips, meshes, materials, shapes) { Values = values, Textures = textures, Tracks = tracks, Slices = slices, Images = images, Data = data, Sounds = sounds, Prefabs = prefabs });
    }
}

/// <summary>A key as the build writes it.</summary>
/// <param name="Entry">The file it loads.</param>
/// <param name="Name">Its name in its class.</param>
/// <param name="Type">A model's own type, carrying its clips, its meshes and its materials, a shader's, carrying its values and textures, or a video's, carrying its sound tracks; null for any other.</param>
/// <param name="Clips">A model's clips, each by its name in the file and its member's name.</param>
/// <param name="Meshes">A model's meshes' parts, each by its label and its member's name under <c>Meshes</c>.</param>
/// <param name="Materials">A model's materials, each by its label and its member's name under <c>Materials</c>.</param>
/// <param name="Shapes">A model's blend shapes, each by its name and its member's name under <c>BlendShapes</c>.</param>
internal sealed record AddressKey(
    AddressEntry Entry,
    string Name,
    string? Type,
    System.Collections.Generic.List<(string Clip, string Name)> Clips,
    System.Collections.Generic.List<(string Label, string Name)> Meshes,
    System.Collections.Generic.List<(string Label, string Name)> Materials,
    System.Collections.Generic.List<(string Shape, string Name)> Shapes)
{
    /// <summary>A sliced image's slices, each by its name and its member's name under <c>Slices</c>.</summary>
    internal System.Collections.Generic.IReadOnlyList<(string Slice, string Name)> Slices { get; init; } = System.Array.Empty<(string, string)>();

    /// <summary>The images an importer made of the file, each by its label, its member's name under <c>Images</c>, its own type where it is sliced, and its slices.</summary>
    internal System.Collections.Generic.IReadOnlyList<AddressImageKey> Images { get; init; } = System.Array.Empty<AddressImageKey>();

    /// <summary>The data assets an importer made of the file, each by its label, its member's name under <c>Data</c>, and its kind as its key's type names it.</summary>
    internal System.Collections.Generic.IReadOnlyList<(string Label, string Name, string Type)> Data { get; init; } = System.Array.Empty<(string, string, string)>();

    /// <summary>The sounds an importer made of the file, each by its label and its member's name under <c>Sounds</c>.</summary>
    internal System.Collections.Generic.IReadOnlyList<(string Label, string Name)> Sounds { get; init; } = System.Array.Empty<(string, string)>();

    /// <summary>The prefabs an importer made of the file, each by its label and its member's name under <c>Prefabs</c>.</summary>
    internal System.Collections.Generic.IReadOnlyList<(string Label, string Name)> Prefabs { get; init; } = System.Array.Empty<(string, string)>();

    /// <summary>A shader's values, each by its name in the shader, its member's name and its C# type.</summary>
    internal System.Collections.Generic.List<(string Value, string Name, string Type)> Values { get; init; } = [];

    /// <summary>A shader's textures, each by its name in the shader and its member's name.</summary>
    internal System.Collections.Generic.List<(string Texture, string Name)> Textures { get; init; } = [];

    /// <summary>A video's sound tracks, each by its place among them and its member's name under <c>Tracks</c>.</summary>
    internal System.Collections.Generic.List<(int Index, string Name)> Tracks { get; init; } = [];
}

/// <summary>An image an importer made of a file, as its key is written: its label, its member's name, its own type where it is sliced, and its slices' names.</summary>
/// <param name="Label">What a load takes after <c>#</c>: <c>Sheet</c>.</param>
/// <param name="Name">Its member's name under <c>Images</c>.</param>
/// <param name="Type">Its own type, carrying its slices; null for one not sliced, an <c>ImageAddress</c>.</param>
/// <param name="Slices">Its slices, each by its name and its member's name.</param>
internal sealed record AddressImageKey(string Label, string Name, string? Type, System.Collections.Generic.IReadOnlyList<(string Slice, string Name)> Slices);
