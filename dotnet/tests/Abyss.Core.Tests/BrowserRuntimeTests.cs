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
    /// Every call of WASI's second version the runtime's own code and its HttpClient make — a timer's
    /// clock, a poll, a request, a stream — is answered by the page, by the name WASI gives it, on
    /// the object the build points that interface's import at (AbyssWriteWebPage.Interfaces).
    /// </summary>
    [Fact]
    public void ThePageAnswersEveryCallOfWasisSecondVersionTheRuntimeMakes()
    {
        string runtime = Path.GetDirectoryName(Metadata("WebRuntime"))!;
        string page = File.ReadAllText(Engine("build", "player-web", "page", "abyss-web.js"));
        List<string> calls = [];
        foreach (string library in (string[])["System.Private.CoreLib.dll", "System.Net.Http.dll"])
        {
            using var file = new PEReader(File.OpenRead(Path.Combine(runtime, library)));
            MetadataReader read = file.GetMetadataReader();
            foreach (MethodDefinitionHandle handle in read.MethodDefinitions)
            {
                MethodImport import = read.GetMethodDefinition(handle).GetImport();
                if (import.Module.IsNil)
                {
                    continue;
                }

                string module = read.GetString(read.GetModuleReference(import.Module).Name);
                if (module.StartsWith("wasi:", StringComparison.Ordinal))
                {
                    calls.Add($"{module} {read.GetString(import.Name)}");
                }
            }
        }

        Assert.Contains("wasi:http/outgoing-handler@0.2.0 handle", calls);
        Assert.Contains("wasi:io/poll@0.2.0 poll", calls);
        Assert.All(calls.Distinct(), call =>
        {
            string[] said = call.Split(' ');
            string[] path = said[0]["wasi:".Length..said[0].IndexOf('@', StringComparison.Ordinal)].Split('/');
            string named = "wasi" + string.Concat(path.SelectMany(part => part.Split('-')).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
            int start = page.IndexOf($"export const {named} = {{", StringComparison.Ordinal);
            Assert.True(start >= 0, $"abyss-web.js has no {named} for {said[0]}");
            string answers = page[start..page.IndexOf("\n};", start, StringComparison.Ordinal)];
            Assert.True(
                answers.Contains($"\"{said[1]}\"", StringComparison.Ordinal) || answers.Contains($"\n  {said[1]}(", StringComparison.Ordinal) || answers.Contains($"\n  {said[1]}:", StringComparison.Ordinal),
                $"{named} does not answer {said[1]}");
        });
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
