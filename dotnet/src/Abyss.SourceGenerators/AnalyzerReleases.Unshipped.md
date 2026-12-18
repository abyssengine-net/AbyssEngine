; Diagnostics reported by the AbyssEngine system generator.
; Format: https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------------------------------------------------------------------
ABYSS001 | AbyssEngine | Error | System methods must be static.
ABYSS002 | AbyssEngine | Error | Types containing system methods must be partial.
ABYSS003 | AbyssEngine | Error | A component may appear only once in a system signature.
ABYSS004 | AbyssEngine | Error | Component types must be unmanaged.
ABYSS005 | AbyssEngine | Error | Per-entity and per-chunk parameters cannot be mixed.
ABYSS006 | AbyssEngine | Error | Unsupported system parameter.
ABYSS007 | AbyssEngine | Error | System methods must not be generic.
ABYSS008 | AbyssEngine | Error | A system must take a component, a resource or the context.
ABYSS009 | AbyssEngine | Error | System methods must return void.
ABYSS010 | AbyssEngine | Warning | Per-entity systems should be aggressively inlined.
ABYSS011 | AbyssEngine | Error | Described components must be partial.
ABYSS012 | AbyssEngine | Error | Described components must be unmanaged.
ABYSS013 | AbyssEngine | Warning | Field type cannot be described to the engine.
ABYSS014 | AbyssEngine | Warning | Component has no describable fields.
ABYSS015 | AbyssEngine | Warning | Range cannot bound this field.
ABYSS016 | AbyssEngine | Error | A parallel system cannot write a resource.
ABYSS017 | AbyssEngine | Error | A parallel system must touch a component.
ABYSS018 | AbyssEngine | Error | A parallel system cannot use what changes the world.
ABYSS019 | AbyssEngine | Error | Preferences must be a partial class the engine can make.
ABYSS020 | AbyssEngine | Warning | Member is not kept with the preferences.
ABYSS021 | AbyssEngine | Error | Preferences name is no file of a player's.
ABYSS022 | AbyssEngine | Warning | The game's input actions could not be read.
ABYSS023 | AbyssEngine | Warning | A UI document could not be read.
ABYSS024 | AbyssEngine | Error | Two UI documents name one class.
ABYSS025 | AbyssEngine | Warning | A UI document has no identity yet.
ABYSS026 | AbyssEngine | Error | An asset is loaded by a string, not by its key.
ABYSS027 | AbyssEngine | Error | A game's or a package's type is outside its namespace.
ABYSS028 | AbyssEngine | Error | A game's Main is not [STAThread].
ABYSS029 | AbyssEngine | Warning | The game's layers could not be read.
ABYSS030 | AbyssEngine | Error | Project settings cannot be called that.
ABYSS031 | AbyssEngine | Error | A kind of data asset needs a title.
ABYSS032 | AbyssEngine | Error | A reference names no kind of data asset.
ABYSS033 | AbyssEngine | Warning | Two elements of a UI document have one id.
ABYSS034 | AbyssEngine | Error | A [JSImport] method must be static and partial.
ABYSS035 | AbyssEngine | Warning | A [JSImport] method's function is not in its script.
ABYSS036 | AbyssEngine | Error | A stand-in method differs from its [JSImport] method.
ABYSS037 | AbyssEngine | Error | What a method takes or gives does not cross to the page.
ABYSS038 | AbyssEngine | Error | A [JSExport] method must be static and reachable.
ABYSS039 | AbyssEngine | Error | Two [JSExport] methods have one name on the page.
ABYSS040 | AbyssEngine | Warning | ColorUsage is for a Vector3 or a Vector4.
ABYSS041 | AbyssEngine | Error | A SharedText is a component's or a list's.
ABYSS042 | AbyssEngine | Warning | A string table cannot be read.
ABYSS043 | AbyssEngine | Error | A blend shape is named by a string, not by its key.
ABYSS044 | AbyssEngine | Error | A task is blocked on rather than awaited.
ABYSS045 | AbyssEngine | Error | A settings struct holds fixed-size data alone.
ABYSS046 | AbyssEngine | Error | A settings class is partial, with a constructor that takes nothing.
ABYSS047 | AbyssEngine | Warning | Member is not kept with the settings.
ABYSS048 | AbyssEngine | Error | A class settings hold is partial and this project's.
ABYSS049 | AbyssEngine | Error | Settings rules cannot check their settings.
ABYSS050 | AbyssEngine | Error | An attribute cannot check this member of settings.
ABYSS051 | AbyssEngine | Error | A member of settings cannot make keys.
ABYSS052 | AbyssEngine | Error | Two lists make the same class of keys.
ABYSS053 | AbyssEngine | Warning | A settings file's keys cannot all be written.
ABYSS054 | AbyssEngine | Error | Project settings cannot be under their Parent's page.
ABYSS055 | AbyssEngine | Error | A UI document's class is declared in two namespaces.
ABYSS056 | AbyssEngine | Error | A UI document's class does not end in View.
ABYSS057 | AbyssEngine | Error | A [JavaImport] method must be static and partial.
ABYSS058 | AbyssEngine | Error | What a method takes or gives does not cross to Java.
ABYSS059 | AbyssEngine | Error | A stand-in method differs from its [JavaImport] method.
ABYSS060 | AbyssEngine | Error | A [JavaImport] or [JavaExport] method is a package's.
ABYSS061 | AbyssEngine | Error | A [JavaExport] method must be static and reachable.
ABYSS062 | AbyssEngine | Error | A [JavaExport] method's package has no Java.
ABYSS063 | AbyssEngine | Error | A [SwiftImport] method must be static and partial.
ABYSS064 | AbyssEngine | Error | What a method takes or gives does not cross to Swift.
ABYSS065 | AbyssEngine | Error | A stand-in method differs from its [SwiftImport] method.
ABYSS066 | AbyssEngine | Error | A [SwiftImport] or [SwiftExport] method is a package's.
ABYSS067 | AbyssEngine | Error | A [SwiftImport] or [SwiftExport] method's package has no Swift.
ABYSS068 | AbyssEngine | Error | A [SwiftExport] method must be static and reachable.
ABYSS069 | AbyssEngine | Error | Code uses a package the picked Build Profile leaves out.
ABYSS070 | AbyssEngine | Warning | A translation names an argument its string does not have.
ABYSS071 | AbyssEngine | Warning | A string has more arguments than code fills in by name.
ABYSS072 | AbyssEngine | Warning | A shader's value is named by a string, not by its key.
ABYSS073 | AbyssEngine | Error | A network message must be a partial struct.
ABYSS074 | AbyssEngine | Error | A network message holds only values.
ABYSS075 | AbyssEngine | Warning | A network message holds a number of this copy of the game alone.
ABYSS076 | AbyssEngine | Warning | A replicated component holds a number of this copy of the game alone.
ABYSS077 | AbyssEngine | Warning | An input holds a number of this copy of the game alone.
ABYSS078 | AbyssEngine | Error | An input must be a partial struct.
ABYSS079 | AbyssEngine | Error | A predicted system must be a fixed system.
ABYSS080 | AbyssEngine | Error | An analytics event must be a partial type.
ABYSS081 | AbyssEngine | Error | An analytics event's name is refused.
ABYSS082 | AbyssEngine | Error | An analytics event's field cannot be sent.
ABYSS083 | AbyssEngine | Error | An analytics event has too many fields.
