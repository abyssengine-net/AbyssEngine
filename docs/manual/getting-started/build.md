# Build and run your game

Build your game into something players run: an executable for Windows, Linux or macOS, an app for Android or iOS, or a page for the web.

## Before you build

A build compiles your C# ahead of time with .NET's NativeAOT and links it with the engine and any Rust in your game. Players don't need .NET installed. Your computer needs Rust and your platform's build tools. See [The tools games are built with](install.md#the-tools-games-are-built-with).

The editor builds desktop games for the system it runs on. You build for the web from Windows or Linux, for Android from any of the three, and for iOS from a Mac.

The first build on a computer compiles the engine and takes several minutes. Later builds are much quicker.

## Build with Build Settings

1. Choose **File ▸ Build Settings…** (Ctrl+Shift+B).
2. Under **Scenes In Build**, drag in scenes from the **Project** panel, or click **Add Open Scenes**.
3. Tick the scenes to build and drag them into order. The game opens with the first ticked scene. To take a scene out, press Delete or choose **Remove From Build** on its right-click menu.
4. Pick a platform on the left.
5. Click **Build**, or **Build And Run** to start the game once it's built.

The scene list is saved in `settings/build.json`. The window shows where the build goes, such as `Builds to builds/win64`, with a button that opens the folder. If a build fails, the **Logs** panel says why.

While a build runs, **Stop** takes the place of the buttons. Closing the editor also stops a build.

**Last Build** lists each pack the build wrote, its size and what it holds, and any assets it left out because nothing uses them.

## Platforms

| Platform | Built on | Output |
| --- | --- | --- |
| Windows (x64) | Windows | `builds/win64/<Name>.exe` |
| Linux (x64) | Linux | `builds/linux64/<Name>` |
| macOS (Apple Silicon) | a Mac | `builds/macos/<Name>.app` |
| Android (ARM64) | Windows, Linux or a Mac | `builds/android/<Name>.apk` |
| iOS (ARM64) | a Mac | `builds/ios/<Name>.app` |
| Web | Windows or Linux | `builds/web/index.html` |

`<Name>` is the **Product Name** in Player settings, or the project folder's name if that's empty.

## What a build writes

Beside the executable, a desktop build writes:

- `game.abypack`, the main pack. It holds the ticked scenes and everything they use, the default group of **Window ▸ Addressables**, and every UI document.
- A pack for each other Addressables group that ships with the game.
- `THIRD-PARTY-NOTICES.txt`, the licenses of the engine, Bevy, .NET and other code your game carries. A `.txt` or `.md` asset whose **Import As** is **License**, such as a font's license, is added to it.
- Your packages' native libraries for that platform.

An asset that nothing uses and that isn't addressable is left out. To load an asset by name from code, mark it addressable. See [Assets, identities and addresses](../concepts/assets.md). **Build Packs** in the Addressables window writes the packs without building the executable.

