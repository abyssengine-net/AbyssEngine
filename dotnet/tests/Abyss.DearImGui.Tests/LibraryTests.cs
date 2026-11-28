using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Abyss.DearImGui.Tests;

/// <summary>The library the binding calls: that it has every call the binding makes, and on Linux that an older glibc than it was built with loads it.</summary>
public sealed partial class LibraryTests
{
    /// <summary>Every call the binding declares is one the library exports, by the name it is declared with.</summary>
    [Fact]
    public void EveryCallIsOneTheLibraryExports()
    {
        nint library = NativeLibrary.Load(ImGuiNative.Library, typeof(ImGuiNative).Assembly, null);
        List<string> calls = [.. typeof(ImGuiNative).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Select(method => (Method: method, Import: method.GetCustomAttribute<LibraryImportAttribute>()))
            .Where(each => each.Import is not null)
            .Select(each => each.Import!.EntryPoint ?? each.Method.Name)];

        Assert.True(calls.Count > 1400, $"the binding declares {calls.Count} calls");
        List<string> missing = [.. calls.Where(call => !NativeLibrary.TryGetExport(library, call, out _))];
        Assert.Empty(missing);
    }

    /// <summary>
    /// On Linux, the library asks for no glibc newer than 2.34, RHEL 9's and older than Ubuntu
    /// 22.04's, whatever glibc it was built with: built with 2.38 or later, its <c>sscanf</c> is C23's
    /// otherwise, which no older glibc has (rust/crates/abyss-core/native/glibc_floor.h).
    /// </summary>
    [Fact]
    public void OnLinuxTheLibraryLoadsWithGlibcAsOldAs234()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        byte[] library = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "libcimgui.so"));
        List<Version> asked = [.. Glibc().Matches(System.Text.Encoding.ASCII.GetString(library)).Select(match => Version.Parse(match.Groups["version"].Value)).Distinct()];

        Assert.NotEmpty(asked);
        List<Version> newer = [.. asked.Where(version => version > new Version(2, 34))];
        Assert.Empty(newer);
    }

    /// <summary>A version of glibc's symbols the library is linked against, as its dynamic section names it.</summary>
    [GeneratedRegex(@"GLIBC_(?<version>\d+\.\d+(\.\d+)?)")]
    private static partial Regex Glibc();
}
