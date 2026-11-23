# Making a package

A package carries assets, code and shaders from one game to others. To install and manage packages, see [Using packages](using.md).

## Make a package

1. Open **Window ▸ Package Manager** and click **New Package** at the bottom.
2. Type its **Id**, such as `acme.demo`. That's your name as the maker, a dot, and the package's name. Use lowercase letters, digits and hyphens, with each part starting with a letter.
3. Type its **Name** as people read it, such as *Acme Demo*. If you leave it empty, the name is the id.
4. Click **Create**.

The editor creates `packages/acme.demo` with empty `assets`, `scripts` and `shaders` folders, and a `package.json` at version 0.1.0 for your editor's engine version. Pick the package in the Project panel's switch to work in its folders.

An id must have at least two parts, and can't start with `abyss.`, which belongs to the engine's own packages.

## The package folder

| Path | Contents |
| --- | --- |
| `package.json` | What the package is. See [package.json](#packagejson). |
| `assets/` | Its assets, each with its sidecar |
| `scripts/` | Its C# |
| `shaders/` | Its shaders |
| `rust/` | Its Rust crate, if it has one |
| `native/` | Its native libraries, a folder for each platform, if it has any |
| `web/` | Scripts for a web game's page, if it has any |
| `README`, `CHANGELOG`, `LICENSE` | Any file at the top whose name starts with one of these |

Nothing else in the folder is exported or installed, and neither is any file or folder whose name starts with a dot.

Your game names a package's files by its id. `acme.demo://models/rock.glb` is `packages/acme.demo/assets/models/rock.glb`. A shader `acme.demo://noise.wesl` is `packages/acme.demo/shaders/noise.wesl`, which the package's other shaders import as `package::noise` and your game's as `acme_demo::noise`.

## package.json

```json
{
  "abyssPackage": 1,
  "id": "acme.demo",
  "displayName": "Acme Demo",
  "version": "1.2.0",
  "description": "Rocks, a wobble and a noise shader.",
  "author": { "name": "Acme Games", "url": "https://acme.example" },
  "copyright": "© 2026 Acme Games",
  "license": "MIT",
  "engine": "^0.1",
  "category": "Art",
  "keywords": ["rocks", "noise"],
  "dependencies": { "abyss.physics3d": "^0.18.0" },
  "nuget": { "CommunityToolkit.HighPerformance": "8.4.0" }
}
```

| Field | Description |
| --- | --- |
| `abyssPackage` | The format version, `1`. Required, or the file isn't read as a package's. |
| `id` | The package's id. Required. It must match the folder's name. |
| `displayName` | The name the Package Manager and Project panel show. The id if missing. |
| `namespace` | The C# namespace of its code. If missing, the id as a namespace: `acme.demo` is `Acme.Demo`, and `acme.fx-pack` is `Acme.FxPack`. |
| `version` | `major.minor.patch`, with a pre-release after a hyphen, such as `1.2.0` or `2.0.0-beta.1`. Required. |
| `description` | A line on what it is. |
| `author` | A name, or an object with `name`, `url` and `email`. |
| `copyright` | Whose it is. |
| `license` | An SPDX name such as `MIT` or `Apache-2.0`, or `Proprietary`. |
| `engine` | The engine versions it's made for, as a range, such as `^0.1`. |
| `dependencies` | The packages it needs, each by id with a range of versions. |
| `nuget` | The NuGet packages its code uses. See [NuGet packages](#nuget-packages). |
| `native` | What its native libraries are built from. See [Native libraries](#native-libraries). |
| `category` | Its kind, such as `Physics`, `Art` or `Tools`. |
| `keywords` | Words the Package Manager's search finds it by. |
| `documentation` | Where it's documented. |

If the editor can't read a `package.json`, or a field in it, it leaves the package out, and the **Logs** panel says why.

### Versions and ranges

Ranges in `engine` and `dependencies` are written as in npm:

| Range | Versions it takes |
| --- | --- |
| `^1.2.0` | 1.2.0 and later, below 2.0.0. Below 1.0, it stops at the next minor version: `^0.2.0` takes 0.2.x. |
| `~1.2.0` | 1.2.0 and later, below 1.3.0. |
| `1.2.0` | Only 1.2.0. |

A missing part is zero, so `^0.1` is `^0.1.0`. A range takes a pre-release version only if it names a pre-release of the same three numbers.

Raise the patch for a fix, the minor version for something added, and the major version for a change that breaks code using the package.

## Its C#

The code in `scripts` builds into its own assembly, named after its namespace, such as `Acme.Demo.dll`. Each build writes its project, `packages/acme.demo/Acme.Demo.csproj`, from `package.json`, so a package carries no project. The package's code can use the packages in its `dependencies`.

Every type must be in the package's namespace or one inside it. A type outside it is the build error `ABYSS027`. A script you create in the package's `scripts` folder starts in its namespace.

A package declares components, systems, plugins, settings, data assets and UI documents as a game does. See [C# in a game](../concepts/csharp.md). Name its plugin once in its assembly:

```csharp
using Abyss.Core;

[assembly: AbyssPlugin<Acme.Demo.DemoPlugin>]

namespace Acme.Demo;

[AbyssComponent(Page = "https://acme.example/docs/wobble")]
public partial struct Wobble
{
    public float Height = 0.25f;
    public float Speed = 2f;
}

public sealed class DemoPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        // Add the package's systems here.
    }
}
```

A package's plugins and components are registered after the packages it needs, and before the game's.

Components are named in full, so this one is `Acme.Demo.Wobble` in scenes, prefabs and clips. The Inspector heads it **Wobble** with `Acme.Demo` on the right. `Page` sets the address its **?** opens.

A package's addressable assets, labels and shaders have public keys, such as `Acme.Demo.Addresses.Models.Rock`. Load assets by these keys. Loading by a string is the build error `ABYSS026`. See [Keys in code](../concepts/assets.md#keys-in-code).

### Add to the editor

A package's `[EditorOnly]` plugins can add to the editor. Their menu items go under the package's name.

| Method | Description |
| --- | --- |
| `schedule.ToolsMenu("Rocks/Scatter", ...)` | Adds **Tools ▸ Acme Demo ▸ Rocks ▸ Scatter**. What it changes is one undo step. |
| `schedule.EntityMenu(...)` | Adds a kind of entity to the **Entity** menu and the Hierarchy's **+** menu. |
| `schedule.ComponentMenu<T>(...)` | Adds an item to a component's menu in the Inspector, such as the Navigation package's **Bake** and **Clear**. |
| `schedule.EditorWindow(...)` | Adds a window to the **Window** menu. `schedule.EditorWindow<NavigationView>("Navigation", Draw)` is **Window ▸ Navigation ▸ Navigation**. |

See [Plugins](../concepts/csharp.md#plugins) for what else an `[EditorOnly]` plugin can do.

### NuGet packages

List the NuGet packages your code uses in `package.json`, each at one exact version, so the package builds the same everywhere:

```json
"nuget": { "CommunityToolkit.HighPerformance": "8.4.0" }
```

A range or a floating version, such as `[8.0,9.0)` or `8.*`, stops the build. Every NuGet package the game carries is listed with its license in `THIRD-PARTY-NOTICES.txt`.

A NuGet package that isn't safe for trimming or NativeAOT doesn't stop the build, but the **Logs** panel names it.

Your game's own project takes a `PackageReference` like any .NET project.

## Its Rust

A package can have a Rust crate in its `rust` folder. To make one, pick the package in the Project panel's switch and choose **Rust Crate** in the **+** menu. The crate is carried as source and compiled with the engine and your game's Rust on the computer that builds the game. See [Rust in a game](../concepts/rust.md).

## Native libraries

A package can carry native libraries built from C, C++ or any language, which its C# calls by name. The computer that builds the game needs no compiler for them. Put them in the `native` folder, one folder per platform:

| Folder | Platform | Library |
| --- | --- | --- |
| `native/win-x64` | Windows | `box2d.dll` |
| `native/linux-x64` | Linux | `libbox2d.so` |
| `native/osx-arm64` | macOS on Apple Silicon | `libbox2d.dylib` |
| `native/wasi-wasm` | The web | `libbox2d.a`, a static library |
| `native/linux-bionic-arm64` | Android | `libbox2d.a`, a static library built with the Android NDK |
| `native/linux-bionic-x64` | Android on x86-64 | `libbox2d.a`, the same for x86-64, used when the game ticks x86-64 |
| `native/ios-arm64` | iPhones and iPads | `libbox2d.a`, a static library built with Xcode for iOS 18 or later |
| `native/iossimulator-arm64` | The iOS Simulator | `libbox2d.a`, the same for the Simulator |

```csharp
using System.Runtime.InteropServices;

namespace Acme.Physics;

internal static partial class Box2D
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Version
    {
        public int Major;
        public int Minor;
        public int Revision;
    }

    // box2d.dll on Windows, libbox2d.so on Linux, libbox2d.dylib on macOS.
    [LibraryImport("box2d", EntryPoint = "b2GetVersion")]
    public static partial Version GetVersion();
}
```

A desktop build copies its platform's libraries beside the executable. Web, Android and iOS builds link the static libraries into the game. If a package has native libraries but none for a platform, that platform's build stops and names the package. The editor loads a copy of each library, so you can rebuild one with the editor open.

Say in `package.json` what the libraries are built from, so the notices beside a built game list each with its license:

```json
"native": [{
  "name": "Box2D",
  "version": "3.1.1",
  "license": "MIT",
  "url": "https://github.com/erincatto/box2d",
  "licenseFile": "native/LICENSE-Box2D.txt"
}]
```

`name`, `version` and `license` are required. `licenseFile` is a file in the `native` folder. Without one, the license's standard text is used.

## Its web scripts

A package can carry scripts for a web game's page in its `web` folder, such as calls to an ad network or a game portal. To add one, pick the package in the Project panel's switch and choose **Web Script** in the **+** menu. See [A package's scripts](../web/javascript.md#a-packages-scripts).

## Export a version

Export writes one of your game's packages into your registry as a version, for other games to install.

1. In the Package Manager, pick the package under **In Project**.
2. Click **Export...**.
3. The window offers the next patch version, or the package's own version if your registry doesn't have it yet. Type another, or raise it with **Patch**, **Minor** or **Major**.
4. Click **Export**.

The version is written into `package.json`, and the package into your registry as `acme.demo/1.2.0.abypackage`. A version your registry already has can't be written again, so give each export a new version.

An `.abypackage` file is a zip of the package's files with the SHA-256 hash of each.

## Share a package

- **Send the file.** Give someone the `.abypackage` from your registry folder. They add it with **Add from File...** in the Package Manager and install it from **My Assets**.
- **Share a registry.** Point everyone's **Edit ▸ Preferences... ▸ Packages ▸ Registry** at one folder, such as a network drive.
- **Keep it in the game.** Git keeps a package made in the game or installed from your registry, so teammates get it with the repository.

If a computer's registry lacks a version that `settings/packages.json` names, its build downloads it from abyssengine.net, if it's published there. See [Every build puts the packages back](using.md#every-build-puts-the-packages-back).

## Publish on abyssengine.net

A package published on abyssengine.net shows in every editor's Store, and any build can restore it. You publish through the website's API.

1. **Get a publisher.** A package belongs to the publisher named by the first part of its id, such as `acme` for `acme.demo`. Nobody else can publish under that name. Your account gets a personal publisher on its first upload, and you can make a team publisher on your account's **Publishers** page. A publisher name is 2 to 32 lowercase letters and digits, starting with a letter.
2. **Make a token.** On your account's **Access tokens** page, make a token with the **Publish** scope for that publisher.
3. **Upload, then publish.** Upload the `.abypackage` that Export wrote as a draft, then publish it. Uploading the same version again replaces its draft. A published version can't change.

```shell
curl -H "Authorization: Bearer $TOKEN" -F "File=@acme.demo/1.2.0.abypackage" -F "ReleaseNotes=Rocks cast shadows." https://abyssengine.net/api/v1/packages/acme.demo/versions
curl -X POST -H "Authorization: Bearer $TOKEN" https://abyssengine.net/api/v1/packages/acme.demo/versions/1.2.0/publish
```

The website checks an upload as the editor checks a package. Set who can see the package with its visibility:

| Visibility | Description |
| --- | --- |
| **Private** | The default. Only the publisher's owners and admins see it, which on a personal publisher is only you. |
| **Internal** | Every member of the publisher sees it. |
| **Public** | Listed in the Store for everyone, once it has a published version. |

```shell
curl -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"visibility":"Public","price":null,"currency":null}' https://abyssengine.net/api/v1/packages/acme.demo
```

Making a package Public, or publishing a version of a Public package, waits until the website's malware scan finds it clean. Private and Internal packages aren't scanned.

## In the Scripting API

- [PackageManifest](../../api/abyss.core.packagemanifest.md): what a package's `package.json` says.
- [PackageVersion](../../api/abyss.core.packageversion.md): versions, and how a range takes them.
- [PackagePath](../../api/abyss.core.packagepath.md): how a path names a package's file.
- [Schedule.ToolsMenu](../../api/abyss.core.schedule.md#toolsmenu) and [Schedule.EditorWindow](../../api/abyss.core.schedule.md#editorwindow): what a package adds to the editor.
- [EditorOnlyAttribute](../../api/abyss.core.editoronlyattribute.md): a plugin the editor runs and a built game never does.

## See also

- [Using packages](using.md)
- [C# in a game](../concepts/csharp.md)
- [Rust in a game](../concepts/rust.md)
- [Calling JavaScript](../web/javascript.md)
