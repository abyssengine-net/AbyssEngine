# Making a package

A package carries assets, code and shaders from one game to others. To install and manage packages, see [Using packages](using.md).

## Make a package

1. Open **Window ▸ Package Manager** and click **New Package** at the bottom.
2. Type its **Id**, such as `acme.demo`. That's your name as the maker, a dot, and the package's name, in lowercase letters, digits and hyphens, with each part starting with a letter.
3. Type its **Name** as people read it, such as *Acme Demo*.
4. If you like, type a **Description** of one line and pick its **Category** in the store.
5. Click **Create**.

The editor creates `packages/acme.demo` with empty folders, a `package.json` and a `README.md`. Pick the package in the Project panel's switch to work in its folders. An id can't start with `abyss.`, which the engine's own packages use.

## The package folder

| Path | Contents |
| --- | --- |
| `package.json` | What the package is. See [package.json](#packagejson). |
| `assets/`, `scripts/`, `shaders/` | Its assets, C# and shaders |
| `rust/`, `native/`, `web/` | Its Rust crate, native libraries and web page scripts, if it has any |
| `android/` | Its Java code for Android, if it has any. See [Android code](#android-code). |
| `ios/` | Its Swift code for iOS, and what it adds to the app's Info.plist, entitlements and privacy manifest, if anything. See [iOS code](#ios-code). |
| `README`, `CHANGELOG`, `LICENSE` | Any file at the top whose name starts with one of these |
| `docs/` | The pictures `README.md` shows. Exported, but not installed into games. See [Its store page](#its-store-page). |

Nothing else in the folder is exported or installed. Your game names a package's files by its id, so `acme.demo://models/rock.glb` is `packages/acme.demo/assets/models/rock.glb`. The package's `shaders/noise.wesl` is `package::noise` to its own shaders and `acme_demo::noise` to your game's.

## package.json

| Field | Description |
| --- | --- |
| `abyssPackage` | The format version, `1`. Required. |
| `id` | The package's id, the same as the folder's name. Required. |
| `version` | `major.minor.patch`, with a pre-release after a hyphen, such as `2.0.0-beta.1`. Required. |
| `displayName` | The name the editor shows. The id if missing. |
| `namespace` | The C# namespace of its code. If missing, the id as a namespace, so `acme.fx-pack` is `Acme.FxPack`. |
| `engine` | The engine versions it's made for, as a range such as `^0.1`. |
| `dependencies` | The packages it needs, each by id with a range, such as `{ "abyss.physics3d": "^0.18.0" }`. |
| `nuget` | The NuGet packages its code uses. See [NuGet packages](#nuget-packages). |
| `native` | What its native libraries are built from. See [Native libraries](#native-libraries). |
| `android` | The Maven libraries its Java uses. See [Android code](#android-code). |
| `ios` | The system frameworks the app links for it, the Swift packages its Swift uses, and the class of its Swift that gets the app's delegate callbacks. See [iOS code](#ios-code). |
| `platforms` | The platforms it goes into builds for, of `windows`, `linux`, `macos`, `web`, `android` and `ios`, such as `["android"]` for a Google Play package. Every platform if missing. |
| `exclusive` | A kind of package a build takes only one of, such as `purchases-store`. A build that would take two of one kind stops and asks you to pick (see [Which builds a package goes into](using.md#which-builds-a-package-goes-into)). |
| `license` | An SPDX name such as `MIT` or `Apache-2.0`, or `Proprietary`. |
| `author`, `copyright` | A name, or an object with `name`, `url` and `email`, and whose it is. |
| `description` | What it is, in one plain line of 200 characters at most. `README.md` says the rest. |
| `category` | Its place in the store, such as `tools/physics`. See [Categories](#categories). |
| `keywords`, `documentation` | The words search finds it by, and where it's documented. |

If the editor can't read a `package.json`, it leaves the package out, and the **Logs** panel says why.

### Versions and ranges

Ranges in `engine` and `dependencies` are written as in npm:

| Range | Versions it takes |
| --- | --- |
| `^1.2.0` | 1.2.0 and later, below 2.0.0. Below 1.0, it stops at the next minor version, so `^0.2.0` takes 0.2.x. |
| `~1.2.0` | 1.2.0 and later, below 1.3.0. |
| `1.2.0` | Only 1.2.0. |

A missing part is zero, so `^0.1` is `^0.1.0`.

## Its C#

The code in `scripts` builds into its own assembly, such as `Acme.Demo.dll`, and can use the packages in its `dependencies`. Every type must be in the package's namespace or one inside it, or the build fails with `ABYSS027`.

A package declares components, systems and plugins as a game does (see [C# in a game](../concepts/csharp.md)). Name its plugin once in its assembly:

```csharp
[assembly: AbyssPlugin<Acme.Demo.DemoPlugin>]

namespace Acme.Demo;

public sealed class DemoPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        // Add the package's systems here.
    }
}
```

Components are named in full, such as `Acme.Demo.Wobble`. `[AbyssComponent(Page = "https://acme.example/docs/wobble")]` sets the address its **?** in the Inspector opens. Addressable assets have public keys, such as `Acme.Demo.Addresses.Models.Rock`, and loading by a string is the build error `ABYSS026` (see [Keys in code](../concepts/assets.md#keys-in-code)).

### The player's data

A package's `[Preferences]` classes are kept in a folder of its own in the player's folder, named by its id: Acme Demo's `[Preferences("settings")]` is `packages/acme.demo/settings.json`, never the game's file or another package's. The build files them there, so the code is the same as a game's (see [Player preferences](../scripting/preferences.md)). Keep the files the package writes itself in that folder too:

```csharp
world.Preferences.WriteText($"{Preferences.PackagesFolder}/acme.demo/state.json", text);
```

### Add to the editor

A package's `[EditorOnly]` plugins can add to the editor (see [Plugins](../concepts/csharp.md#plugins)).

| Method | Description |
| --- | --- |
| `schedule.ToolsMenu("Rocks/Scatter", ...)` | Adds **Tools ▸ Acme Demo ▸ Rocks ▸ Scatter**, as one undo step. |
| `schedule.EntityMenu(...)` | Adds a kind of entity to the **Entity** menu and the Hierarchy's **+** menu. |
| `schedule.ComponentMenu<T>(...)` | Adds an item to a component's menu in the Inspector. |
| `schedule.EditorWindow(...)` | Adds a window to the **Window** menu. |
| `schedule.GameViewOverlay(...)` | Draws over the **Game** view's picture, as a phone draws its own views over a game: a stand-in for an ad, say. It can cover the game, which then gets no input. |

### Importers of files

A package can teach the editor a kind of file: a class marked `[Imports]` reads files of its extension and makes assets of them. The editor imports each such file as it's added or changed, keeps what it made in the game's cache, and a build packs it. The engine's **Bitmap Fonts** package is one, for BMFont's `.fnt`.

```csharp
[Imports(".fnt", Version = 1, Title = "Bitmap Font")]
public sealed class BitmapFontImporter : FileImporter<BitmapFontSettings>
{
    public override void Import(ImportContext context, in BitmapFontSettings settings)
    {
        string text = context.ReadText();
        var font = new ImageFont("Titans", size: 96, ascent: 72, descent: 18);
        int page = font.Page(context.Beside("Titans_0.png"));
        font.Letter('A', page, x: 0, y: 0, width: 40, height: 89, left: 0, top: 72, advance: 41);
        context.AddFont("Font", font);
    }
}

[ImportSettings]
public partial struct BitmapFontSettings
{
    public LetterTint Tint = LetterTint.WhiteLetters;
    public BitmapFontSettings() { }
}
```

- The file's Inspector names the importer and shows its settings, one row per field, with **Apply** and **Revert**. Override `DrawSettings` to draw them your own way with the same `EditorUi` an editor window gets.
- A file read through `context.Beside` is imported again when it changes.
- Raise `Version` when the importer changes what it makes: every such file is imported again.
- An importer of a kind the engine reads itself, such as `.png` or `.ttf`, isn't used. Neither is a second importer of one extension.
- What `Import` throws is shown in the Logs and in the file's Inspector. `context.Warn` says something and goes on.

Each thing an import makes has a label, such as `Font` or `Sheet`, and is named `file#label`: `sprites/hero.ase#Sheet`. The first thing it makes is the file's own, so the file's path names it too. The Project panel shows what an import made under its file, with an image's slices after it.

Pick one of them, or the file itself for its first, and the foot of the Inspector previews it as a file of its kind is previewed: an image's picture a mipmap and a channel at a time, a sound's waveform with **Play**, and a mesh or a material turned round by dragging.

A file an importer reads can be ticked **Addressable** in its Inspector like any asset. Its key is of the kind its import made first, such as `FontAddress`, each image it made has a key under `Images`, each data asset one under `Data`, each sound one under `Sounds`, each prefab one under `Prefabs`, each mesh and material one under `Meshes` and `Materials`, and each clip one on the file's own key, as a model's do. The editor writes what an import made into the file's sidecar, so a build on another computer writes the same keys.

An importer can make fonts, images, data assets, sounds, meshes, materials, animation clips and prefabs.

**Fonts.** A font made with `ImageFont` holds pictures of its letters. A sheet names it by the imported file, `src: url("/fonts/Titans.fnt")`, and its text is laid out, moved and outlined as any font's. A letter whose pixels are all white takes the text's color; one in colors, such as a gamepad button, keeps its own. Pictures and the size are at most 255 pixels.

**Images.** An `ImportedImage` is made of pixels, four bytes each, or read from a picture file with `context.ReadImage`. It's imported as any texture is, compressed for each platform, with the settings the importer gives it. Cut slices of it with `Slice` to make a sprite sheet: a Sprite Renderer draws each slice, and each has a key.

```csharp
[Imports(".sheet", Title = "Sprite Sheet")]
public sealed class SheetImporter : FileImporter
{
    public override void Import(ImportContext context)
    {
        ImportedImage sheet = context.ReadImage(context.Beside("hero.png"));
        sheet.Filter = ImportFilter.Point;
        sheet.PixelsPerUnit = 16;
        sheet.Slice("Run0", x: 0, y: 0, width: 16, height: 16);
        sheet.Slice("Run1", x: 16, y: 0, width: 16, height: 16);
        context.AddImage("Sheet", sheet);
    }
}
```

The Inspector shows an imported image and the settings it was given, but has none of its own: an image setting an artist should choose belongs in the importer's settings struct.

**Data assets.** `AddData` makes a data asset of a struct marked `[DataAsset]` (see [Data assets declared in code](../concepts/csharp.md#data-assets-declared-in-code)), such as a row of a spreadsheet each. A slot of its kind offers it, an `AssetRef<T>` field names it, and code reads it with `context.Assets.Data(...)` as it reads a `.asset` file. The Inspector shows its fields, but they can't be changed there: the next import makes them again.

```csharp
[Imports(".items", Title = "Item Table")]
public sealed class ItemTableImporter : FileImporter
{
    public override void Import(ImportContext context)
    {
        foreach (string line in context.ReadText().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] cells = line.Split(',');
            context.AddData(cells[0], new Weapon { Damage = int.Parse(cells[1]) });
        }
    }
}
```

A row `Sword,12` of `items/weapons.items` is then `Addresses.Items.Weapons.Data.Sword`, a `DataAddress<Weapon>`.

**Sounds.** An `ImportedSound` is made of samples, from -1 to 1, or read from a sound file the engine plays with `ImportedSound.Read`. It's kept as it is, or encoded as Vorbis, ADPCM or PCM, and played as its `LoadType` says, as a sound file's import settings would. A sound's slot, such as an Audio Source's clip, offers it, and code loads it by its key.

```csharp
[Imports(".bank", Title = "Sound Bank")]
public sealed class SoundBankImporter : FileImporter
{
    public override void Import(ImportContext context)
    {
        context.AddSound("Jump", new ImportedSound(44100, 1, JumpSamples()) { Compression = AudioCompression.Vorbis });
        ImportedSound music = ImportedSound.Read(context.Beside("music.ogg"));
        music.LoadType = AudioLoadType.Streaming;
        context.AddSound("Music", music);
    }
}
```

A sound `Jump` of `sfx/ui.bank` is then `Addresses.Sfx.Ui.Sounds.Jump`, an `AudioAddress`. The Inspector shows how long each sound is, its sample rate and channels, and how it's kept, but has no settings of its own.

**Meshes and materials.** An `ImportedMeshData` is a mesh's corners and the triangles between them, with a normal, a texture coordinate and a color for each corner if you have them. Normals you don't give are worked out, smoothed across edges flatter than 60 degrees. Each mesh is drawn with one material, as a model's mesh is, and an entity's Mesh slot offers it under **Imported**. An `ImportedMaterial` is whatever a material file can be: the standard material, its values set by `Shaders.Standard` keys, or one running your shader, by its key. A standard one multiplies its color by a mesh's colors only with `VertexColors` set. Its textures name images by path, including images the same import made. An entity's Material slot offers it.

```csharp
[Imports(".vox", Title = "Voxel Model")]
public sealed class VoxelImporter : FileImporter
{
    public override void Import(ImportContext context)
    {
        (Vector3[] corners, uint[] triangles, Vector4[] colors) = Cubes(context.ReadBytes());
        context.AddMesh("Model", new ImportedMeshData(corners, triangles) { Colors = colors });

        var paint = new ImportedMaterial { VertexColors = true };
        paint.Set(Shaders.Standard.Roughness, 0.9f);
        context.AddMaterial("Paint", paint);
    }
}
```

A mesh `Model` of `props/tree.vox` is then `Addresses.Props.Tree.Meshes.Model`, a `MeshAddress`, and its material `Addresses.Props.Tree.Materials.Paint`. The Inspector shows how many corners and triangles each mesh has, and the shader each material runs. Bones, skinning and blend shapes aren't made by importers yet.

**Clips and prefabs.** `AddClip` makes an animation clip of an `AnimationClipDocument`, the same thing a `.anim` file holds: a sprite's frames, curves on any field, rotations, events and sync markers. `context.Frame` gives a frame showing an image the same import made, or one of its slices. A controller's state plays it, as it plays a model's clip.

`AddPrefab` makes a prefab of an `ImportedPrefab`, described the way game code makes entities. `Spawn` adds an entity under the root or another. `Set` gives it a component, yours or a package's, or places it with a `Transform`. `SetMesh`, `SetMaterial` and `SetSprite` draw it, with `#Label` naming what the same import made. `Instance` puts an instance of another prefab or model there. The editor builds it as the import lands, where your components are, and keeps it as a prefab file. A scene makes instances of it and a game loads it as any prefab. A file whose import made a prefab first is dragged into a scene as a model is.

```csharp
[Imports(".level", Title = "Level")]
public sealed class LevelImporter : FileImporter
{
    public override void Import(ImportContext context)
    {
        var level = new ImportedPrefab("Level");
        foreach (Tile wall in Walls(context.ReadText()))
        {
            PrefabEntity block = level.Spawn("Wall");
            level.Set(block, new Transform { Translation = wall.At, Rotation = Quaternion.Identity, Scale = Vector3.One });
            level.SetMesh(block, "#Wall");
        }

        PrefabEntity door = level.Instance(Addresses.Props.Door);
        level.Set(door, new Door { Key = 2 });
        context.AddPrefab("Level", level);
        context.AddMesh("Wall", WallMesh());
    }
}
```

A prefab `Level` of `levels/one.level` is then `Addresses.Levels.One`, a `PrefabAddress`, and a second prefab would be under `Prefabs`. A clip `Walk` of `sprites/hero.ase` is `Addresses.Sprites.Hero.Walk`, a `ClipAddress`, as a model's clip is. Each entity's identity in the prefab comes from the names on the way to it, so changes a scene makes to an instance's parts keep applying as the file is imported again. The Inspector shows how long each clip is and how many entities each prefab has. A scene already open shows a prefab's new import once it's opened again.

### NuGet packages

List the NuGet packages your code uses in `package.json`, each at one exact version, such as `"nuget": { "CommunityToolkit.HighPerformance": "8.4.0" }`. A range or a floating version, such as `8.*`, stops the build.

A desktop build copies a NuGet package's native libraries for its platform beside the executable. Android, iOS and web builds don't, so a NuGet package that needs one works only on desktop.

## Its Rust and web scripts

A package can have a Rust crate in its `rust` folder, compiled with the engine on the computer that builds the game (see [Rust in a game](../concepts/rust.md)). It can also carry scripts for a web game's page in its `web` folder, such as calls to an ad network (see [A package's scripts](../web/javascript.md#a-packages-scripts)). To add either, pick the package in the Project panel's switch and choose **Rust Crate** or **Web Script** in the **+** menu.

## Native libraries

A package can carry native libraries, built from C, C++ or any language, which its C# calls as in `[LibraryImport("box2d")]`. Put them in the `native` folder, one folder per platform:

| Folder | Platform | Library |
| --- | --- | --- |
| `win-x64` | Windows | `box2d.dll` |
| `linux-x64` | Linux | `libbox2d.so` |
| `osx-arm64` | macOS on Apple Silicon | `libbox2d.dylib` |
| `wasi-wasm` | The web | `libbox2d.a`, a static library |
| `android-arm64`, `android-x64` | Android, and Android on x86-64 | `libbox2d.a`, built with the Android NDK |
| `ios-arm64`, `iossimulator-arm64` | iPhones and iPads, and the iOS Simulator | `libbox2d.a`, built with Xcode for iOS 18 or later |

A desktop build copies its platform's library beside the executable, and other builds link the static library into the game. If a package has none for a platform, that platform's build stops and names the package.

Say in `package.json` what the libraries are built from, so the notices beside a built game list each with its license. `name`, `version` and `license` are required.

```json
"native": [{
  "name": "Box2D",
  "version": "3.1.1",
  "license": "MIT",
  "url": "https://github.com/erincatto/box2d",
  "licenseFile": "native/LICENSE-Box2D.txt"
}]
```

## Android code

A package can carry Java code for Android, such as a store's billing library or a push notification service. Put it in the `android` folder:

| Path | Contents |
| --- | --- |
| `android/java/` | Java sources, in folders by their Java package: `java/acme/billing/Billing.java` |
| `android/AndroidManifest.xml` | Optional. Merged into the app's manifest, for permissions, services and receivers |
| `android/res/` | Optional. Android resources |
| `android/libs/` | Optional. `.aar` and `.jar` libraries |

Name the Maven libraries the Java code uses in `package.json`, each at one exact version:

```json
"android": {
  "dependencies": ["com.android.billingclient:billing:8.0.0"]
}
```

A build for Android makes each such package a module of the app, built in a Java package named after the package's id: `acme.fx-pack` builds as `acme.fx_pack`. Set `"namespace"` in the same `android` object to use another. The Java code gets the game's activity from `net.abyssengine.Abyss.activity()`.

A view the Java code puts over the game, such as a banner, is placed inside `Abyss.safeArea()`: how far in from each edge of the game's view the camera's cutout and any shown system bars reach, in the view's pixels. `Abyss.watchSafeArea(runnable)` runs on the UI thread each time that changes. To keep the game's own UI clear of the view, tell C# what it covers and call [`world.Display.SetCovered`](../ui/style-sheets.md#the-safe-area).

A value in the manifest or in a resource can be one each game sets, such as a game services project ID. Write `$(settings:games.ProjectId)` in an attribute or an element's text, and the editor's build fills in the member `ProjectId` of the settings kept in `settings/games.json`, escaped so Android reads it as plain text. The settings are declared and named as for [iOS](#ios-code):

```xml
<string name="game_services_project_id" translatable="false">$(settings:games.ProjectId)</string>
```

An element of the manifest or of a resource can be kept only while a yes-or-no setting is on. Declare the namespace `xmlns:abyss="https://abyssengine.net/android"` and put `abyss:if="$(settings:ads.MadeForChildren)"` on the element: the build keeps it while that setting is on, and leaves it out, with everything inside it, while it's off. Android never sees the attribute or the namespace. This line takes a permission another library asks for out of the app, only for games made for children:

```xml
<uses-permission android:name="com.google.android.gms.permission.AD_ID"
    tools:node="remove" abyss:if="$(settings:ads.MadeForChildren)" />
```

Only the editor's build reads settings and `abyss:if`. A build with `dotnet publish` stops at a package whose files use either.

### Call Java from C#

Mark a `static partial` method `[JavaImport]` and leave out its body. On Android, it calls the static Java method of the same name, camel-cased, in the Java class named after its C# class, in the package's Java package:

```csharp
// packages/acme.billing/scripts/Billing.cs
public static partial class Billing
{
    [JavaImport]
    public static partial string? PriceOf(string product);   // acme.billing.Billing.priceOf
}
```

```java
// packages/acme.billing/android/java/acme/billing/Billing.java
package acme.billing;

public final class Billing {
    public static String priceOf(String product) { ... }
}
```

`bool`, `int`, `long`, `float`, `double`, `string` and `byte[]` cross as Java's `boolean`, `int`, `long`, `float`, `double`, `String` and `byte[]`. A string or an array can be null. The call runs on the thread that makes it. What Java throws, or a class or method that isn't there, arrives as a `JavaException`. A method whose result is a `string` that isn't nullable throws when Java returns null.

A class, record, struct, array or list crosses as a JSON `String`, the same JSON as with [JavaScript](../web/javascript.md): member and enum names are camel-cased. Java reads and writes it with Android's `org.json`. A null value is Java's `null`.

```csharp
public sealed record Product(string Id, string? Price);

[JavaImport]
public static partial Product[] Products(string[] ids);   // String products(String idsJson)
```

```java
public static String products(String idsJson) throws JSONException {
    JSONArray ids = new JSONArray(idsJson);
    JSONArray found = new JSONArray();
    // ... found.put(new JSONObject().put("id", id).put("price", price));
    return found.toString();
}
```

In the editor and on other platforms, a class marked `[JavaStandIn]` answers instead, with a static method of the same name, parameters and result. Without one, the method returns its result's default and says so once in the **Logs** panel.

```csharp
[JavaStandIn(typeof(Billing))]
internal static class BillingInEditor
{
    public static string? PriceOf(string product) => "$0.99";
}
```

A method that returns `Task` or `Task<T>` passes the Java method a `net.abyssengine.Reply` as its last argument. Java answers later, from any thread: `reply.done()` for a `Task`, `reply.done(value)` for a `Task<T>`, or `reply.fail(message)`. The task finishes at the start of the next frame, on the engine thread. A failed reply, or what Java throws, fails the task with a `JavaException`.

```csharp
[JavaImport]
public static partial Task<string> Query(string products);   // acme.billing.Billing.query
```

```java
import net.abyssengine.Reply;

public static void query(String products, Reply reply) {
    new Thread(() -> reply.done(lookUp(products))).start();
}
```

### Call C# from Java

Mark a static method `[JavaExport]`. Java calls it through a `static native` method of the same name, camel-cased, in the Java class named after its C# class:

```csharp
public static class Billing
{
    [JavaExport]
    internal static void Bought(string purchase) => Log.Info($"Bought {purchase}");
}
```

```java
public final class Billing {
    static native void bought(String purchase);
}
```

The method is public or internal and returns nothing. It takes the same types as a `[JavaImport]` method. Java can call it from any thread once the game's first frame has started. The call returns at once, and the C# method runs at the start of the next frame, on the engine thread, so it can change the world. What it throws is written to the **Logs** panel.

An Android build defines `ABYSS_ANDROID` for your game and its packages.

## iOS code

A package can carry Swift code for iOS, such as a store's purchases through StoreKit or Sign in with Apple. Put its sources in `ios/swift/`, in any folders: `ios/swift/Billing.swift`.

A build for iOS compiles each package's Swift as one module, named after the package's namespace, so `Acme.Billing` compiles as `AcmeBilling`. It uses Swift 5's language mode and is linked into the app. The system frameworks the Swift imports, such as StoreKit, are linked with it. If the app needs another framework, such as one a [native library](#native-libraries) of the package uses, name it in `package.json`:

```json
"ios": {
  "frameworks": ["AudioToolbox"]
}
```

An iOS build defines `ABYSS_IOS` for your game and its packages.

### Swift packages and frameworks

Your Swift can use a Swift package, such as an ad network's SDK, as an Xcode project does. Name it in `package.json` with its URL, one exact version, and the products your Swift imports:

```json
"ios": {
  "packages": [
    { "url": "https://github.com/googleads/swift-package-manager-google-mobile-ads.git", "version": "12.14.0", "products": ["GoogleMobileAds"] }
  ]
}
```

The first build fetches it with Xcode's Swift Package Manager and keeps it for the builds after. Give one exact version, not a range, which would build with whatever the repository has that day. If two packages name the same Swift package at different versions, the build stops.

An SDK that comes as a `.xcframework` goes in `ios/frameworks/`, such as `ios/frameworks/AcmeAds.xcframework`, and your Swift imports it by its name.

The app carries what these need, as Xcode lays it out: a dynamic framework whole, a static one's privacy manifest and resources with its code linked into the app, and a Swift package's resources. An SDK that needs a key in the app's `Info.plist` gets it from the package's own, below.

### Info.plist, entitlements and privacy

A package can add to what the app declares, with a plist in its `ios` folder, written as Xcode writes one:

| File | What it adds to |
| --- | --- |
| `ios/Info.plist` | The app's `Info.plist`: an SDK's key, such as `GADApplicationIdentifier`, a usage description such as `NSCameraUsageDescription`, `SKAdNetworkItems` |
| `ios/Entitlements.plist` | What the app is signed with: a capability, such as `aps-environment` for push notifications |
| `ios/PrivacyInfo.xcprivacy` | The app's privacy manifest: the APIs its Swift calls that need a reason, and the data it collects |

Each is merged into the app's own: a key it lacks is added, two dictionaries are merged, and two lists are joined, an item both have kept once. So two ad networks' `SKAdNetworkItems` are both in the app. In the privacy manifest, the same API or kind of data from two packages is one entry with every reason or purpose. If two packages give one key different values, or a package gives a value other than the engine's own, the build stops and names both.

A value can be one each game sets, such as an ad network's app id. Write `$(settings:ads.IOSAppId)` in a `<string>`, and the build fills in the member `IOSAppId` of the settings kept in `settings/ads.json`. Declare those settings in the package's C# as a class marked [`[ProjectSettings]`](../concepts/csharp.md#project-settings-declared-in-code), so each game sets them on its page in **Edit ▸ Project Settings**:

```csharp
[ProjectSettings("Ads")]   // settings/ads.json
public sealed partial class AdSettings
{
    public string IOSAppId { get; set; } = "";
}
```

```xml
<key>GADApplicationIdentifier</key>
<string>$(settings:ads.IOSAppId)</string>
```

The member can be text, a number, or a yes or no, which is written `true` or `false`. A member of a class the settings hold comes after another dot: `$(settings:links.Site.Domain)`. A value can mix a member with text of its own, such as `applinks:$(settings:links.Site.Domain)`. If the member isn't set, or the settings don't have it, the build stops and says which page to fill in.

For a device, the app's profile must grant each entitlement. If none on the Mac does, the editor has Xcode make one, which turns the capability on for the app's Bundle Identifier in your Apple Developer team. For App Store Connect, Xcode signs the app with them as it exports it. Give `aps-environment` as `development`: a build for App Store Connect gets `production`. A build for the Simulator carries them too, as Xcode builds one, so push notifications and the Keychain work there.

### Call Swift from C#

Mark a `static partial` method `[SwiftImport]` and leave out its body. On iOS, it calls the static Swift function of the same name, camel-cased, of the Swift type named after its C# class. The Swift parameters are labeled with the C# parameters' names:

```csharp
// packages/acme.billing/scripts/Billing.cs
public static partial class Billing
{
    [SwiftImport]
    public static partial string? PriceOf(string product, int count);   // Billing.priceOf(product:count:)
}
```

```swift
// packages/acme.billing/ios/swift/Billing.swift
enum Billing {
    static func priceOf(product: String, count: Int32) throws -> String? { ... }
}
```

A C# class inside another is the Swift type inside another. The engine writes the Swift that makes the call and compiles it with the package's own, so a function that isn't there, or that takes or returns another type, stops the build with swiftc's error.

`bool`, `int`, `long`, `float`, `double`, `string` and `byte[]` cross as Swift's `Bool`, `Int32`, `Int64`, `Float`, `Double`, `String` and `Data`. A `string?` or `byte[]?` parameter is an optional, `String?` or `Data?`, and null passed for one that isn't nullable throws an `ArgumentNullException`. The function may return an optional either way: a result that isn't nullable throws a `SwiftException` when Swift returns `nil`. The call runs on the thread that makes it. What the function throws arrives as a `SwiftException` with the error's description.

A class, record, struct, array or list crosses as a JSON `String`, the same JSON as with [JavaScript](../web/javascript.md): member and enum names are camel-cased, as Swift's `Codable` types name theirs. Swift reads and writes it with `JSONDecoder` and `JSONEncoder`. A nullable one's null is Swift's `nil`, and JSON that isn't the C# type throws a `SwiftException`.

```csharp
public sealed record Product(string Id, string? Price);

[SwiftImport]
public static partial Product[] Products(string[] ids);   // Billing.products(ids:), JSON in and out
```

```swift
struct Product: Codable {
    let id: String
    let price: String?
}

static func products(ids: String) throws -> String {
    let asked = try JSONDecoder().decode([String].self, from: Data(ids.utf8))
    let found = asked.map { Product(id: $0, price: nil) }
    return String(decoding: try JSONEncoder().encode(found), as: UTF8.self)
}
```

In the editor and on other platforms, a class marked `[SwiftStandIn]` answers instead, with a static method of the same name, parameters and result. Without one, the method returns its result's default and says so once in the **Logs** panel.

```csharp
[SwiftStandIn(typeof(Billing))]
internal static class BillingInEditor
{
    public static string? PriceOf(string product, int count) => "$0.99";
}
```

A method that returns `Task` or `Task<T>` calls a Swift `async throws` function. It returns at once, and the function runs in a Swift task of its own. The C# task finishes at the start of the next frame, on the engine thread. What the function throws fails the task with a `SwiftException`.

```csharp
[SwiftImport]
public static partial Task<bool> Buy(string product);   // Billing.buy(product:)
```

```swift
static func buy(product: String) async throws -> Bool { ... }
```

### Call C# from Swift

Mark a static method `[SwiftExport]`. The engine writes a Swift function of the same name, camel-cased, on the Swift type named after its C# class, with the C# parameters' names as its labels. The package's Swift calls it:

```csharp
public static class Billing
{
    [SwiftExport]
    internal static void Bought(string purchase) => Log.Info($"Bought {purchase}");
}
```

```swift
// packages/acme.billing/ios/swift/Billing.swift
enum Billing {}

// anywhere in the package's Swift
Billing.bought(purchase: transaction.productID)
```

The Swift type must exist, even if it's only `enum Billing {}`. The method is public or internal and returns nothing. It takes the same types as a `[SwiftImport]` method. Swift can call it from any thread. The call returns at once, and the C# method runs at the start of the next frame, on the engine thread, so it can change the world. What it throws is written to the **Logs** panel.

### The app's delegate

Some of what iOS tells an app goes only to its delegate: a push notification's device token, a URL or a universal link the app is opened with, a silent push, a home screen quick action. To get these, write a class in your Swift that is an `NSObject` and a `UIApplicationDelegate`, a `UIWindowSceneDelegate`, or both, and name it in `package.json`:

```json
"ios": {
  "delegate": "PushDelegate"
}
```

```swift
// packages/acme.push/ios/swift/PushDelegate.swift
final class PushDelegate: NSObject, UIApplicationDelegate {
    func application(_ application: UIApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {
        Push.tokenReceived(token: deviceToken.map { String(format: "%02x", $0) }.joined())
    }
}
```

The engine makes one of your class as the app starts, and passes each callback it gets to every package's delegate that has it. Your class can be internal. These callbacks go to every package's delegate that has them:

- Launching: `application(_:willFinishLaunchingWithOptions:)` and `application(_:didFinishLaunchingWithOptions:)`. Set `UNUserNotificationCenter`'s delegate or register background tasks here.
- Push notifications: `application(_:didRegisterForRemoteNotificationsWithDeviceToken:)`, `application(_:didFailToRegisterForRemoteNotificationsWithError:)` and `application(_:didReceiveRemoteNotification:fetchCompletionHandler:)`. When several delegates fetch, iOS is told new data if any got some.
- The app: `applicationDidReceiveMemoryWarning(_:)`, `applicationSignificantTimeChange(_:)` and `applicationWillTerminate(_:)`.
- The game's scene: `scene(_:willConnectTo:options:)`, which has the URL or link the app was opened with, the scene's moves between the foreground and the background, `scene(_:openURLContexts:)` for a URL opened while the game runs, `scene(_:continue:)` with the other user activity callbacks for a universal link, and `windowScene(_:performActionFor:completionHandler:)` for a quick action, handled if any delegate handled it.

Any other delegate callback goes to the first package's delegate that has it. To hand what your delegate gets to C#, call a [`[SwiftExport]`](#call-c-from-swift) method from it.

A game's app opens URLs of a scheme its `Info.plist` names. A package that opens them names the scheme in its `ios/Info.plist`, usually from the game's settings: `<key>CFBundleURLTypes</key>` with `$(settings:links.Scheme)` among its `CFBundleURLSchemes`.

### Views over the game

Your Swift can present a view controller over the game, such as an ad. While one covers the game full screen, the game isn't drawn but keeps running about 60 times a second: its flows and timers go on, and your Swift's answers and `[SwiftExport]` calls arrive. Drawing starts again once the view controller is dismissed. A sheet that leaves the game visible behind it doesn't stop the drawing. If the game should wait while an ad shows, it pauses itself.

A view that stays over part of the game, such as a banner, tells the game what it covers with `world.Display.SetCovered`, so the [safe area](../ui/style-sheets.md#the-safe-area) keeps the game's UI clear of it. Place the view by `world.Display.DeviceSafeArea`, which it doesn't grow.

## Export a version

Export writes a package into your registry as a version for other games to install.

1. In the Package Manager, pick the package under **In Project**.
2. Click **Export...**.
3. Type a version, or raise it with **Patch**, **Minor** or **Major**.
4. Click **Export**.

The package goes into your registry as `acme.demo/1.2.0.abypackage`. A version your registry already has can't be written again. The **Export** window also lists what abyssengine.net's store would refuse, such as a description of two lines. You can still export it into your registry.

## Share a package

- **Send the file.** Give someone the `.abypackage` from your registry folder. They add it with **Add from File...**, which asks first, as the file isn't signed.
- **Share a registry.** Point everyone's **Edit ▸ Preferences... ▸ Packages ▸ Registry** at one folder.
- **Keep it in the game.** Git keeps a package made in the game or installed from your registry.

## Publish on abyssengine.net

A package published on abyssengine.net shows in every editor's Store, and a build that lacks a listed version downloads it (see [Every build puts the packages back](using.md#every-build-puts-the-packages-back)). You publish through the website's API.

1. Get a publisher named like the first part of the id, such as `acme` for `acme.demo`. Your account gets a personal publisher on its first upload, or you can make a team one on your account's **Publishers** page. A publisher name is 2 to 32 lowercase letters and digits, starting with a letter.
2. On your account's **Access tokens** page, make a token with the **Publish** scope for that publisher.
3. Upload the `.abypackage` that Export wrote as a draft, then publish it. A published version can't change. The website signs the file as it takes it.

```shell
curl -H "Authorization: Bearer $TOKEN" -F "File=@acme.demo/1.2.0.abypackage" -F "ReleaseNotes=Rocks cast shadows." https://abyssengine.net/api/v1/packages/acme.demo/versions
curl -X POST -H "Authorization: Bearer $TOKEN" https://abyssengine.net/api/v1/packages/acme.demo/versions/1.2.0/publish
```

Set who can see the package with its visibility:

| Visibility | Description |
| --- | --- |
| **Private** | The default. Only the publisher's owners and admins see it. |
| **Internal** | Every member of the publisher sees it. |
| **Public** | Listed in the Store for everyone, once it has a published version. |

```shell
curl -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"visibility":"Public","price":null,"currency":null}' https://abyssengine.net/api/v1/packages/acme.demo
```

Making a package Public, or publishing a version of a Public package, waits until the website's malware scan finds it clean.

### Its store page

The package's page is at `https://abyssengine.net/store/packages/acme.demo`. It shows:

- **Its description**, the one line under its name in lists and on the page.
- **Its README.md**, from the version shown, as the rest of the page. It's Markdown without HTML, 64 KB at most, in UTF-8.
- **The pictures of its `docs` folder**, where `README.md` links them by relative path, such as `![The grid](docs/grid.png)`. They're PNG, JPEG, WebP or GIF, 5 MB in all. The folder holds nothing else.
- **Its gallery**: pictures, videos, 3D models and sounds. To add them, open the package's page signed in as one of its publisher's members, and click the **Store page** tab.

### Categories

A package's `category` is one of these, or none:

| Group | Categories |
| --- | --- |
| 3D | `3d/characters`, `3d/environments`, `3d/props`, `3d/vehicles`, `3d/vegetation`, `3d/animations` |
| 2D | `2d/characters`, `2d/environments`, `2d/tilesets`, `2d/interface`, `2d/fonts`, `2d/icons` |
| Audio | `audio/music`, `audio/sound-effects`, `audio/ambience`, `audio/voices` |
| Effects | `effects/particles`, `effects/shaders`, `effects/camera-effects` |
| Tools | `tools/physics`, `tools/ai-and-navigation`, `tools/animation`, `tools/camera`, `tools/input`, `tools/networking`, `tools/interface`, `tools/monetization`, `tools/editor`, `tools/utilities` |

The store refuses an upload with any other category.

## In the Scripting API

- [PackageManifest](../../api/abyss.core.packagemanifest.md): a package's `package.json`.
- [PackageVersion](../../api/abyss.core.packageversion.md): versions and ranges.
- [PackagePath](../../api/abyss.core.packagepath.md): a path to a package's file.
- [Schedule.ToolsMenu](../../api/abyss.core.schedule.md#toolsmenu), [Schedule.EditorWindow](../../api/abyss.core.schedule.md#editorwindow) and [Schedule.GameViewOverlay](../../api/abyss.core.schedule.md#gameviewoverlay): what a package adds to the editor.
- [GameViewUi](../../api/abyss.core.gameviewui.md): what a drawing over the Game view draws with.
- [EditorOnlyAttribute](../../api/abyss.core.editoronlyattribute.md): a plugin only the editor runs.

## See also

- [Using packages](using.md)
- [C# in a game](../concepts/csharp.md)
- [Rust in a game](../concepts/rust.md)
- [Calling JavaScript](../web/javascript.md)
