using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace Abyss.Core.Tests;

/// <summary>
/// The web build's .NET runtime as a page plays it: the insides of it the engine steps on the frame,
/// as <c>Browser.Step</c> names them, there in the runtime a web build compiles, and the wait the
/// build compiles empty named as that runtime has it.
/// </summary>
public sealed class BrowserRuntimeTests
{
    private static string Metadata(string key) =>
        typeof(BrowserRuntimeTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(said => said.Key == key).Value!;

    private static string Engine(params string[] parts)
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine([folder.FullName, "dotnet", .. parts]);
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    /// <summary>
    /// The timers' queue's next due time and its firing, the thread pool's dispatch, and the timers'
    /// wait the build empties are each a static method of the runtime's own, taking and giving what
    /// <c>Browser.Step</c> and the substitution say; and the runtime tested is the one a web build
    /// compiles with.
    /// </summary>
    [Fact]
    public void TheRuntimesInsidesTheEngineStepsAreThere()
    {
        string coreLib = Metadata("WebRuntime");
        Assert.True(File.Exists(coreLib), coreLib);

        using var file = new PEReader(File.OpenRead(coreLib));
        MetadataReader read = file.GetMetadataReader();
        string Signature(string type, string method)
        {
            TypeDefinition defined = read.TypeDefinitions.Select(read.GetTypeDefinition)
                .Single(each => read.GetString(each.Namespace) == "System.Threading" && read.GetString(each.Name) == type);
            MethodDefinition found = defined.GetMethods().Select(read.GetMethodDefinition)
                .Single(each => read.GetString(each.Name) == method);
            Assert.True((found.Attributes & MethodAttributes.Static) != 0, $"{type}.{method} is static");
            MethodSignature<string> signature = found.DecodeSignature(new Names(), null);
            return $"{signature.ReturnType} {method}({string.Join(",", signature.ParameterTypes)})";
        }

        Assert.Equal("System.Int64 ShortestDueTime()", Signature("TimerQueue", "ShortestDueTime"));
        Assert.Equal("System.Void TimerHandler(System.Object)", Signature("TimerQueue", "TimerHandler"));
        Assert.Equal("System.Void CheckPollables(System.Object)", Signature("WasiEventLoop", "CheckPollables"));
        // What the engine's WebSockets wait on the page with (Abyss.Web.WebSockets.Client's Page.Until).
        Assert.Equal("System.Threading.Tasks.Task RegisterWasiPollableHandle(System.Int32,System.Boolean,System.Threading.CancellationToken)", Signature("WasiEventLoop", "RegisterWasiPollableHandle"));
        Assert.Equal("System.Boolean Dispatch()", Signature("ThreadPoolWorkQueue", "Dispatch"));

        XDocument substitutions = XDocument.Load(Engine("build", "player-web", "runtime.substitutions.xml"));
        Assert.Equal(
            [
                ("System.Private.CoreLib", "System.Threading.TimerQueue", Signature("TimerQueue", "SetNextTimer"), "stub"),
                ("System.Private.CoreLib", "System.Threading.WasiEventLoop", Signature("WasiEventLoop", "ScheduleCheck"), "stub"),
            ],
            substitutions.Descendants("method").Select(method => (
                (string?)method.Parent!.Parent!.Attribute("fullname"),
                (string?)method.Parent.Attribute("fullname"),
                (string?)method.Attribute("signature"),
                (string?)method.Attribute("body"))));

        string targets = File.ReadAllText(Engine("build", "Abyss.Web.targets"));
        Assert.Contains($"<AbyssWebCompiler Condition=\"'$(AbyssWebCompiler)' == ''\">{Metadata("WebCompiler")}</AbyssWebCompiler>", targets, StringComparison.Ordinal);
        Assert.Contains("--substitution:$(MSBuildThisFileDirectory)player-web/runtime.substitutions.xml", targets, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each of the runtime's insides the engine's web code reaches by name, Abyss.Core's Browser and
    /// the engine's WebSockets, through <c>[UnsafeAccessor]</c>: a static method of the web runtime's
    /// CoreLib, of the type the accessor names, by the accessor's name, taking and giving what it does.
    /// </summary>
    [Fact]
    public void EachOfTheRuntimesInsidesTheEngineReachesIsThereAsItIsReached()
    {
        using var core = new PEReader(File.OpenRead(Metadata("WebRuntime")));
        MetadataReader runtime = core.GetMetadataReader();
        List<string> reached = [];
        foreach (string library in (string[])[typeof(World).Assembly.Location, Metadata("WebSockets"), Metadata("WebSocketsClient")])
        {
            using var file = new PEReader(File.OpenRead(library));
            MetadataReader read = file.GetMetadataReader();
            foreach (MethodDefinition method in read.MethodDefinitions.Select(read.GetMethodDefinition))
            {
                CustomAttributeValue<string>? accessor = Attribute(read, method.GetCustomAttributes(), "UnsafeAccessorAttribute");
                if (accessor is not { } said)
                {
                    continue;
                }

                Assert.Equal((int)System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, said.FixedArguments[0].Value);
                string name = (string)said.NamedArguments.Single(argument => argument.Name == "Name").Value!;
                ParameterHandle first = method.GetParameters().Single(parameter => read.GetParameter(parameter).SequenceNumber == 1);
                string type = ((string)Attribute(read, read.GetParameter(first).GetCustomAttributes(), "UnsafeAccessorTypeAttribute")!.Value.FixedArguments[0].Value!).Split(',')[0];
                MethodSignature<string> ours = method.DecodeSignature(new Names(), null);
                string wanted = $"{ours.ReturnType} {name}({string.Join(",", ours.ParameterTypes.Skip(1))})";
                reached.Add($"{type}.{name}");

                TypeDefinition defined = runtime.TypeDefinitions.Select(runtime.GetTypeDefinition)
                    .Single(each => $"{runtime.GetString(each.Namespace)}.{runtime.GetString(each.Name)}" == type);
                string[] there = [.. defined.GetMethods().Select(runtime.GetMethodDefinition)
                    .Where(each => runtime.GetString(each.Name) == name && (each.Attributes & MethodAttributes.Static) != 0)
                    .Select(each => each.DecodeSignature(new Names(), null))
                    .Select(signature => $"{signature.ReturnType} {name}({string.Join(",", signature.ParameterTypes)})")];
                Assert.True(there.Contains(wanted), $"{Path.GetFileName(library)} reaches {type}.{wanted}; the runtime has {string.Join("; ", there)}");
            }
        }

        Assert.Contains("System.Threading.TimerQueue.ShortestDueTime", reached);
        Assert.Contains("System.Threading.WasiEventLoop.CheckPollables", reached);
        Assert.Contains("System.Threading.WasiEventLoop.RegisterWasiPollableHandle", reached);
    }

    /// <summary>
    /// Every function of the page's the engine's Rust calls in a browser - a link opened, a touch
    /// screen asked about, the safe area read, the page held before it is left - the page puts on
    /// its global object, where an import of wasm-bindgen's with no module of its own finds it, by
    /// the name the import gives.
    /// </summary>
    [Fact]
    public void ThePageDefinesEveryFunctionTheEngineCallsOnIt()
    {
        string page = File.ReadAllText(Engine("build", "player-web", "page", "abyss-web.js"));
        string source = Engine("..", "rust", "crates", "abyss-core", "src");
        string[] called = [.. Directory.EnumerateFiles(source, "*.rs", SearchOption.AllDirectories)
            .SelectMany(file => System.Text.RegularExpressions.Regex.Matches(
                File.ReadAllText(file), @"^\s*#\[wasm_bindgen\((?:catch, )?js_name = (abyss\w+)\)\]", System.Text.RegularExpressions.RegexOptions.Multiline))
            .Select(found => found.Groups[1].Value)
            .Distinct()
            .Order(StringComparer.Ordinal)];

        Assert.Contains("abyssSafeArea", called);
        Assert.Contains("abyssSafeAreaTold", called);
        Assert.Contains("abyssTouchScreen", called);
        Assert.Contains("abyssHoldLeave", called);
        Assert.Contains("abyssNumberFormat", called);
        Assert.Contains("abyssKeyboardFields", called);
        Assert.Contains("abyssKeyboardFocus", called);
        Assert.Contains("abyssKeyboardBlur", called);
        Assert.Contains("abyssKeyboardText", called);
        Assert.Contains("abyssKeyboardState", called);
        Assert.Contains("abyssKeyboardWrite", called);
        Assert.All(called, name => Assert.True(
            page.Contains($"globalThis.{name} = ", StringComparison.Ordinal),
            $"abyss-web.js does not put {name} on its global object, where the engine's import of it looks"));
    }

    /// <summary>
    /// Every page template the engine ships covers the whole screen (viewport-fit=cover), as a
    /// browser gives a page the safe area's insets only then, and leaves it none otherwise.
    /// </summary>
    [Fact]
    public void EveryPageTemplateCoversTheWholeScreen()
    {
        string[] templates = Directory.GetDirectories(Engine("build", "player-web", "templates"));
        Assert.NotEmpty(templates);
        Assert.All(templates, template => Assert.Matches(
            "<meta name=\"viewport\" content=\"[^\"]*viewport-fit=cover[^\"]*\">",
            File.ReadAllText(Path.Combine(template, "index.html"))));
    }

    /// <summary>The value of the first attribute of a type of that name, or null for none.</summary>
    private static CustomAttributeValue<string>? Attribute(MetadataReader read, CustomAttributeHandleCollection attributes, string named)
    {
        foreach (CustomAttribute attribute in attributes.Select(read.GetCustomAttribute))
        {
            EntityHandle owner = attribute.Constructor.Kind == HandleKind.MemberReference
                ? read.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent
                : read.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
            string name = owner.Kind == HandleKind.TypeReference
                ? read.GetString(read.GetTypeReference((TypeReferenceHandle)owner).Name)
                : owner.Kind == HandleKind.TypeDefinition ? read.GetString(read.GetTypeDefinition((TypeDefinitionHandle)owner).Name) : "";
            if (name == named)
            {
                return attribute.DecodeValue(new AttributeTypes());
            }
        }

        return null;
    }

    /// <summary>
    /// The engine's System.Net.WebSockets and System.Net.WebSockets.Client, which a web build
    /// compiles in place of the runtime's, are the runtime's as code compiled against .NET names
    /// them: the same name and version, the same public types, each sealed or not and of the same
    /// base, with the same public and protected methods, properties and events, by the same
    /// signatures; and the build swaps both in.
    /// </summary>
    [Theory]
    [InlineData("WebSockets", "System.Net.WebSockets.dll", "System.Net.WebSockets.WebSocket Family System.Void .ctor()")]
    [InlineData("WebSocketsClient", "System.Net.WebSockets.Client.dll", "System.Net.WebSockets.ClientWebSocket Public System.Threading.Tasks.Task ConnectAsync(System.Uri,System.Net.Http.HttpMessageInvoker,System.Threading.CancellationToken)")]
    public void TheEnginesWebSocketsAreTheRuntimesAsAGamesCodeNamesThem(string built, string library, string among)
    {
        string ours = Metadata(built);
        Assert.True(File.Exists(ours), ours);
        string theirs = Path.Combine(Path.GetDirectoryName(Metadata("WebRuntime"))!, "..", "lib", library);

        (string Assembly, string[] Surface) Read(string path)
        {
            using var file = new PEReader(File.OpenRead(path));
            MetadataReader read = file.GetMetadataReader();
            AssemblyDefinition assembly = read.GetAssemblyDefinition();
            List<string> surface = [];
            foreach (TypeDefinition type in read.TypeDefinitions.Select(read.GetTypeDefinition))
            {
                if ((type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public)
                {
                    continue;
                }

                string named = $"{read.GetString(type.Namespace)}.{read.GetString(type.Name)}";
                string based = type.BaseType.IsNil ? "" : type.BaseType.Kind == HandleKind.TypeReference
                    ? new Names().GetTypeFromReference(read, (TypeReferenceHandle)type.BaseType, 0)
                    : new Names().GetTypeFromDefinition(read, (TypeDefinitionHandle)type.BaseType, 0);
                surface.Add($"{named} : {based} {type.Attributes & (TypeAttributes.Sealed | TypeAttributes.Abstract | TypeAttributes.Interface)}");
                bool Seen(MethodDefinitionHandle handle) =>
                    !handle.IsNil && (read.GetMethodDefinition(handle).Attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem;

                foreach (MethodDefinitionHandle handle in type.GetMethods())
                {
                    MethodDefinition method = read.GetMethodDefinition(handle);
                    MethodAttributes access = method.Attributes & MethodAttributes.MemberAccessMask;
                    if (Seen(handle))
                    {
                        MethodSignature<string> signature = method.DecodeSignature(new Names(), null);
                        string kind = string.Concat(
                            (method.Attributes & MethodAttributes.Static) != 0 ? "static " : "",
                            (method.Attributes & MethodAttributes.Virtual) != 0 ? "virtual " : "",
                            (method.Attributes & MethodAttributes.Abstract) != 0 ? "abstract " : "");
                        surface.Add($"{named} {access} {kind}{signature.ReturnType} {read.GetString(method.Name)}({string.Join(",", signature.ParameterTypes)})");
                    }
                }

                foreach (PropertyDefinition property in type.GetProperties().Select(read.GetPropertyDefinition))
                {
                    PropertyAccessors accessors = property.GetAccessors();
                    if (Seen(accessors.Getter) || Seen(accessors.Setter))
                    {
                        surface.Add($"{named} property {read.GetString(property.Name)}");
                    }
                }

                foreach (EventDefinition happening in type.GetEvents().Select(read.GetEventDefinition))
                {
                    if (Seen(happening.GetAccessors().Adder))
                    {
                        surface.Add($"{named} event {read.GetString(happening.Name)}");
                    }
                }
            }

            return ($"{read.GetString(assembly.Name)} {assembly.Version}", [.. surface.Order(StringComparer.Ordinal)]);
        }

        (string Assembly, string[] Surface) runtime = Read(theirs);
        (string Assembly, string[] Surface) engine = Read(ours);
        Assert.Equal(runtime.Assembly, engine.Assembly);
        Assert.Contains(among, runtime.Surface);
        Assert.Empty(runtime.Surface.Except(engine.Surface));
        Assert.Empty(engine.Surface.Except(runtime.Surface));

        string targets = File.ReadAllText(Engine("build", "Abyss.Web.targets"));
        Assert.Contains($"'%(Filename)' == '{Path.GetFileNameWithoutExtension(library)}'", targets, StringComparison.Ordinal);
        Assert.Contains($"'lib', 'web', '{library}'", targets, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every call the runtime's own code and its HttpClient make of WASI's second version - a timer's
    /// clock, a poll, a request, a stream - and the engine's WebSockets make of the page, is answered
    /// by the page, by the name the call gives, on the object the build points that interface's import
    /// at (AbyssWriteWebPage.Interfaces).
    /// </summary>
    [Fact]
    public void ThePageAnswersEveryCallTheRuntimeAndTheEnginesWebSocketsMake()
    {
        string runtime = Path.GetDirectoryName(Metadata("WebRuntime"))!;
        string page = File.ReadAllText(Engine("build", "player-web", "page", "abyss-web.js"));
        List<string> calls = [];
        foreach (string library in (string[])[Path.Combine(runtime, "System.Private.CoreLib.dll"), Path.Combine(runtime, "System.Net.Http.dll"), Metadata("WebSocketsClient")])
        {
            using var file = new PEReader(File.OpenRead(library));
            MetadataReader read = file.GetMetadataReader();
            foreach (MethodDefinitionHandle handle in read.MethodDefinitions)
            {
                MethodImport import = read.GetMethodDefinition(handle).GetImport();
                if (import.Module.IsNil)
                {
                    continue;
                }

                string module = read.GetString(read.GetModuleReference(import.Module).Name);
                if (module.StartsWith("wasi:", StringComparison.Ordinal) || module.StartsWith("abyss:", StringComparison.Ordinal))
                {
                    calls.Add($"{module} {read.GetString(import.Name)}");
                }
            }
        }

        Assert.Contains("wasi:http/outgoing-handler@0.2.0 handle", calls);
        Assert.Contains("wasi:io/poll@0.2.0 poll", calls);
        Assert.Contains("abyss:web/web-socket open", calls);
        Assert.All(calls.Distinct(), call =>
        {
            string[] said = call.Split(' ');
            int colon = said[0].IndexOf(':', StringComparison.Ordinal);
            int version = said[0].IndexOf('@', StringComparison.Ordinal);
            string[] path = said[0][(colon + 1)..(version < 0 ? said[0].Length : version)].Split('/');
            string named = said[0][..colon] + string.Concat(path.SelectMany(part => part.Split('-')).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
            int start = page.IndexOf($"export const {named} = {{", StringComparison.Ordinal);
            Assert.True(start >= 0, $"abyss-web.js has no {named} for {said[0]}");
            string answers = page[start..page.IndexOf("\n};", start, StringComparison.Ordinal)];
            Assert.True(
                answers.Contains($"\"{said[1]}\"", StringComparison.Ordinal) || answers.Contains($"\n  {said[1]}(", StringComparison.Ordinal) || answers.Contains($"\n  {said[1]}:", StringComparison.Ordinal),
                $"{named} does not answer {said[1]}");
        });
    }

    /// <summary>An attribute's arguments' types by name, its enums as numbers.</summary>
    private sealed class AttributeTypes : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSystemType() => "System.Type";

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            reader.GetString(reader.GetTypeDefinition(handle).Name);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
            reader.GetString(reader.GetTypeReference(handle).Name);

        public string GetTypeFromSerializedName(string name) => name;

        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;

        public bool IsSystemType(string type) => type == "System.Type";
    }

    /// <summary>A signature's types by their full names, as ILLink's substitutions write them.</summary>
    private sealed class Names : ISignatureTypeProvider<string, object?>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => "System." + typeCode switch
        {
            PrimitiveTypeCode.Void => "Void",
            PrimitiveTypeCode.Boolean => "Boolean",
            PrimitiveTypeCode.Int64 => "Int64",
            PrimitiveTypeCode.UInt32 => "UInt32",
            PrimitiveTypeCode.Int32 => "Int32",
            PrimitiveTypeCode.Object => "Object",
            _ => typeCode.ToString(),
        };

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            TypeDefinition defined = reader.GetTypeDefinition(handle);
            return $"{reader.GetString(defined.Namespace)}.{reader.GetString(defined.Name)}";
        }

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            TypeReference referred = reader.GetTypeReference(handle);
            return $"{reader.GetString(referred.Namespace)}.{reader.GetString(referred.Name)}";
        }

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[,]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType;

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            $"{genericType}<{string.Join(",", typeArguments)}>";

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

        public string GetFunctionPointerType(MethodSignature<string> signature) => "method";

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => "spec";
    }
}