An Addressables group marked **Add-on** is built into a folder beside the build, such as `builds/win64-addons`. Upload that folder and ship the build. See [Add-ons](../concepts/assets.md#add-ons). To test the downloads first, tick **Serve Add-ons** in **Project Settings ▸ Add-ons**, and **Build And Run** serves them from your computer. See [Trying add-ons on your computer](../concepts/assets.md#trying-add-ons-on-your-computer).

A macOS build is an app, signed ad hoc. It isn't notarized yet, so macOS asks before it opens a downloaded copy. It needs an **Identifier** in Player settings, or a **Bundle Identifier** in the **macOS** tab.

## How a built game starts

A built game reads nothing from your project folder. It reads `game.abypack` beside its executable, which also holds your project settings. It opens its window as Player settings say, mounts the other packs, attaches any add-ons in an `addons` folder beside it or in the player's folder, and opens the first ticked scene. See [Packs](../concepts/assets.md#packs).

A built game can't import glTF, FBX or OBJ files, compress textures, encode sounds, or decode JPEG, BMP or TGA images. It has no Scene panel grid, outlines or draw modes. Calling any of these throws an `AbyssException` whose `Status` is `AbyssStatus.NotInBuiltGame`.

| Option | Description |
| --- | --- |
| `--pack <file>` | Plays from another main pack instead of `game.abypack`. |
| `--no-vsync` | Draws as fast as it can, for measuring speed. |

Started from a terminal, a built game writes its log there.

## Player settings

Player settings name your build and say how it starts. Open **Edit ▸ Project Settings… ▸ Player**, or click **Player Settings…** in Build Settings. They're saved in `settings/player.json`.

| Property | Description |
| --- | --- |
| **Company Name** | Your company's name. |
| **Product Name** | The window title and the executable's name. |
| **Identifier** | The app's ID on macOS, Android and iOS. Use a domain you own reversed, then the game, such as `net.example.game`. |
| **Version** | The game's version, as `major.minor.patch`. |
| **Copyright** | Follows the year and **Company Name** until you type your own. |
| **Default Icon** | An image from your assets. Each icon size is made from it. |
| **Third-Party Notices** | Untick to leave the notices file out. |
| **Optimize For** | **Speed**, or **Size**, which is about a third smaller and 8% slower in engine work. The first build after a switch takes longer. |
| **Culture Data** | Off by default. On, dates, numbers and text follow each language's rules, and a Linux player needs the ICU library. |

Each platform also has a tab. **Player Settings…** in Build Settings opens the tab of the platform you picked.

| Tab | Settings |
| --- | --- |
| **Windows** | **File Description**, **Override for Windows** (an image for each icon size) and **Resolution** |
| **Linux** | **Resolution** |
| **macOS** | **Bundle Identifier**, **Icon** and **Resolution** |
| **Web** | See [Build for the web](#build-for-the-web) |
| **Android** | See [Build for Android](#build-for-android) |
| **iOS** | See [Build for iOS](#build-for-ios) |

**Bundle Identifier** and Android's **Package Name** follow the **Identifier** until you type your own.

**Resolution** is shared by Windows, Linux and macOS. It holds **Fullscreen Mode** (**Windowed** or **Borderless Fullscreen**), **Default Window Size** and **Resizable Window**.

On Windows, the company, description, version, copyright and product name are written into the executable, where File Explorer shows them.

### Icons on macOS, Android and iOS

These platforms cut an icon to their own shape. macOS puts it on a rounded plate, an Android launcher masks it to a circle or rounded square, and iOS rounds its corners. So each has an **Icon** of layers in its Player tab:

| Layer | Description |
| --- | --- |
| **Background** | An image that fills the shape, or a color. |
| **Foreground** | An image drawn over the background. Leave a margin so it fits every shape. |
| **Monochrome** | Android only. The layer a themed launcher tints on Android 13 and later. Only its alpha is used. |

The build combines the layers at every size the platform needs, and the **Icon** section previews the result. On iOS, clear areas become white, because an iOS icon has no transparency.

Until you set a layer, the **Default Icon** fills the shape. That suits a square picture. A logo with transparency looks best as a **Foreground** over a **Background** color.

## Build for the web

1. In Build Settings, pick **Web**.
2. The first time, click **Install Web Build Support**. It installs the WASI SDK, wasm-bindgen, Binaryen and Rust's WebAssembly target.
3. Click **Build** or **Build And Run**.

The build writes `index.html` with the packs beside it. The page plays on WebGPU where the browser has it, and on WebGL2 elsewhere.

Serve the folder from any web server. Opening `index.html` from disk doesn't work. Let browsers cache the files. A server that sends `Cache-Control: no-store` makes every visit download the whole game again. **Build And Run** serves the build from the editor's Test Server and opens it in your browser.

Files in your project's `web/` folder are copied beside `index.html`. See [Calling JavaScript](../web/javascript.md).

**Player ▸ Web ▸ Web Page** picks the page the game plays on:

| Page | Description |
| --- | --- |
| **Minimal** | The game on black, its name and a thin loading bar. |
| **Branded** | The default. The game's icon and name on its **Background Color**, and a rounded bar in its **Accent Color**. |
| **Framed** | The game in a 16:9 frame, its name above and a **Fullscreen** button. |
| **Click to Play** | Loads everything, then shows a **Play** button, so sound starts with the first frame. |
| **Own Page** | Your `web/index.html`, once you have one. |

**Engine Badge** adds the line *Made with Abyss Engine* to the Branded and Framed pages.

## Build for Android

1. In Build Settings, pick **Android**.
2. Click **Install Android Build Support**. If it installs the Android SDK, accept Google's license with **Accept and Install**.
3. In **Player ▸ Identity**, set the **Identifier**. Android's **Package Name** follows it. Google Play doesn't let it change once published.
4. Click **Build**. Or connect your phone with USB debugging on and click **Build And Run**.

Android Build Support installs Java 21, the Android SDK with NDK r28, Gradle and Rust's Android targets, about 1.2 GB. It needs no administrator rights. If Android Studio is installed with NDK 27 or newer, the editor uses its SDK.

A Package Name takes letters, digits and underscores, each part starting with a letter. If your Identifier has a hyphen, type your own **Package Name** under **Player ▸ Android**.

The APK runs on 64-bit ARM devices with Android 8.0 or later. It's signed with your computer's debug key unless you set a release key. Your phones install either. Google Play needs your release key. See [Publish on Google Play](#publish-on-google-play).

**Build And Run** installs the app on the first phone adb finds, keeping its data, and starts it. The **Logs** panel shows its log, your `Log` and `Console` output, and uncaught exceptions. The game keeps running after you close the editor.

HTTPS and .NET's cryptography work as on a desktop. Every game has the **INTERNET** permission.

**Player ▸ Android** settings:

| Property | Description |
| --- | --- |
| **Version Code** | See [Publish on Google Play](#publish-on-google-play). |
| **Orientation** | **Landscape** (the default), **Portrait**, or **Auto Rotation**. |
| **Hide System Bars** | On by default. The game fills the screen, and a swipe from an edge shows the bars. |
| **Anti-Aliasing** | The MSAA cameras use on Android: **Off** (the default), 2x, 4x or 8x. A camera whose own **MSAA** isn't 4x uses its own. |
| **Target Architectures** | Every build includes **ARM64**. Tick **x86-64** for Chromebooks and the emulator. The game is then compiled twice, and the APK is about twice the size. |
| **Icon** | See [Icons on macOS, Android and iOS](#icons-on-macos-android-and-ios). |
| **Publishing** | The release key and the Google Play key. See [Publish on Google Play](#publish-on-google-play) and [Upload to Google Play](#upload-to-google-play). |

MSAA is expensive on phones, so Android cameras draw without it by default. UI and sprites have smooth edges without it.

On a phone, the first finger acts as the mouse, and touching is the left button. There's no multi-touch in C# yet. A style sheet can detect a touch screen with the `touch` class. See [Selectors](../ui/style-sheets.md#selectors).

### Publish on Google Play

Google Play takes an App Bundle signed with your release key, with a larger version code than your last upload.

1. In the Android pane of Build Settings, tick **App Bundle (Google Play)**. **Build** then makes `builds/android/<Name>.aab`. **Build And Run** still makes an APK.
2. Check the **Version Code** in **Player ▸ Android**. By default it's the Version's major × 10000 + minor × 100 + patch, so 1.2.3 is 10203. Type your own if the minor or patch is 100 or more.
3. Under **Player ▸ Android ▸ Publishing**, turn on **Release Key** and choose a **Keystore**, or click **New…** to make one.
4. Type the **Keystore Password**, and the **Key Password** if the key has one. Pick the **Key Alias**.

Tick **Remember** to store the passwords in your system's password store. The project doesn't store them. The build checks the keystore before it compiles anything.

Keep the keystore out of version control and back it up. If you lose the key, you can't update the app unless Play App Signing holds it.

### Upload to Google Play

The editor can upload each App Bundle to a Google Play track itself, with the key of a Google Play service account.

1. In Google Cloud's console, turn on the **Google Play Android Developer API**, make a service account, and download a JSON key for it.
2. In Play Console, under **Users and permissions**, invite the service account's email and let it release apps.
3. Upload your app's first App Bundle in Play Console yourself. Google Play takes no upload through its API before that.
4. Under **Player ▸ Android ▸ Publishing**, choose the JSON file as **Google Play Key**. Keep it out of version control.
5. In the Android pane of Build Settings, tick **Upload to Google Play** under **App Bundle**, and pick the track: **Internal testing** (the default), **Closed testing**, **Open testing** or **Production**.

**Build** then uploads the App Bundle and gives the track a release of it. After each upload, the editor raises the **Version Code** by one. While the app is still a draft in Play Console, the release is a draft too.

### Android on a build server

A build server builds from the command line (see [Build from the command line](#build-from-the-command-line)). These environment variables replace Player settings for one build, and aren't saved in the project:

| Variable | Description |
| --- | --- |
| `ABYSS_ANDROID_KEYSTORE` | The keystore. Signs with a release key even when **Release Key** is off. |
| `ABYSS_ANDROID_KEYSTORE_PASSWORD` | The keystore password. |
| `ABYSS_ANDROID_KEY_ALIAS` | The key alias. |
| `ABYSS_ANDROID_KEY_PASSWORD` | The key password, if the key has one. |
| `ABYSS_GOOGLE_PLAY_KEY` | The Google Play service account's JSON key. |
| `ABYSS_ANDROID_VERSION_CODE` | The version code. |
| `ABYSS_VERSION` | The Version, for every platform. |

`--android-version-code` and `--version` on the command line come before these. A build server's run number makes a good version code. Upload from one source only, because Google Play refuses a version code that isn't larger than the last one.

`--google-play-upload` makes an App Bundle and uploads it to internal testing, whatever Build Settings say. Name another track after it: `alpha` (closed testing), `beta` (open testing) or `production`. A build server's version code isn't raised in Player.

## Build for iOS

1. On a Mac, install Xcode from the App Store, open it once and add the iOS platform. You can also add it under **Xcode ▸ Settings ▸ Components**.
2. In **Player ▸ Identity**, set the **Identifier**. iOS's **Bundle Identifier** follows it. The App Store doesn't let it change once published.
3. In Build Settings, pick **iOS**. Under **Runs On**, pick **Simulator** (the default) or **iPhone or iPad**.
4. Click **Build** or **Build And Run**.

A Bundle Identifier takes letters, digits and hyphens. If your Identifier has an underscore, type your own **Bundle Identifier** under **Player ▸ iOS**.

The app runs on iOS 18 or later. On the Simulator, **Build And Run** starts an iPhone 16e if none is running, installs the game and shows its output in the **Logs** panel. With Xcode 27, the simulated device shows in DeviceHub. You need Xcode 26 or later.

### On an iPhone or an iPad

An app for a device is signed for your Apple Developer team, and runs only on the devices its provisioning profile lists.

1. In **Player ▸ iOS**, type your **Team ID**. It's under Membership details at developer.apple.com.
2. In **Xcode ▸ Settings ▸ Accounts**, sign in with your Apple Account.
3. Connect the device by USB, unlock it and trust this Mac.
4. On the device, turn on **Developer Mode** under **Settings ▸ Privacy & Security**. It restarts and asks you to confirm.

The first build has Xcode make any certificate or provisioning profile that's missing, and register the device. **Build And Run** installs the app on the connected device and shows its output in the **Logs** panel.

On iOS, the game fills the whole screen, including under the notch. Keep its UI inside the [safe area](../ui/style-sheets.md#the-safe-area).

**Player ▸ iOS** settings:

| Property | Description |
| --- | --- |
| **Orientation** | **Landscape** (the default), **Portrait**, or **Auto Rotation**. |
| **Hide Status Bar** | On by default. Hides the time, signal and battery. |
| **Team ID** | Your Apple Developer team. The Simulator needs none. |
| **Build Number** | Tells uploads of one Version apart. See [Publish on the App Store](#publish-on-the-app-store). |
| **Icon** | See [Icons on macOS, Android and iOS](#icons-on-macos-android-and-ios). |
| **Publishing** | The App Store Connect API key. See [Publish on the App Store](#publish-on-the-app-store). |

Textures use ASTC on iOS, set in each texture's **iOS** tab. See [Settings for each platform](../graphics/textures.md#settings-for-each-platform). A package with native libraries needs them built for iOS, or the build stops and names it. See [Native libraries](../packages/making.md#native-libraries). Gamepads aren't read on iOS.

### Publish on the App Store

App Store Connect takes an `.ipa` signed with your Apple Distribution certificate, with a build number it hasn't seen for that Version. From there, TestFlight sends it to testers, and the App Store to everyone after Apple's review.

1. In App Store Connect, choose **Apps ▸ + ▸ New App** and enter the game's Bundle Identifier.
2. Set a **Team ID** in **Player ▸ iOS**, and an icon. The build stops if there's no icon.
3. In the iOS pane of Build Settings, tick **App Store (TestFlight)**. **Build** then makes `builds/ios/<Name>.ipa`.
4. To send it, tick **Upload to App Store Connect**. **Build** uploads it with the Apple Account signed in to Xcode.

TestFlight shows the build a few minutes later. After each upload, the editor raises the **Build Number** by one. Xcode makes the distribution certificate and profile if your team doesn't have them.

Xcode can sign and upload with an App Store Connect API key instead of an Apple Account. Cloud builds need one.

1. In App Store Connect, under **Users and Access ▸ Integrations ▸ App Store Connect API**, make a team key with the **Admin** role. Xcode then signs with Apple's cloud-managed certificate, so no computer needs your distribution certificate.
2. Download its `.p8` file. App Store Connect lets you download it only once. Keep it out of version control.
3. Under **Player ▸ iOS ▸ Publishing**, choose the file as **API Key**, and type its **Key ID** and the **Issuer ID**.

### iOS on a build server

A build server gives the build number with `--ios-build-number` or `ABYSS_IOS_BUILD_NUMBER`, the command line first. Its uploads don't change Player's **Build Number**. Upload from one source at a time, because App Store Connect refuses a number it has seen.

`--ios-upload` builds for App Store Connect and uploads, whatever Build Settings say. These environment variables give the API key, all three or none. They come before Player settings:

| Variable | Description |
| --- | --- |
| `ABYSS_IOS_API_KEY` | The `.p8` file. |
| `ABYSS_IOS_API_KEY_ID` | The Key ID. |
| `ABYSS_IOS_API_ISSUER_ID` | The Issuer ID. |

## Build in the cloud

**Build in Cloud** in Build Settings builds your game on abyssengine.net's machines, for platforms your computer can't build, such as Linux from Windows. It's in early testing and open only to the site's staff. It builds for Windows, macOS, Linux, Android, iOS and the web.

Your game needs an [online project](../editor/online-projects.md), and you need to be signed in. Everyone on the project sees its builds.

- The editor sends the files a clone has, without `cache`, `builds`, `.git`, `bin`, `obj` or the engine packages that `packages/.gitignore` leaves out. The machine builds it as a [command-line build](#build-from-the-command-line) of a fresh clone does, with your editor's engine version.
- The editor asks for what the platform needs in Player settings before it sends anything.
- With **Release Key** off, an Android build is signed with a new debug key each time, so remove the installed copy before you install it. With it on, the build signs with your release key once it's on abyssengine.net. See [Signing keys](#signing-keys).
- With **Upload to Google Play** ticked, an Android build uploads to Google Play once your Google Play key is on abyssengine.net too. It takes Player's **Version Code** and raises it by one.
- An iOS build is signed for the App Store and uploaded to TestFlight with your App Store Connect API key. Each one takes Player's **Build Number** and raises it by one.
- While files are sent or a build downloads, **Stop** takes the place of **Build in Cloud**.
- Builds use the build minutes of the project owner's plan. See [Pricing](https://abyssengine.net/pricing). When the plan doesn't allow a build, a dialog offers **See Plans**, or **Buy Minutes** when the month's minutes are used up.
- Each build runs on its own machine. macOS builds run one at a time, so one may wait for another. A build that takes longer than 90 minutes is stopped.

**Cloud Builds**, under the platform's settings, lists the project's latest builds:

| Button | Description |
| --- | --- |
| **Cancel** | Stops a build that's running. |
| **Download** | Unpacks a finished build into `builds/cloud-<platform>`, replacing what was there. A build you started downloads by itself while the editor is open. |
| Eye icon | Opens the build's page on abyssengine.net, with its log and downloads. |
| Trash icon | Removes the build from your list on this computer. It stays on the website. |

Builds are kept for a week.

### Signing keys

The project's secrets on abyssengine.net hold the keys cloud builds sign with. **Cloud Key**, under **Player ▸ Android ▸ Publishing** and **Player ▸ iOS ▸ Publishing**, shows whether the website has the key you set there:

| State | Description |
| --- | --- |
| **Up to date** | The website has the same key. |
| **Not the key on this computer** | The website has another key, or part of one. |
| **Not on abyssengine.net** | The website has none. |
| **On abyssengine.net** | The website has a key, but you can't compare it: only the project's owners and admins see its fingerprints. |

**Sync** sends the key: the keystore, its alias and both passwords for Android, with the **Google Play Key** if you chose one, or the `.p8` file and its two IDs for iOS. Nobody can read them back, not even you. Only the project's owners and admins can send keys, and the project's plan must be Pro.

You can also set the secrets yourself under **Account ▸ Projects** on the website. Their names are in [Android on a build server](#android-on-a-build-server) and [iOS on a build server](#ios-on-a-build-server).

## Build from the command line

Start the editor with `--build` to build a game and quit:

```shell
AbyssEditor --project path/to/SpaceRace --build
AbyssEditor --project path/to/SpaceRace --build path/to/out
AbyssEditor --project path/to/SpaceRace --build --platform web
```

| Option | Description |
| --- | --- |
| `--project` | The game's folder. |
| `--build` | Builds into the folder you give, or into the game's `builds` folder. |
| `--platform` | `web`, `android`, `ios`, or the desktop the editor runs on. |
| `--version` | The build's Version. |
| `--android-version-code` | The Android version code. |
| `--ios-build-number` | The iOS build number. |
| `--ios-upload` | Builds iOS for App Store Connect and uploads it. |
| `--google-play-upload` | Builds Android as an App Bundle and uploads it to a Google Play track: internal testing, or the one named after it. |

The exit code says whether the game built. A command line the editor doesn't understand builds nothing and exits with 1.

The editor is `AbyssEditor.exe` on Windows and `AbyssEditor` on Linux and macOS. On Windows, the Hub installs it in `%LOCALAPPDATA%\AbyssEngine\Editors\<version>`.

If the project was last opened with another engine version, the build warns and moves the project to its own version, rewriting `settings/project.json` and the `.csproj`. Build with the version the project names to avoid this.

A command-line build needs no window, GPU or screen. From a fresh copy without `cache`, it imports every asset and compiles every shader variant in `settings/shader-variants.json`. See [Shaders compiled ahead for a build](../graphics/shaders.md#shaders-compiled-ahead-for-a-build).

On Windows, PowerShell doesn't wait for the editor unless you read its output. Run it as `AbyssEditor.exe --project path/to/SpaceRace --build | Out-Host`.

### Build only the executable

To build the executable without its packs, publish your project with .NET. It needs Rust, and the Visual Studio C++ tools on Windows.

```shell
dotnet publish SpaceRace.csproj -c Release -p:AbyssPlayer=true -p:AbyssPlayerOutput=path/to/out
```

| Property | Description |
| --- | --- |
| `-p:AbyssPlayer=true` | Builds the game's executable. |
| `-p:AbyssPlayerOutput=<folder>` | Where the executable goes. |
| `-p:AbyssPlayerName=<name>` | The executable's name. The project's name by default. |
| `-p:AbyssPlayerOptimize=size` | `size` or `speed`, in place of **Optimize For**. |
| `-p:InvariantGlobalization=false` | `false` includes culture data and `true` leaves it out, in place of **Culture Data**. |

## The engine's SDK

Your project names the engine as an MSBuild SDK, with a version:

```xml
<Project Sdk="AbyssEngine.Sdk/0.7.0" />
```

Each editor carries its SDK version in its `sdk` folder. When the editor starts, it copies the SDK into `%LOCALAPPDATA%\AbyssEngine\Sdk` on Windows or `~/.local/share/AbyssEngine/Sdk` on Linux, and adds that folder to your NuGet sources as `AbyssEngine`. Then `dotnet build` and your code editor find it offline. A game builds with the version its project names, once that editor has run on the computer.

The engine's native library comes built for Windows, Linux and Apple Silicon Macs. Intel Macs aren't supported. On other computers, the build compiles it from Rust, once per version. Cargo's output goes into `%LOCALAPPDATA%\AbyssEngine\cargo\<version>`, shared by every game on that version.

A build server that has never run an editor needs the SDK in a folder NuGet knows. Copy the editor's `sdk` folder to it, and name it in a `nuget.config` beside your project:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="AbyssEngine" value="path/to/sdk" />
  </packageSources>
</configuration>
```

To download your packages, a build server needs an access token in `ABYSS_REGISTRY_TOKEN`. See [Every build puts the packages back](../packages/using.md#every-build-puts-the-packages-back).

## Notes

- A scene or prefab that can't be read, such as one that's no longer valid JSON, fails the build. The build names the file.
- The editor finds the Android SDK through `ANDROID_HOME` or `ANDROID_SDK_ROOT`, the NDK through `ANDROID_NDK_HOME` or `ANDROID_NDK_ROOT`, and Java through `JAVA_HOME`.
- On Android, the game doesn't trust certificate authorities that the phone's owner added.
- The editor uses the Xcode that `DEVELOPER_DIR` names, then the one `xcode-select` names, then the newest in `/Applications`.
- The iOS Simulator has no cube map arrays. A shader of your own that draws a lit mesh doesn't draw there, and the log says `Capability CUBE_ARRAY_TEXTURES is required`. Bevy's own materials draw.

## See also

- [The tools games are built with](install.md#the-tools-games-are-built-with)
- [Assets, identities and addresses](../concepts/assets.md)
- [Window and display](../graphics/display.md)
- [Calling JavaScript](../web/javascript.md)
- [Online projects](../editor/online-projects.md)
