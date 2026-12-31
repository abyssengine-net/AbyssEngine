# Build and run your game

Build your game into something players run: an executable for Windows, Linux or macOS, an app for Android or iOS, or a page for the web.

## Before you build

A build compiles your C# ahead of time with .NET's NativeAOT, so players don't need .NET. Your computer needs Rust and your platform's build tools (see [The tools games are built with](install.md#the-tools-games-are-built-with)). The first build on a computer compiles the engine and takes several minutes.

| Platform | Built on | Output |
| --- | --- | --- |
| Windows (x64) | Windows | `builds/win64/<Name>.exe` |
| Linux (x64) | Linux | `builds/linux64/<Name>` |
| macOS (Apple Silicon) | a Mac | `builds/macos/<Name>.app` |
| Android (ARM64) | Windows, Linux or a Mac | `builds/android/<Name>.apk` |
| iOS (ARM64) | a Mac | `builds/ios/<Name>.app` |
| Web | Windows or Linux | `builds/web/index.html` |

`<Name>` is the **Product Name** in Player settings, or the project folder's name. A macOS build needs an **Identifier**. Unless it's [notarized](#notarize-a-macos-game), macOS won't open a downloaded copy until the player allows it in **System Settings ▸ Privacy & Security**.

A macOS app is signed ad hoc unless its Build Profile's **Publishing** has your Apple Developer team's **Team ID**. With one, it's signed with the team's Developer ID Application certificate on your Mac, or else its Apple Development one. Sign the builds you give players with your team: the Keychain then keeps their [private settings](../scripting/preferences.md#private-settings) from one version to the next. A game signed ad hoc keeps them in the player's folder, because macOS would ask the player for their password after every update.

### Notarize a macOS game

macOS opens a downloaded copy of a notarized game, because Apple has checked it. It only asks once whether to open it, as it does for any app from the internet. Notarizing needs a paid Apple Developer account.

1. Make your team's **Developer ID Application** certificate in **Xcode ▸ Settings ▸ Accounts ▸ Manage Certificates**. Only the team's Account Holder can make one.
2. In App Store Connect, under **Users and Access ▸ Integrations ▸ App Store Connect API**, make a team key. The **Developer** role is enough. Download its `.p8` file, which you can download only once, and keep it out of version control.
3. Under the macOS profile's **Publishing** in Build Settings, type your **Team ID** and tick **Notarize**. Choose the `.p8` file as **API Key**, and type its **Key ID** and the **Issuer ID**.

**Build** then signs the app with the certificate, sends it to Apple and waits for the answer, which usually takes a few minutes. Apple's approval is then attached to the app, so it opens offline too. If Apple refuses the app, the build fails with Apple's reasons. Compress the app in Finder to share it.

**Build And Run** doesn't notarize. Neither can **Build in Cloud**, because the certificate is on your Mac, so turn **Notarize** off for cloud builds.

## Build with Build Settings

1. Choose **File ▸ Build Settings…** (Ctrl+Shift+B).
2. Drag scenes from the **Project** panel into **Scenes In Build**, or click **Add Open Scenes**.
3. Tick the scenes to build and drag them into order. The game opens with the first ticked scene.
4. Pick a profile on the left.
5. Click **Build**, or **Build And Run** to start the game once it's built.

Under the list, grayed, are the other scenes the build packs: each scene a `SceneRef` field names, with the file that names it, and each addressable scene, with its group if it isn't the default. An unticked scene in the list that's packed anyway shows why on its row.

If a build fails, the **Logs** panel says why.

While a build runs, the editor's icon shows how far it is, so you can minimize the editor and still see it: its taskbar button on Windows, its Dock icon on macOS, and on Linux its icon in docks that show progress, such as KDE Plasma's and Ubuntu's. On macOS, a build that can't yet say how far it is shows a striped bar. A build that fails while you're away turns the taskbar button red on Windows, puts a badge on the Dock icon on macOS, or asks for attention on Linux, until you come back to the editor.

### Build Profiles

The left side of Build Settings lists your game's **Build Profiles**. A new project has one for each platform. Add more to build one platform in several ways, such as one profile for each store you sell in.

- **+** adds a profile for a platform. The buttons beside it duplicate and delete the profile shown. Right-click a profile for the same.
- **Name** is what Build Settings and the toolbar show.
- **ID** names the build's folder, `builds/<id>`, and is what `--profile` takes. It uses lowercase letters, digits and hyphens.
- **Symbols** are compiled into your C# and your packages' C# in the profile's builds, for code such as `#if STEAM`.
- **Player ▸ Overrides** opens Player settings for the profile (see [A profile's Player settings](#a-profiles-player-settings)).
- **Profiler** puts the Profiler in the profile's builds, and Build And Run connects the game to the editor's (see [Profile a built game](../editor/profiler.md#profile-a-built-game)). Leave it off for builds you ship.
- **Override Scenes**, above the scene list, gives the profile a scene list of its own in place of the game's, such as a demo's few levels. It starts as a copy of the game's list. Untick it to build the game's list again.

A profile's builds take the packages made for its platform. The Package Manager can put a package into only some profiles (see [Which builds a package goes into](../packages/using.md#which-builds-a-package-goes-into)).

The menu at the right end of the menu bar picks a profile on this computer. The editor compiles your game with that profile's symbols, and code editors see them too. Each teammate picks their own, as the pick isn't saved in the project.

Once you change a profile, the list is saved in `settings/build.json`, with each profile's own scenes and Player values.

Your code reads the profile it was built with from `world.Application.Profile`, such as `"android-google"`. In the editor it's the profile picked at the right end of the menu bar.

## What a build writes

Beside the executable, a desktop build writes `game.abypack` with your project settings, the ticked scenes and what they use, the default Addressables group and every UI document. It also writes a pack for each other group, `THIRD-PARTY-NOTICES.txt`, and the native libraries of your packages and of the NuGet packages your code uses, such as SQLite's.

An asset that nothing uses and that isn't addressable is left out (see [Assets, identities and addresses](../concepts/assets.md)). A group marked **Add-on** is built into a folder such as `builds/win64-addons`, for you to upload (see [Add-ons](../concepts/assets.md#add-ons)).

A built game can't import models, compress textures, encode sounds, or decode JPEG, BMP or TGA images. Those calls throw an `AbyssException` with `AbyssStatus.NotInBuiltGame`. Started from a terminal, a built game writes its log there.

The executable holds only the parts of the engine your game uses, so a smaller game makes a smaller file. Sound is left out when no pack holds a sound clip and your code plays none. The interface is left out when no pack holds a UI document, a style sheet or a font and your code shows none. 3D is left out when no pack holds a model, and no scene or prefab holds a mesh, a 3D camera, a 3D light, a sky, fog, or a particle emitter, trail, line or UI panel that isn't **Flat**. Clouds are left out when no scene or prefab holds [Clouds](../graphics/clouds.md) and your code sets none. A call into a part that was left out throws an `AbyssException` with `AbyssStatus.LeftOutOfBuild`. The **Logs** panel says, after each build, which parts the executable has and which it was built without.

## Player settings

Open **Edit ▸ Project Settings… ▸ Player**, or click **Player Settings…** in Build Settings. Each platform has a tab for its own settings. To give one profile values of its own, see [A profile's Player settings](#a-profiles-player-settings).

| Property | Description |
| --- | --- |
| **Company Name**, **Version** | Your company, and the game's version as `major.minor.patch`. |
| **Product Name** | The window title and the executable's name. |
| **Identifier** | The app's ID on macOS, Android and iOS, such as `net.example.game`. |
| **Copyright** | Follows the year and **Company Name** until you type your own. |
| **Default Icon** | The image each icon size is made from. |
| **Third-Party Notices** | Untick to leave the notices file out. A `.txt` or `.md` asset whose **Import As** is **License** is added to it. |
| **Optimize For** | **Speed**, or **Size**: code about a third smaller and 8% slower in engine work, and packs about half the size but slower to build and to load. Web builds always use **Size**. |
| **Culture Data** | Makes dates, numbers and text follow each language's rules. A Linux player then needs the ICU library. |
| **Glass Shows** | What [glass](../ui/style-sheets.md#what-glass-shows) shows behind it: **Scene and UI**, or **Scene Only**, which costs nothing more. |
| **Resolution** | On desktop, the **Fullscreen Mode**, **Default Window Size** and **Resizable Window**. |
| **File Description**, **Override for Windows** | On Windows, the description File Explorer shows, and an image for each icon size. |
| **Bundle Identifier**, **Package Name** | The ID on Apple platforms and on Android. They follow the **Identifier** until you type your own. |

### Icons on macOS, Android and iOS

These platforms cut an icon to their own shape, so each tab has an **Icon** of layers. Until you set a layer, the **Default Icon** fills the shape. On iOS, clear areas become white.

On a Mac with Xcode, a macOS build also gives the app a Liquid Glass icon made of the same layers, which macOS 26 shows. The foreground becomes glass over the background. Older macOS shows the flat icon. Without Xcode, the app has only the flat icon, and the build says so.

| Layer | Description |
| --- | --- |
| **Background** | An image that fills the shape, or a color. |
| **Foreground** | An image drawn over the background. Leave a margin so it fits every shape. |
| **Monochrome** | The layer a themed launcher tints, on Android 13 and later. Only its alpha is used. |

### A profile's Player settings

The **Build Profile** menu at the top of Player settings picks what you edit. **All Profiles** edits what every profile builds. With a profile picked, a value you change is that profile's own, such as a demo's **Product Name** or a store's **Package Name**, and a dot after the field's name marks it. Click the dot to revert the field to the value all profiles share. Only the profile's platform has a tab.

A build takes the profile's values over Player's, and `--version`, `--android-version-code` and `--ios-build-number` over both. Play in the editor takes the values of the profile picked at the right end of the menu bar. After an upload, the editor raises the version code or the build number where the build took it from: the profile's own, if it has one.

## Build for the web

1. In Build Settings, pick **Web**.
2. The first time, click **Install Web Build Support**. It installs the WASI SDK, wasm-bindgen, Binaryen and Rust's WebAssembly target.
3. Click **Build** or **Build And Run**.

The build writes `index.html` and the packs, and copies your project's `web/` folder beside them (see [Calling JavaScript](../web/javascript.md)). The page plays on WebGPU, or on WebGL2 where the browser has no WebGPU. Serve the folder from a web server, as opening `index.html` from disk doesn't work. **Build And Run** serves it from the editor's Test Server.

**Player ▸ Web ▸ Web Page** picks the page the game plays on:

| Page | Description |
| --- | --- |
| **Minimal** | The game on black, with its name and a thin loading bar. |
| **Branded** | The default. The icon and name on a **Background Color**, with a bar in an **Accent Color**. |
| **Framed** | The game in a 16:9 frame, with its name and a **Fullscreen** button. |
| **Click to Play** | Shows **Play** once loaded, so sound starts with the first frame. |
| **Own Page** | Your `web/index.html`. |

**Engine Badge** adds *Made with Abyss Engine* to the Branded and Framed pages.

## Build for Android

1. In Build Settings, pick **Android**.
2. Click **Install Android Build Support**. If it installs the Android SDK, accept Google's license with **Accept and Install**.
3. In **Player ▸ Identity**, set the **Identifier**. Google Play doesn't let it change once published.
4. Click **Build**. Or connect your phone with USB debugging on and click **Build And Run**.

Android Build Support installs Java 21, the Android SDK with NDK r28, Gradle and Rust's Android targets, about 1.2 GB. If Android Studio is installed with NDK 27 or newer, the editor uses its SDK.

The APK runs on 64-bit ARM devices with Android 8.0 or later, signed with your computer's debug key unless you set a release key. **Build And Run** installs it on the first phone adb finds and shows its log in the **Logs** panel. On a phone, the first finger acts as the mouse, and `world.Input.Touches` reads every finger (see [Touch](../input/devices.md#touch)).

Your C# runs on .NET's Android runtime. `OperatingSystem.IsAndroid()` is true there, and `OperatingSystem.IsAndroidVersionAtLeast` takes the API level, such as 34 for Android 14. `HttpClient` and .NET's cryptography use Android's own, so HTTPS trusts the same certificate authorities as other apps on the phone.

| Property | Description |
| --- | --- |
| **Package Name** | Letters, digits and underscores, each part starting with a letter. Type your own if your Identifier has a hyphen. |
| **Orientation** | **Landscape** (the default), **Portrait**, or **Auto Rotation**. |
| **Hide System Bars** | Fills the screen. A swipe from an edge shows the bars. On by default. |
| **Anti-Aliasing** | The MSAA cameras use, **Off** by default. A camera whose own **MSAA** isn't 4x uses its own. |
| **Target Architectures** | **ARM64**, and **x86-64** for Chromebooks and the emulator, which makes the APK about twice the size. |

### Publish on Google Play

Google Play takes an App Bundle signed with your release key, with a larger version code than your last upload.

1. In the Android pane of Build Settings, tick **App Bundle (Google Play)**. **Build** then makes `builds/android/<Name>.aab`.
2. Check the **Version Code** in **Player ▸ Android**. By default 1.2.3 is 10203 (major × 10000 + minor × 100 + patch). Type your own if the minor or patch is 100 or more.
3. Under the profile's **Publishing** in Build Settings, turn on **Release Key** and choose a **Keystore**, or click **New…** to make one.
4. Type the **Keystore Password**, and the **Key Password** if the key has one. Pick the **Key Alias**.

**Remember** keeps the passwords in your system's password store. Back up the keystore and keep it out of version control. If you lose the key, you can't update the app unless Play App Signing holds it.

Each profile has its own **Publishing**, so profiles for different stores can sign with different keys. Profiles that use one keystore share its passwords.

### Upload to Google Play

1. In Google Cloud's console, turn on the **Google Play Android Developer API**, make a service account, and download a JSON key for it.
2. In Play Console, under **Users and permissions**, invite the service account's email and let it release apps.
3. Upload your app's first App Bundle in Play Console yourself. The API takes no upload before that.
4. Under the profile's **Publishing**, choose the JSON file as **Google Play Key**. Keep it out of version control.
5. In the Android pane of Build Settings, tick **Upload to Google Play** and pick the track.

**Build** then uploads the App Bundle as a release on that track, and raises the **Version Code** by one. While the app is a draft in Play Console, so is the release.

## Build for iOS

1. On a Mac, install Xcode 26 or later, open it once and add the iOS platform. It's also under **Xcode ▸ Settings ▸ Components**.
2. In **Player ▸ Identity**, set the **Identifier**. The App Store doesn't let it change once published.
3. In Build Settings, pick **iOS**. Under **Runs On**, pick **Simulator** (the default) or **iPhone or iPad**.
4. Click **Build** or **Build And Run**.

The app runs on iOS 18 or later. A Bundle Identifier takes letters, digits and hyphens. If your Identifier has an underscore, type your own **Bundle Identifier** under **Player ▸ iOS**.

On the Simulator, **Build And Run** starts an iPhone 16e if none is running. Gamepads aren't read on iOS. A package's native libraries must be built for iOS (see [Native libraries](../packages/making.md#native-libraries)).

### On an iPhone or an iPad

1. Under the profile's **Publishing** in Build Settings, type your **Team ID**, from Membership details at developer.apple.com. The Simulator needs none.
2. In **Xcode ▸ Settings ▸ Accounts**, sign in with your Apple Account.
3. Connect the device by USB, unlock it and trust this Mac.
4. On the device, turn on **Developer Mode** under **Settings ▸ Privacy & Security**. It restarts and asks you to confirm.

Build And Run installs on the device plugged in, so keep it unlocked until the game starts: a locked device is named in the Console, and nothing is installed. On the first build, Xcode makes any missing certificate or provisioning profile and registers the device. The app runs only on the devices its profile lists. It fills the screen under the notch too, so keep its UI in the [safe area](../ui/style-sheets.md#the-safe-area).

| Property | Description |
| --- | --- |
| **Orientation** | **Landscape** (the default), **Portrait**, or **Auto Rotation**. |
| **Hide Status Bar** | Hides the time, signal and battery. On by default. |
| **Build Number** | Tells uploads of one Version apart. The editor raises it by one after each upload. |

### Publish on the App Store

App Store Connect takes an `.ipa` with a build number it hasn't seen for that Version.

1. In App Store Connect, choose **Apps ▸ + ▸ New App** and enter the game's Bundle Identifier.
2. Set a **Team ID** under the profile's **Publishing**, and an icon in **Player ▸ iOS**.
3. In the iOS pane of Build Settings, tick **App Store (TestFlight)**. **Build** then makes `builds/ios/<Name>.ipa`.
4. Tick **Upload to App Store Connect**. **Build** uploads with the Apple Account signed in to Xcode, and TestFlight shows the build a few minutes later.

Xcode makes the distribution certificate and profile if your team has none. To sign and upload with an App Store Connect API key, as cloud builds do:

1. In App Store Connect, under **Users and Access ▸ Integrations ▸ App Store Connect API**, make a team key with the **Admin** role.
2. Download its `.p8` file, which you can download only once. Keep it out of version control.
3. Under the profile's **Publishing**, choose the file as **API Key**, and type its **Key ID** and the **Issuer ID**.

### Store numbers on abyssengine.net

If your game has an [online project](../editor/online-projects.md) and you're signed in, abyssengine.net keeps the number of each app's latest build for Google Play and the App Store. Every App Bundle, and every `.ipa` for App Store Connect, asks it for a number, on any computer or in the cloud. The build gets Player's number if that's higher than the last one, or else the next one. So two builds never share a number.

**Version Code** and **Build Number** in Player then show the next build's number, with a cloud at the right end of the field. Type a number to make it the next one. Only the project's owner, or its team's owners and admins, can lower it. The project's page on abyssengine.net shows the numbers, and they can be changed there too. The editor no longer raises Player's numbers after an upload.

## Build in the cloud

**Build in Cloud** in Build Settings builds the profile shown on abyssengine.net's machines, for platforms your computer can't build, such as Linux from Windows. It builds for Windows, macOS, Linux, Android, iOS and the web; macOS and iOS builds need the Pro plan.

Your game needs an [online project](../editor/online-projects.md), and you need to be signed in. The editor sends the files a clone of the project has, and the machine builds them with your editor's engine version. Builds use the build minutes of the project owner's plan (see [Pricing](https://abyssengine.net/pricing)). A build that takes longer than 90 minutes is stopped.

An Android build signs with your release key, and uploads to Google Play if **Upload to Google Play** is ticked, once those keys are on abyssengine.net (see [Signing keys](#signing-keys)). With **Release Key** off, each build has a new debug key, so remove the installed copy before you install it. An iOS build is uploaded to TestFlight with your App Store Connect API key. Each upload raises Player's **Version Code** or **Build Number** by one.

**Cloud Builds**, under the profile's settings, lists the project's builds of the last week for everyone on it. Each is named after its profile's ID, such as `windows-steam-3`. **Download** unpacks one into `builds/cloud-<ID>`, and a build you started downloads by itself while the editor is open.

### Signing keys

Cloud builds sign with keys kept in the project's secrets on abyssengine.net. **Cloud Key**, under an Android or iOS profile's **Publishing**, shows whether the website has the key you set there. **Sync** sends it, with the **Google Play Key** if you chose one. Nobody can read it back.

Only the project's owners and admins can compare and send keys, and the project's plan must be Pro. You can also set the secrets under **Account ▸ Projects** on the website, by the names in [Environment variables](#environment-variables).

## Build from the command line

Start the editor with `--build` to build a game and quit:

```shell
AbyssEditor --project path/to/SpaceRace --build
AbyssEditor --project path/to/SpaceRace --build path/to/out
AbyssEditor --project path/to/SpaceRace --build --profile web
```

| Option | Description |
| --- | --- |
| `--project` | The game's folder. |
| `--build` | Builds into the folder you give, or into the game's `builds` folder. |
| `--profile` | The ID of the [Build Profile](#build-profiles) to build. Without it, the profile picked on this computer, or the only one for the editor's platform. |
| `--version`, `--android-version-code`, `--ios-build-number` | The Version, the Android version code and the iOS build number. |
| `--ios-upload` | Builds iOS for App Store Connect and uploads it. |
| `--google-play-upload` | Builds an App Bundle and uploads it to internal testing, or to the track named after it: `alpha`, `beta` or `production`. |

The exit code says whether the game built. The editor is `AbyssEditor` on Linux, `AbyssEditor.exe` on Windows, where the Hub installs it in `%LOCALAPPDATA%\AbyssEngine\Editors\<version>`, and on a Mac the program in its app, `Abyss Engine.app/Contents/MacOS/AbyssEditor`. In PowerShell, add `| Out-Host` so it waits for the editor.

A command-line build needs no window, GPU or screen. If the project names another engine version, the build moves the project to its own, so build with the version the project names.

### Environment variables

A build server can set these in place of Player settings. Command-line options come before them.

- `ABYSS_VERSION`, `ABYSS_ANDROID_VERSION_CODE` and `ABYSS_IOS_BUILD_NUMBER`: the Version, the Android version code and the iOS build number.
- `ABYSS_ANDROID_KEYSTORE`, `ABYSS_ANDROID_KEYSTORE_PASSWORD`, `ABYSS_ANDROID_KEY_ALIAS` and `ABYSS_ANDROID_KEY_PASSWORD`: the Android release key. A keystore set here signs even when **Release Key** is off.
- `ABYSS_GOOGLE_PLAY_KEY`: the Google Play service account's JSON key.
- `ABYSS_IOS_API_KEY`, `ABYSS_IOS_API_KEY_ID` and `ABYSS_IOS_API_ISSUER_ID`: the App Store Connect `.p8` file, its Key ID and the Issuer ID. Set all three or none.
- `ABYSS_MAC_API_KEY`, `ABYSS_MAC_API_KEY_ID` and `ABYSS_MAC_API_ISSUER_ID`: the same for the key a macOS game is notarized with. Set all three or none.

Upload from one source at a time. Google Play refuses a version code that isn't larger than the last, and App Store Connect refuses a build number it has seen.

### Build only the executable

To build the executable without its packs, publish your project with .NET. It needs Rust, and the Visual Studio C++ tools on Windows.

```shell
dotnet publish SpaceRace.csproj -c Release -p:AbyssPlayer=true -p:AbyssPlayerOutput=path/to/out
```

`-p:AbyssPlayerName=<name>` names the executable. `-p:AbyssPlayerOptimize=size` or `speed` takes the place of **Optimize For**, and `-p:InvariantGlobalization=false` the place of **Culture Data**.

Built this way, the executable holds every part of the engine, as the build can't see what your packs hold. `-p:AbyssEngineModules="gamepads"` names the parts to keep instead: `audio`, `gamepads`, `ui` and `3d`, separated by `;`.

## The engine's SDK

Your project names the engine as an MSBuild SDK, with a version:

```xml
<Project Sdk="AbyssEngine.Sdk/0.23.0" />
```

When an editor starts, it copies its SDK into `%LOCALAPPDATA%\AbyssEngine\Sdk` on Windows or `~/.local/share/AbyssEngine/Sdk` on Linux, and adds that folder to your NuGet sources. So `dotnet build` finds that version offline.

A build server that has never run an editor gets the SDK from nuget.org, as it gets any other package. For a version before 0.9.0, or a server without internet access, copy the editor's `sdk` folder to it, and name it in a `nuget.config` beside your project:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="AbyssEngine" value="path/to/sdk" />
  </packageSources>
</configuration>
```

To download your packages, a build server needs an access token in `ABYSS_REGISTRY_TOKEN`. See [Every build puts the packages back](../packages/using.md#every-build-puts-the-packages-back).

## See also

- [The tools games are built with](install.md#the-tools-games-are-built-with)
- [Assets, identities and addresses](../concepts/assets.md)
- [Window and display](../graphics/display.md)
- [Calling JavaScript](../web/javascript.md)
- [Online projects](../editor/online-projects.md)
