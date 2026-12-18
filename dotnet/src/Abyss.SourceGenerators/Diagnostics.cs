using Microsoft.CodeAnalysis;

namespace Abyss.SourceGenerators;

/// <summary>
/// The diagnostics the system generator reports.
/// </summary>
/// <remarks>
/// These exist because the alternative to a compile error is a runtime one, and the runtime ones
/// in this engine are expensive: a mis-declared access is not caught by anything downstream, since
/// the declaration is exactly what the conflict analysis trusts. Anything the compiler can see,
/// the compiler should refuse.
/// </remarks>
internal static class Diagnostics
{
    private const string Category = "AbyssEngine";

    internal static readonly DiagnosticDescriptor MustBeStatic = new(
        id: "ABYSS001",
        title: "System methods must be static",
        messageFormat: "System method '{0}' must be static; a system has no instance to belong to",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor ContainingTypeMustBePartial = new(
        id: "ABYSS002",
        title: "Types containing system methods must be partial",
        messageFormat: "Type '{0}' must be declared partial so the generated registration helper can be added to it",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor DuplicateComponent = new(
        id: "ABYSS003",
        title: "A component may appear only once in a system signature",
        messageFormat: "Component '{0}' appears more than once in system '{1}'; a query cannot select the same component twice",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor ComponentMustBeUnmanaged = new(
        id: "ABYSS004",
        title: "Component types must be unmanaged",
        messageFormat: "'{0}' is not an unmanaged type and cannot be a component; component storage is plain data that the engine never runs a destructor for",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor MixedForms = new(
        id: "ABYSS005",
        title: "Per-entity and per-chunk parameters cannot be mixed",
        messageFormat: "System '{0}' mixes per-entity parameters (ref/in) with per-chunk parameters (Span/ReadOnlySpan); the first is a loop body and the second is the loop itself",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnsupportedParameter = new(
        id: "ABYSS006",
        title: "Unsupported system parameter",
        messageFormat: "Parameter '{0}' of system '{1}' is not a recognized form; use 'ref T' or 'in T' for a component, 'Span<T>' or 'ReadOnlySpan<T>' for a whole chunk, a list ('DynamicList<T>', 'ListColumn<T>' and their read-only forms), children or a name ('ChildrenView', 'ChildrenColumn', 'NameView', 'NameColumn'), 'Res<T>' or 'ResMut<T>' for a resource, or 'in SystemContext'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor MustNotBeGeneric = new(
        id: "ABYSS007",
        title: "System methods must not be generic",
        messageFormat: "System method '{0}' must not be generic; components are resolved to concrete ids at registration",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor MustHaveAComponent = new(
        id: "ABYSS008",
        title: "A system must take a component, a resource or the context",
        messageFormat: "System '{0}' takes no component, no resource and no context, so it can reach nothing of the world",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// The per-entity form calls the body once per entity, and the JIT declines to inline it at
    /// its default budget. Measured at 3-5x slower over 500,000 entities, varying with how the
    /// JIT happens to lay the loop out - and the attribute closes the gap entirely, bringing it
    /// level with a hand-written chunk loop.
    /// </summary>
    /// <remarks>
    /// A warning rather than a suggestion because the cliff is steep, silent, and only visible in
    /// a profiler. It does not apply to the per-chunk form, where the call happens once per chunk
    /// and costs nothing.
    /// </remarks>
    internal static readonly DiagnosticDescriptor ShouldBeAggressivelyInlined = new(
        id: "ABYSS010",
        title: "Per-entity systems should be aggressively inlined",
        messageFormat: "System '{0}' is called once per entity; mark it [MethodImpl(MethodImplOptions.AggressiveInlining)] or the JIT will not inline it, which measured 3-5x slower over 500,000 entities",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor MustReturnVoid = new(
        id: "ABYSS009",
        title: "System methods must return void",
        messageFormat: "System method '{0}' must return void; nothing consumes a system's return value",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor ComponentMustBePartial = new(
        id: "ABYSS011",
        title: "Described components must be partial",
        messageFormat: "Struct '{0}' must be declared partial so its field table can be added to it",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor DescribedComponentMustBeUnmanaged = new(
        id: "ABYSS012",
        title: "Described components must be unmanaged",
        messageFormat: "'{0}' is not an unmanaged type and cannot be a component; component storage is plain data that the engine never runs a destructor for",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// A field whose type the engine has no way to describe.
    /// </summary>
    /// <remarks>
    /// A warning rather than an error, and deliberately. The engine describes eight kinds of
    /// value, and a component with one <c>short</c> in it is still worth inspecting for
    /// everything else it holds - refusing to compile would trade a whole panel for one row. What
    /// would be wrong is saying nothing, because the field is then missing from the inspector with
    /// no explanation anywhere.
    /// </remarks>
    internal static readonly DiagnosticDescriptor UndescribableField = new(
        id: "ABYSS013",
        title: "Field type cannot be described to the engine",
        messageFormat: "Field '{0}' has type '{1}', which the engine cannot describe; it will be stored but will not appear in an inspector",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// A component with fields, none of which the engine can describe.
    /// </summary>
    /// <remarks>
    /// The attribute was applied expecting an inspectable component, and produced one that is not.
    /// A marker component, with no fields at all, is a tag and is not warned about: a game registers
    /// its components through the attribute alone.
    /// </remarks>
    internal static readonly DiagnosticDescriptor NothingToDescribe = new(
        id: "ABYSS014",
        title: "Component has no describable fields",
        messageFormat: "Component '{0}' has fields, but none the engine can describe, so none of them appears in the Inspector",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// A <c>[Range]</c> that cannot bound the field it is on.
    /// </summary>
    /// <remarks>
    /// A warning rather than a failed build: the field is still shown, as an ordinary number, and
    /// everything else about the component still works. The message says which of the three it is:
    /// not a number, not two finite numbers with the smaller first, or no whole number between them.
    /// </remarks>
    internal static readonly DiagnosticDescriptor RangeCannotBound = new(
        id: "ABYSS015",
        title: "Range cannot bound this field",
        messageFormat: "[Range] on '{0}' does nothing: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A parallel system that would write a resource from several threads at once.</summary>
    internal static readonly DiagnosticDescriptor ParallelCannotWriteResource = new(
        id: "ABYSS016",
        title: "A parallel system cannot write a resource",
        messageFormat: "System '{0}' runs its chunks a slice at a time on several threads, so it cannot take ResMut<{1}>: the slices would write it at once. Take Res<{1}>, or write it in a system that is not parallel.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A parallel system with no chunks to share out.</summary>
    internal static readonly DiagnosticDescriptor ParallelNeedsComponents = new(
        id: "ABYSS017",
        title: "A parallel system must touch a component",
        messageFormat: "System '{0}' is marked Parallel but touches no component, so it has no chunks to run a slice at a time",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A parallel system's body using what a slice is refused.</summary>
    internal static readonly DiagnosticDescriptor ParallelRefusesContextMember = new(
        id: "ABYSS018",
        title: "A parallel system cannot use what changes the world",
        messageFormat: "System '{0}' runs on several threads at once, so it cannot use context.{1}; record, draw and write in a system that is not parallel",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A class marked <c>[Preferences]</c> that cannot be made, or given its generated part.</summary>
    internal static readonly DiagnosticDescriptor PreferencesMustBeMakeable = new(
        id: "ABYSS019",
        title: "Preferences must be a partial class the engine can make",
        messageFormat: "'{0}' must be a partial class, not abstract, static or generic, inside partial types, with a constructor that takes nothing, so its preferences can be made and read",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A public member of a class marked <c>[Preferences]</c> that is not written or read.</summary>
    internal static readonly DiagnosticDescriptor PreferenceNotKept = new(
        id: "ABYSS020",
        title: "Member is not kept with the preferences",
        messageFormat: "'{0}' of type '{1}' is not kept with the preferences: {2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A <c>[Preferences]</c> name the engine would refuse as a file's, or one it keeps for itself.</summary>
    internal static readonly DiagnosticDescriptor PreferencesNameRefused = new(
        id: "ABYSS021",
        title: "Preferences name is no file of a player's",
        messageFormat: "The preferences name '{0}' cannot be used: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A game's <c>settings/input.json</c> that is not input actions, so its actions are not named in code.</summary>
    internal static readonly DiagnosticDescriptor InputActionsUnread = new(
        id: "ABYSS022",
        title: "The game's input actions could not be read",
        messageFormat: "settings/input.json is not input actions, so Actions is not written: {0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A game's <c>settings/layers.json</c> that is not layers, so only Default is named in code.</summary>
    internal static readonly DiagnosticDescriptor LayersUnread = new(
        id: "ABYSS029",
        title: "The game's layers could not be read",
        messageFormat: "settings/layers.json is not layers, so Layers names Default alone: {0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>Project settings whose title or file is the engine's own, or no file's name.</summary>
    internal static readonly DiagnosticDescriptor SettingsMisnamed = new(
        id: "ABYSS030",
        title: "Project settings cannot be called that",
        messageFormat: "{0} cannot be project settings called that: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A kind of data asset with no title, which the Create menu offers it by.</summary>
    internal static readonly DiagnosticDescriptor DataAssetUntitled = new(
        id: "ABYSS031",
        title: "A kind of data asset needs a title",
        messageFormat: "{0} is a kind of data asset with no title, which the Create menu offers it by",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A reference to a data asset of a struct that is no kind of data asset.</summary>
    internal static readonly DiagnosticDescriptor NoDataAsset = new(
        id: "ABYSS032",
        title: "A reference names no kind of data asset",
        messageFormat: "'{0}' names a {1}, which is no kind of data asset: mark it [DataAsset]",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A game's <c>.ui</c> file that is not a UI document, so no class is written for it.</summary>
    internal static readonly DiagnosticDescriptor UiDocumentUnread = new(
        id: "ABYSS023",
        title: "A UI document could not be read",
        messageFormat: "This is not a UI document, so its class is not written: {0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>Two of a game's UI documents naming one class, which only one of them can have.</summary>
    internal static readonly DiagnosticDescriptor UiClassTwice = new(
        id: "ABYSS024",
        title: "Two UI documents name one class",
        messageFormat: "Another UI document names its class '{0}' already, so this one's is not written: name one of them another",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A UI document the editor has not yet given an identity, so its class is written but never made.</summary>
    internal static readonly DiagnosticDescriptor UiDocumentUnknown = new(
        id: "ABYSS025",
        title: "A UI document has no identity yet",
        messageFormat: "'{0}' is written, but the engine will not make it as the document is shown: the document has no identity until the editor opens the project",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>Two elements of a UI document with one id, which its class finds the elements by.</summary>
    internal static readonly DiagnosticDescriptor UiElementIdTwice = new(
        id: "ABYSS033",
        title: "Two elements of a UI document have one id",
        messageFormat: "{0} and {1} are both element {2}, so the class finds one element for both: write another id for one of them in the file",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A game's or a package's code naming a blend shape of one of its models by a string, where the build writes the shape's key.</summary>
    internal static readonly DiagnosticDescriptor ShapeByAString = new(
        id: "ABYSS043",
        title: "A blend shape is named by a string, not by its key",
        messageFormat: "'{0}' is a blend shape of {1}: its weight is set by its key, {2}, which a build checks where the model changes; a string names a shape of a model the game downloads",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A game's or a package's code naming a value or a texture of one of its shaders by a string, where the build writes its key.</summary>
    internal static readonly DiagnosticDescriptor ShaderValueByAString = new(
        id: "ABYSS072",
        title: "A shader's value is named by a string, not by its key",
        messageFormat: "'{0}' is a {1} of {2}: set it by its key, {3}, which a build checks where the shader changes; a string names one of a shader the game picks as it runs",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A game's or a package's code blocking on a task on the engine thread, which a task resuming there never lets finish.</summary>
    internal static readonly DiagnosticDescriptor TaskBlockedOn = new(
        id: "ABYSS044",
        title: "A task is blocked on rather than awaited",
        messageFormat: "{0} blocks the engine thread until the task finishes, and a task that resumes on the engine thread then never does: the game freezes; await the task instead, which costs nothing once it has finished",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A game's or a package's code loading an asset by a string, or making a key of one, where it loads by the key the build writes.</summary>
    internal static readonly DiagnosticDescriptor LoadedByAString = new(
        id: "ABYSS026",
        title: "An asset is loaded by a string, not by its key",
        messageFormat: "{0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// A game's type outside the game's root namespace, or a package's outside the package's, where
    /// another's of the same name could be taken for it: components are named in full, by their
    /// namespaces, so every type of a game or a package is in its own.
    /// </summary>
    internal static readonly DiagnosticDescriptor OutsideRootNamespace = new(
        id: "ABYSS027",
        title: "A game's or a package's type is outside its namespace",
        messageFormat: "'{0}' is in {1}; {3} types are in its namespace, {2}, or one inside it, so that none is taken for another's of the same name",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// A game's entry point is not marked <c>[STAThread]</c>. Its window opens on that thread, and
    /// on Windows the window library sets up drag and drop for every window, which works in a
    /// single-threaded apartment alone: on .NET's own, a multithreaded one, it panics as the window
    /// opens, saying so in COM's words and none of the game's.
    /// </summary>
    internal static readonly DiagnosticDescriptor MainNotSingleThreaded = new(
        id: "ABYSS028",
        title: "A game's Main is not [STAThread]",
        messageFormat: "{0} the game's entry point and not [STAThread]: the game's window opens on its thread, and on Windows a window's drag and drop works only in a single-threaded apartment; {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>A [JSImport] method that is no static partial method without a body, of a class the engine can write the other half of.</summary>
    internal static readonly DiagnosticDescriptor JSImportMustBePartial = new(
        id: "ABYSS034",
        title: "A [JSImport] method must be static and partial",
        messageFormat: "{0} is marked [JSImport], so its body is the engine's: it is a static partial method with no body, of a partial class that is not generic, with no ref, out or in parameters",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JSImport] method whose function the game's script for its class does not export, so the call fails in a browser.</summary>
    internal static readonly DiagnosticDescriptor JSFunctionMissing = new(
        id: "ABYSS035",
        title: "A [JSImport] method's function is not in its script",
        messageFormat: "{0} calls {1} in web/{2}.js, which {3}: the call fails in a browser",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A stand-in method whose parameters or result are not its [JSImport] method's, so it cannot answer for it.</summary>
    internal static readonly DiagnosticDescriptor JSStandInDiffers = new(
        id: "ABYSS036",
        title: "A stand-in method differs from its [JSImport] method",
        messageFormat: "{0} cannot stand in for {1}: it is public or internal, static, and takes and gives what it does, and it is {2} where {1} is {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JSImport] or [JSExport] method taking or giving what does not cross between a game and its page.</summary>
    internal static readonly DiagnosticDescriptor JSTypeDoesNotCross = new(
        id: "ABYSS037",
        title: "What a method takes or gives does not cross to the page",
        messageFormat: "{0}'s {1} is {2}, which does not cross to the page: {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JSExport] method the page cannot call: not static, generic, private, or taking by reference.</summary>
    internal static readonly DiagnosticDescriptor JSExportMustBeStatic = new(
        id: "ABYSS038",
        title: "A [JSExport] method must be static and reachable",
        messageFormat: "{0} is marked [JSExport], so the page calls it: it is a public or internal static method of a class that is not generic or private, with no ref, out or in parameters",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>Two [JSExport] methods the page would call by one name: overloads, or two classes of one name.</summary>
    internal static readonly DiagnosticDescriptor JSExportTwice = new(
        id: "ABYSS039",
        title: "Two [JSExport] methods have one name on the page",
        messageFormat: "{0} and {1} are both {2} to the page, which calls a method by its class's name and its own, so {1} is not given to it: name one of them another",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [ColorUsage] on a field that holds no color: one not a Vector3 or a Vector4.</summary>
    internal static readonly DiagnosticDescriptor ColorUsageNoColor = new(
        id: "ABYSS040",
        title: "ColorUsage is for a Vector3 or a Vector4",
        messageFormat: "[ColorUsage] on '{0}' does nothing: it holds a {1}, and a color is a Vector3 or a Vector4",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// A SharedText in what is no component nor list - an animation event, a project's settings, a
    /// kind of data asset, a window's state, a resource - which holds no text the engine keeps.
    /// </summary>
    internal static readonly DiagnosticDescriptor SharedTextNotHeld = new(
        id: "ABYSS041",
        title: "A SharedText is a component's or a list's",
        messageFormat: "'{0}' in {1} is a SharedText, which only a component or a list holds; hold its text in a FixedText64",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor StringTableUnread = new(
        id: "ABYSS042",
        title: "A string table cannot be read",
        messageFormat: "The string table {0} cannot be read, so code has no keys of it: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// A language's text of a string naming an argument the default language's text does not: code fills
    /// a string in with the default's arguments, so it has no parameter for it and players see it as written.
    /// </summary>
    internal static readonly DiagnosticDescriptor StringArgumentStray = new(
        id: "ABYSS070",
        title: "A translation names an argument its string does not have",
        messageFormat: "{0} in {1} names {{{2}}} in {3}, which its {4} text does not, so code has no parameter for it and players see it as written: name the argument in the {4} text too, or fix its name in {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A string with more arguments than a method of its own takes: it is a key, filled in with Format.</summary>
    internal static readonly DiagnosticDescriptor StringArgumentsTooMany = new(
        id: "ABYSS071",
        title: "A string has more arguments than code fills in by name",
        messageFormat: "{0} in {1} has {2} arguments, more than the {3} code fills in by name, so it is a key: fill it in with Localization.Format and each argument's name",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A settings struct holding what has no fixed size, which systems could not read: a class holds it instead.</summary>
    internal static readonly DiagnosticDescriptor SettingsStructNotFixed = new(
        id: "ABYSS045",
        title: "A settings struct holds fixed-size data alone",
        messageFormat: "{0} is a settings struct, so systems can read it, and it can hold only fixed-size data: '{1}' is {2}. Make {0} a class if only C# reads it, or give '{1}' a fixed-size type such as FixedList64<T> or FixedText64.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A settings class that cannot be made, or given its generated part.</summary>
    internal static readonly DiagnosticDescriptor SettingsClassNotMakeable = new(
        id: "ABYSS046",
        title: "A settings class is partial, with a constructor that takes nothing",
        messageFormat: "{0} cannot be project settings: it must be a partial class, not abstract, static or generic, inside partial types, with a constructor that takes nothing",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A public member of settings that are a class, or of a class they hold, that is not written or read.</summary>
    internal static readonly DiagnosticDescriptor SettingNotKept = new(
        id: "ABYSS047",
        title: "Member is not kept with the settings",
        messageFormat: "'{0}' of type '{1}' is not kept in the settings' file: {2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A class settings hold that cannot be made, read and described: not partial, not this project's, or holding itself.</summary>
    internal static readonly DiagnosticDescriptor SettingsDataNotMakeable = new(
        id: "ABYSS048",
        title: "A class settings hold is partial and this project's",
        messageFormat: "{0}, which '{1}' holds, cannot be kept in settings: {2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A class deriving from <c>SettingsRules&lt;T&gt;</c> that cannot be made, or checks no settings class of its project's.</summary>
    internal static readonly DiagnosticDescriptor SettingsRulesNotUsable = new(
        id: "ABYSS049",
        title: "Settings rules cannot check their settings",
        messageFormat: "{0} cannot check its settings: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>[Keys] or [KeyName] on a member that cannot make keys or name one.</summary>
    internal static readonly DiagnosticDescriptor SettingsKeysMisplaced = new(
        id: "ABYSS051",
        title: "A member of settings cannot make keys",
        messageFormat: "{0} cannot be on '{1}': {2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>Two lists of settings that would give a game the same class of keys.</summary>
    internal static readonly DiagnosticDescriptor SettingsKeysTwice = new(
        id: "ABYSS052",
        title: "Two lists make the same class of keys",
        messageFormat: "{0} and {1} both make the keys {2}, so the game has the first's alone: give one of them another name",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A settings file a game's keys are written from, which cannot be read, or one of whose names no key can have.</summary>
    internal static readonly DiagnosticDescriptor SettingsKeysUnread = new(
        id: "ABYSS053",
        title: "A settings file's keys cannot all be written",
        messageFormat: "{0}: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A UI document's class that does not end in View, as every one does.</summary>
    internal static readonly DiagnosticDescriptor UiClassNotView = new(
        id: "ABYSS056",
        title: "A UI document's class does not end in View",
        messageFormat: "{0} does not end in View, as every UI document's class does: name it {1} in the document's Inspector, which renames it in its script too",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A UI document's class declared partial in two namespaces, so its half cannot tell which is its own.</summary>
    internal static readonly DiagnosticDescriptor UiClassInNamespaces = new(
        id: "ABYSS055",
        title: "A UI document's class is declared in two namespaces",
        messageFormat: "{0} is declared partial in {1}, so the half the document writes cannot tell which is its own: rename one of them",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>Project settings whose Parent is no settings, or whose pages above lead back to them.</summary>
    internal static readonly DiagnosticDescriptor SettingsParentUnusable = new(
        id: "ABYSS054",
        title: "Project settings cannot be under their Parent's page",
        messageFormat: "{0} cannot be under its Parent's page: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>An attribute on a member of settings that are a class that cannot check what the member holds.</summary>
    internal static readonly DiagnosticDescriptor SettingsAttributeMisplaced = new(
        id: "ABYSS050",
        title: "An attribute cannot check this member of settings",
        messageFormat: "{0} cannot check '{1}': {2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JavaImport] method that is no static partial method without a body, of a class the engine can write the other half of.</summary>
    internal static readonly DiagnosticDescriptor JavaImportMustBePartial = new(
        id: "ABYSS057",
        title: "A [JavaImport] method must be static and partial",
        messageFormat: "{0} is marked [JavaImport], so its body is the engine's: it is a static partial method with no body, of a partial class that is not generic, with no ref, out or in parameters",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JavaImport] or [JavaExport] method taking or giving what does not cross to Java.</summary>
    internal static readonly DiagnosticDescriptor JavaTypeDoesNotCross = new(
        id: "ABYSS058",
        title: "What a method takes or gives does not cross to Java",
        messageFormat: "{0}'s {1} is {2}, which does not cross to Java: {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A stand-in method whose parameters or result are not its [JavaImport] method's, so it cannot answer for it.</summary>
    internal static readonly DiagnosticDescriptor JavaStandInDiffers = new(
        id: "ABYSS059",
        title: "A stand-in method differs from its [JavaImport] method",
        messageFormat: "{0} cannot stand in for {1}: it is public or internal, static, and takes and gives what it does, and it is {2} where {1} is {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JavaImport] or [JavaExport] method outside a package, which has no Java of its own.</summary>
    internal static readonly DiagnosticDescriptor JavaImportOutsidePackage = new(
        id: "ABYSS060",
        title: "A [JavaImport] or [JavaExport] method is a package's",
        messageFormat: "{0} is marked [{1}], and only a package has Java, in its android folder: move it into a package",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JavaExport] method its entry point cannot call: not static, returning a value, generic, or out of reach.</summary>
    internal static readonly DiagnosticDescriptor JavaExportMustBeStatic = new(
        id: "ABYSS061",
        title: "A [JavaExport] method must be static and reachable",
        messageFormat: "{0} is marked [JavaExport], so Java calls it: it is a public or internal static method that returns nothing, of a public or internal class that is not generic, with no ref, out or in parameters",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [JavaExport] method in a project that refuses unsafe code, which its entry point is bound to Java with.</summary>
    internal static readonly DiagnosticDescriptor JavaExportNeedsUnsafe = new(
        id: "ABYSS062",
        title: "A [JavaExport] method's package has no Java",
        messageFormat: "{0} is marked [JavaExport], and its package has no android folder for the Java that calls it",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [SwiftImport] method that is no static partial method without a body, of a class the engine can write the other half of.</summary>
    internal static readonly DiagnosticDescriptor SwiftImportMustBePartial = new(
        id: "ABYSS063",
        title: "A [SwiftImport] method must be static and partial",
        messageFormat: "{0} is marked [SwiftImport], so its body is the engine's: it is a static partial method with no body, of a partial class that is not generic, with no ref, out or in parameters",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [SwiftImport] method taking or giving what does not cross to Swift.</summary>
    internal static readonly DiagnosticDescriptor SwiftTypeDoesNotCross = new(
        id: "ABYSS064",
        title: "What a method takes or gives does not cross to Swift",
        messageFormat: "{0}'s {1} is {2}, which does not cross to Swift: {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A stand-in method whose parameters or result are not its [SwiftImport] method's, so it cannot answer for it.</summary>
    internal static readonly DiagnosticDescriptor SwiftStandInDiffers = new(
        id: "ABYSS065",
        title: "A stand-in method differs from its [SwiftImport] method",
        messageFormat: "{0} cannot stand in for {1}: it is public or internal, static, and takes and gives what it does, and it is {2} where {1} is {3}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [SwiftImport] or [SwiftExport] method outside a package, which has no Swift of its own.</summary>
    internal static readonly DiagnosticDescriptor SwiftImportOutsidePackage = new(
        id: "ABYSS066",
        title: "A [SwiftImport] or [SwiftExport] method is a package's",
        messageFormat: "{0} is marked [{1}], and only a package has Swift, in its ios folder: move it into a package",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [SwiftImport] or [SwiftExport] method of a package with no Swift, whose project refuses the unsafe code that crosses to it.</summary>
    internal static readonly DiagnosticDescriptor SwiftWithoutSwift = new(
        id: "ABYSS067",
        title: "A [SwiftImport] or [SwiftExport] method's package has no Swift",
        messageFormat: "{0} is marked [{1}], and its package has no Swift in ios/swift for it to cross to",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A [SwiftExport] method its entry point cannot call: not static, returning a value, generic, or out of reach.</summary>
    internal static readonly DiagnosticDescriptor SwiftExportMustBeStatic = new(
        id: "ABYSS068",
        title: "A [SwiftExport] method must be static and reachable",
        messageFormat: "{0} is marked [SwiftExport], so Swift calls it: it is a public or internal static method that returns nothing, of a public or internal class that is not generic, with no ref, out or in parameters",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>Code that uses a package the Build Profile picked in the editor leaves out of its builds, where they would not compile.</summary>
    internal static readonly DiagnosticDescriptor LeftOutPackage = new(
        id: "ABYSS069",
        title: "Code uses a package the picked Build Profile leaves out",
        messageFormat: "{0} is {1}'s, which {2}'s builds leave out, so they would not compile here: keep it inside an #if of a symbol only the profiles taking {1} have, or put {1} into {2}'s builds in Package Manager",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A message the build cannot make one: not partial, inside a type that is not, or generic.</summary>
    internal static readonly DiagnosticDescriptor NetMessageNotPartial = new(
        id: "ABYSS073",
        title: "A network message must be a partial struct",
        messageFormat: "'{0}' must be a partial struct, not generic, inside partial types, so the build can make it a network message",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A message holding a reference, which cannot cross as its bytes.</summary>
    internal static readonly DiagnosticDescriptor NetMessageHoldsReference = new(
        id: "ABYSS074",
        title: "A network message holds only values",
        messageFormat: "'{0}' holds a reference - a string, an array, a class - and a network message crosses as its bytes: hold text in a FixedText64, and a list in a FixedList8",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A message holding a number that means something only in this running copy of the game, which the other side misreads.</summary>
    internal static readonly DiagnosticDescriptor NetMessageHoldsLocalNumber = new(
        id: "ABYSS075",
        title: "A network message holds a number of this copy of the game alone",
        messageFormat: "'{0}' in {1} holds a {2}, a number that means something only in this running copy of the game, so the other side of the network reads it as something else or nothing: send what both sides know instead, such as a NetPlayer or a number of the game's own",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A component copied to a server's players holds a number that means something only in this copy of the game.</summary>
    internal static readonly DiagnosticDescriptor ReplicatedHoldsLocalNumber = new(
        id: "ABYSS076",
        title: "A replicated component holds a number of this copy of the game alone",
        messageFormat: "'{0}' in {1} holds a {2}, a number that means something only in this running copy of the game, so a player's copy reads it as something else or nothing: hold what every copy knows instead, such as a NetPlayer, an EntityRef or a number of the game's own",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A player's input holds a number that means something only in this copy of the game.</summary>
    internal static readonly DiagnosticDescriptor NetInputHoldsLocalNumber = new(
        id: "ABYSS077",
        title: "An input holds a number of this copy of the game alone",
        messageFormat: "'{0}' in {1} holds a {2}, a number that means something only in this running copy of the game, so the server reads it as something else or nothing: hold what every copy knows instead, such as an EntityRef or a number of the game's own",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>An input the build cannot make one: not partial, inside a type that is not, or generic.</summary>
    internal static readonly DiagnosticDescriptor NetInputNotPartial = new(
        id: "ABYSS078",
        title: "An input must be a partial struct",
        messageFormat: "'{0}' must be a partial struct, not generic, inside partial types, so the build can make it an input",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A system marked predicted that is not a fixed system, or is an input system.</summary>
    internal static readonly DiagnosticDescriptor PredictedNotFixed = new(
        id: "ABYSS079",
        title: "A predicted system must be a fixed system",
        messageFormat: "'{0}' is predicted but not a fixed system: mark it [AbyssSystem(Fixed = true, Predicted = true)], as only fixed systems run again over the steps a correction asks for, and an input system sets the inputs they run with",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>An analytics event the build cannot make one: not partial, inside a type that is not, generic or static.</summary>
    internal static readonly DiagnosticDescriptor AnalyticsEventNotPartial = new(
        id: "ABYSS080",
        title: "An analytics event must be a partial type",
        messageFormat: "'{0}' must be a partial struct or class, not generic or static, inside partial types, so the build can make it an analytics event",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>An event's or a field's name a service would refuse.</summary>
    internal static readonly DiagnosticDescriptor AnalyticsNameRefused = new(
        id: "ABYSS081",
        title: "An analytics event's name is refused",
        messageFormat: "'{1}' would be sent as '{0}', which analytics services refuse: {2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>A field of an event whose type no service takes.</summary>
    internal static readonly DiagnosticDescriptor AnalyticsFieldNotSent = new(
        id: "ABYSS082",
        title: "An analytics event's field cannot be sent",
        messageFormat: "'{0}' of {1} is a {2}, which analytics cannot send: hold text, a number, a bool or an enum",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>An event with more fields than a service takes.</summary>
    internal static readonly DiagnosticDescriptor AnalyticsEventTooManyFields = new(
        id: "ABYSS083",
        title: "An analytics event has too many fields",
        messageFormat: "'{0}' has {1} fields, and analytics services take at most 25 in one event: send two events",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
