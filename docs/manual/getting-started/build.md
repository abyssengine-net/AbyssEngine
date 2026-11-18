# Build and run your game

Build your game into something players run: an executable for Windows, Linux or macOS, an app for Android or iOS, or a page for the web. This page covers Build Settings, what a build writes, how a built game starts, the Player settings a build uses, building from the command line, and the engine's SDK that every game's project names.

## Before you build

A build compiles your game's C# ahead of time with .NET's NativeAOT and links it with the engine and any Rust your game has. Players need no .NET runtime, and nothing is compiled while the game plays. To build, your computer needs Rust and your platform's build tools; see [The tools games are built with](install.md#the-tools-games-are-built-with).

Each desktop platform is built on itself. The editor builds for the system it runs on: Windows on Windows, Linux on Linux, macOS on a Mac. The web is built from the editor on Windows or Linux, Android from the editor on any of the three, and iOS from the editor on a Mac.

The first build on a computer compiles the engine for your game's executable, which takes minutes; the status line says how long so far. Later builds reuse that work and are much quicker. **Stop** in Build Settings, or closing the editor, stops a build.

## Build with Build Settings

1. Choose **File ▸ Build Settings…** (Ctrl+Shift+B).
2. Under **Scenes In Build**, list the scenes your game has. Drag them in from the Project panel, or click **Add Open Scenes**.
3. Tick the scenes to build, and drag the rows into order. The first ticked scene is the one the game opens with. Delete, or **Remove From Build** on a row's right-click menu, takes a scene out.
4. Pick a platform on the left.
5. Click **Build**, or **Build And Run** to start the game once it is built.

The list is saved in `settings/build.json`. The window says where the build goes, such as `Builds to builds/win64`, with a button that shows the folder in your file manager. A bar beside the buttons shows how far along a build is, and if it fails, the Logs panel says why. While a build runs, **Stop** takes the buttons' place: it stops the build where it is, building no executable after the packs, and **Build And Run** then starts nothing. The folder keeps what the build had written until the next build writes its own.

**Last Build** lists each pack the build wrote, its size and what it holds, and names any assets it left out because nothing reaches them.

## Platforms

| Platform | Built in the editor on | What the build is |
| --- | --- | --- |
| Windows (x64) | Windows | `builds/win64/<Name>.exe` |
| Linux (x64) | Linux | `builds/linux64/<Name>`, an executable with no extension |
| macOS (Apple Silicon) | a Mac | `builds/macos/<Name>.app` |
| Android (ARM64) | Windows, Linux or a Mac | `builds/android/<Name>.apk` |
| iOS (ARM64) | a Mac | `builds/ios/<Name>.app`, for an iPhone, an iPad or the Simulator |
| Web | Windows or Linux | `builds/web/index.html` |

`<Name>` is the Product Name in Player settings, or the project folder's name if that is empty. Picking a platform the editor does not build for on your computer says where it is built.

## What a build writes

Beside the executable, a desktop build writes:

- `game.abypack`, the main pack: the ticked scenes and everything they reach, such as models, materials, images and prefabs, plus the assets in the default group of **Window ▸ Addressables** and every UI document.
- A pack for each other Addressables group that ships with the game.
- `THIRD-PARTY-NOTICES.txt`: the licenses of the code your game carries, such as the engine, Bevy and the .NET runtime, which most of them ask to go with it. A `.txt` or `.md` file in your assets whose **Import As** is **License** is added too, such as a font's license.
- The native libraries of your packages, for that platform.

An Addressables group marked **Add-on** is built into a folder beside the build's, such as `builds/win64-addons`, with a list of what is in it, named by the game's Version (`catalog_1.23.1.json`) or `catalog.json`: upload that folder, and ship the other. See [Add-ons](../concepts/assets.md#add-ons). To try the downloads before you upload anything, tick **Serve Add-ons** in **Project Settings ▸ Add-ons**, and **Build And Run** starts the game downloading its add-ons from your computer (see [Trying add-ons on your computer](../concepts/assets.md#trying-add-ons-on-your-computer)).

What nothing reaches and is not addressable is left out. To load an asset by name rather than through a scene, mark it addressable (see [Assets, identities and addresses](../concepts/assets.md)). **Build Packs** in the Addressables window writes the packs again without building the executable.

A macOS build is an app: the executable and the packages' libraries in `Contents/MacOS`, and the packs, the notices and the icon in `Contents/Resources`. It is signed ad hoc so a Mac runs it. Notarizing, which a downloaded game needs to open without macOS asking first, is not done yet. A macOS build needs an **Identifier** in Player's Identity, or a **Bundle Identifier** of its own in its macOS tab, and asks for one before it starts.

A build makes the packs first, then the executable. Before packing, it waits for every image and model to finish importing, since each asset goes in as the engine keeps it. Each pack is written beside where it goes and then put in place whole, so a pack that fails to build leaves the one from before, and stops the build there. A scene or prefab the pack would hold that cannot be read, such as one whose file is no longer valid JSON, fails it, and the build names the file. The status line says how far along it is, and the Logs panel and **Last Build** say what each pack holds.

## How a built game starts

A built game reads nothing from your project's folders. Its executable reads `game.abypack` beside it (inside `Contents/Resources` in a Mac app), which also holds the project's settings: the scenes in the build, Player, input, layers and the rest. It opens its window as Player says, mounts every other pack beside it that your game's build made, attaches the add-ons it finds in `addons` beside it or in the player's folder, and opens the first scene ticked in Build Settings.

Each entry in a pack is compressed where that makes it smaller, and is checked as it is read. See [Packs](../concepts/assets.md#packs) for what each pack holds.

A built game has none of what only the editor does. It cannot import a glTF, FBX or OBJ file, compress a texture, encode a sound or decode a JPEG, BMP or TGA image, since everything it reads was imported before it was packed, and it has none of the Scene panel's grid, outlines and draw modes. What your C# calls of these throws an `AbyssException` whose `Status` is `AbyssStatus.NotInBuiltGame`, saying which it was.

A built game takes these on its command line:

| Option | What it does |
| --- | --- |
| `--pack <file>` | Plays from another main pack in place of the `game.abypack` beside it |
| `--no-vsync` | Draws as fast as it can, without waiting for the display, as you would to measure its speed |

Started from a terminal, a built game writes its log there.

## Player settings

**Edit ▸ Project Settings… ▸ Player**, or **Player Settings…** in Build Settings, says what a build is called and how it starts. It is saved in `settings/player.json`.

What every platform shares comes first, in sections:

| Section | Settings |
| --- | --- |
| **Identity** | **Company Name**; **Product Name**, the window's title and the executable's name; **Identifier**, what macOS, Android and iOS know the app by: a domain you own reversed, then the game, as `net.example.game`; **Version**, as `major.minor.patch`; **Copyright**, which follows the year and the Company Name until you type your own |
| **Icon** | **Default Icon**, an image from your assets. Each size an executable needs is made from it. |
| **Licenses** | **Third-Party Notices**: untick it to leave the notices file out |
| **Executable** | **Optimize For** and **Culture Data** |

Under them, each platform Build Settings lists has a tab of its own. **Player Settings…** in Build Settings opens the tab of the platform picked there, and a search in Project Settings lights each tab holding a setting it finds.

| Tab | Settings |
| --- | --- |
| **Windows** | **File Description**, and **Override for Windows** to give each icon size an image of its own; what File Explorer will show of the executable; and **Resolution** |
| **Linux** | **Resolution** |
| **macOS** | **Bundle Identifier**, which follows the Identifier until you type your own: letters, digits and hyphens between dots; **Icon**, its layers (see [Icons on macOS, Android and iOS](#icons-on-macos-android-and-ios)); and **Resolution** |
| **Web** | **Web Page**, **Background Color**, **Accent Color** and **Engine Badge** (see below) |
| **Android** | **Package Name**, which follows the Identifier until you type your own; **Version Code**, **Orientation**, **Hide System Bars**, **Anti-Aliasing** and **Target Architectures**; **Icon**, its layers; and **Publishing**, the release key (see [Build for Android](#build-for-android)) |
| **iOS** | **Bundle Identifier**, which follows the Identifier until you type your own: letters, digits and hyphens between dots; **Orientation**, **Hide Status Bar** and **Team ID** (see [Build for iOS](#build-for-ios)); and **Icon**, its layers |

**Resolution**, the window a desktop game opens, is one setting for Windows, Linux and macOS, shown in each one's tab: **Fullscreen Mode** (Windowed or Borderless Fullscreen), **Default Window Size** and **Resizable Window**.

On Windows, the company, description, version, copyright and product name are written into the executable, and File Explorer shows them in its Details tab.

### Icons on macOS, Android and iOS

macOS, Android and iOS cut an app's icon to a shape of their own: macOS puts it on a rounded plate, and from macOS 26 puts a picture that is not that plate on a gray plate of its own; an Android launcher masks it to its own shape, a circle, a squircle or a rounded square; iOS rounds the corners of a square the icon fills. So each has an **Icon** of layers in its own Player tab, made as the platform takes them:

| Layer | macOS | Android | iOS |
| --- | --- | --- | --- |
| **Background** | An image filling the plate, or a color | An image filling the shape, or a color | An image filling the square, or a color |
| **Foreground** | An image over the background | An image over the background | An image over the background |
| **Monochrome** | | The layer a themed launcher tints on Android 13 and later, its alpha alone read | |

Each image is a whole layer, as each platform's own tools make them: a foreground keeps its own margin, so what matters stays inside what every shape keeps. On a Mac the build puts the layers together on the plate, with its shadow, at every size the app carries; on Android it writes each layer at every screen density and the launcher puts them together; on iOS it puts them together on one square of 1024 pixels, white wherever they leave it clear, as an iOS icon has no transparency, and Xcode makes every size an iPhone and an iPad show from it. The section shows the icon as the platform does.

Until any layer is set, a platform's icon is the **Default Icon** filling its shape: cut to the plate on a Mac, on Android filling what the launcher shows, and on iOS filling the square. That suits a square picture. A picture with transparency, such as a logo, looks best as a Foreground over a Background color. A game with no icon at all has the platform's own.

**Optimize For** builds for **Speed**, or for **Size**: about a third smaller and about 8% slower in the engine's own work, with your C# compiled the same either way. Each is built separately, so the first build after switching takes longer.

**Culture Data**, off at first, makes dates, numbers and text follow each language's rules. A Linux player then needs the ICU library installed; off, the game starts on any Linux machine.

## Build for the web

1. In Build Settings, pick **Web**.
2. The first time, click **Install Web Build Support**. It installs the WASI SDK, wasm-bindgen, Binaryen and Rust's WebAssembly target, once for the computer.
3. Click **Build**, or **Build And Run**.

A web build writes `index.html`, with your C# compiled to WebAssembly and linked with the engine twice, once for WebGPU and once for WebGL2. The page plays the WebGPU build where the browser has it. The packs go beside it. Any web server can serve the folder, but opening `index.html` straight from disk does not work, as a page loads its modules and packs from a server. Let the browser keep the files between visits, as most servers do by sending each file's ETag or date: a server that tells it not to (`Cache-Control: no-store`) makes every visit download the whole game again. **Build And Run** serves the `builds` folder on your own computer, from the editor's Test Server, and opens the page in your default browser.

Your project's `web/` folder is copied over what the build writes, so its files land beside `index.html`. Its own `web/index.html` is used only as the Own Page below. See [Calling JavaScript](../web/javascript.md) for the scripts a game's page runs, how C# and the page call each other, and making a page of your own.

**Player ▸ Web ▸ Web Page** picks the page the game plays on:

| Page | What it shows |
| --- | --- |
| **Minimal** | The game on black, its name and a thin loading bar |
| **Branded** (the default) | The game's icon and name on its Background Color, and a rounded bar in its Accent Color |
| **Framed** | The game in a 16:9 frame, its name above and a Fullscreen button |
| **Click to Play** | Everything loaded, then a Play button, so the game's sound starts with its first frame |
| **Own Page** | Your game's own `web/index.html`, once it has one |

**Engine Badge** adds a line saying *Made with Abyss Engine* to the Branded and Framed pages.

## Build for Android

1. In Build Settings, pick **Android**. Until everything an Android build needs is on the computer, the window lists what is missing.
2. Click **Install Android Build Support**. Where the Android SDK is to be installed, it first shows Google's Android SDK license, and installs once you click **Accept and Install**. It installs, once for the computer, whatever is missing of: Java 21 (Eclipse Temurin), which Android's build tools run on; the Android SDK, with its platform and build tools, adb, and NDK r28, which links the game for Android; Gradle, which makes the app; and Rust's Android targets, for 64-bit ARM and x86-64. That is up to about 1.2 GB to download the first time, into the editor's folder for the computer (`%LOCALAPPDATA%\AbyssEngine\AndroidBuildSupport` on Windows), with no administrator asked. Where Android Studio and its SDK with an NDK 27 or newer are installed already, those are used, and so is a Java 17 or newer. Gradle is always the editor's own, the version the engine's Android project is written for, and both Rust targets are needed whatever **Target Architectures** says.
3. In **Player ▸ Identity**, give the game an **Identifier**: a domain you own reversed, then the game, as `net.example.game`. Android's **Package Name** follows it, and Android and Google Play know the app by it. Google Play never lets it change. Android takes letters, digits and underscores, each part starting with a letter, so an Identifier with a hyphen needs a Package Name of its own under **Player ▸ Android**, which the Identifier field says. A build asks for one before it starts.
4. Click **Build**, or plug in your phone with USB debugging on (in its **Developer options**) and click **Build And Run**.

An Android build is an APK, `builds/android/<Name>.apk`: your C# compiled ahead of time for Android and linked with the engine into one library, Google's GameActivity that starts it, and the packs, which the game reads where they lie inside the APK. It runs on 64-bit ARM phones and tablets with Android 8.0 or later, which is nearly all of them, and with **x86-64** ticked under **Target Architectures** on Chromebooks and Android's emulator on a PC too. It is a release build, signed with your computer's debug key unless **Player ▸ Android ▸ Publishing** gives it a release key: any phone of yours installs either, but Google Play takes only an app signed with your release key (see [Publish on Google Play](#publish-on-google-play)).

**Build And Run** installs the app on the first phone adb sees, keeping its data from the last time, starts it, and shows in the Logs panel what it says as it plays: the engine's log, what your C# writes with `Log` or `Console`, and its errors, an exception nothing caught among them. The game goes on playing after the next Build And Run, or after the editor closes; the editor just stops showing its log.

The editor finds the Android SDK where `ANDROID_HOME` or `ANDROID_SDK_ROOT` says, or its own, or where Android Studio installs it; the NDK where `ANDROID_NDK_HOME` or `ANDROID_NDK_ROOT` says, or in the SDK's `ndk` folder; and Java where `JAVA_HOME` says, in Android Studio or where Java installers put it, or its own.

.NET's cryptography and HTTPS work in a game on Android as on a desktop: `HttpClient`, `SslStream`, hashing and `RandomNumberGenerator`. An Android build links in OpenSSL, which Android gives an app none of, and the game trusts the certificate authorities the phone's own apps trust; one a phone's owner added is left out, as Android leaves it out for an app that does not ask. Every game asks for the **INTERNET** permission, which Android grants as the app installs without asking the player, so add-ons download and a game's own requests go out.

**Player ▸ Android** also says how the game is held and drawn:

| Setting | What it does |
| --- | --- |
| **Orientation** | **Landscape** (the default), on its side either way round; **Portrait**, upright either way up; or **Auto Rotation**, any way, unless the phone's owner has locked it. The game turns as the phone does. |
| **Hide System Bars** | On at first: the game has the whole screen, and a swipe from an edge shows the status and navigation bars for a moment |
| **Anti-Aliasing** | The MSAA a camera draws with on a phone where its own **MSAA** in the Inspector is left as it is: **Off** at first, or 2x, 4x or 8x |
| **Target Architectures** | **ARM64**, always: every Android phone and tablet of recent years, and Google Play asks it of every app. **x86-64** as well, unticked at first: for Chromebooks and Android's emulator on a PC, which run an ARM app slowly or not at all. The game is then compiled twice, so the build takes longer, and an APK carries both, about twice the size; from an App Bundle, Google Play gives each device only its own. |

On a desktop a camera draws with 4x MSAA unless you choose otherwise. A phone's GPU pays for MSAA in every pass a picture is drawn in, writing all its samples out to the phone's memory and reading them back: on a mid-range phone a menu that drew 44 frames a second with 4x drew the screen's full 90 without. So on Android cameras draw without it, unless **Anti-Aliasing** says otherwise or a camera's own **MSAA** was set to something other than 4x. Interface and sprites have smooth edges of their own; it is the edges of 3D models that MSAA smooths.

On a phone, the first finger on the screen is the mouse: it moves the pointer, and touching is the left button, so buttons and sliders work as they do on a desktop. A second finger does nothing yet, as there is no multi-touch in C#. A style sheet tells a touch screen by the `touch` class (see [Selectors](../ui/style-sheets.md#selectors)).

### Publish on Google Play

Google Play takes an App Bundle, signed with your release key, whose version code is larger than the last one you uploaded.

- **App Bundle**: tick **App Bundle (Google Play)** in Build Settings' Android pane, and **Build** makes `builds/android/<Name>.aab`, which Play makes each phone's APK from. **Build And Run** always makes an APK, as a phone cannot install an App Bundle.
- **Version Code**: in **Player ▸ Android**, worked out of the Version until you type a number of your own: its major times 10000, its minor times 100 and its patch, so 1.2.3 is 10203 and it rises as the Version does. A minor or a patch of 100 or more cannot be worked out, so type one. Players never see it; they see the Version.
- **Release key**: under **Player ▸ Android ▸ Publishing**, turn on **Release Key** and choose a **Keystore**, or click **New…** to make one with Java's keytool: where it goes, the key's alias, its password and your name for its certificate. Type the **Keystore Password**, and the **Key Password** where the key has a password of its own. Each is held while the editor runs, and with **Remember** ticked kept on this computer in its own store of passwords (Windows' Credential Manager, the macOS keychain), never in the project. **Key Alias** lists the keys once the password opens the keystore. Before a build compiles anything, it checks that the keystore opens and holds the key.

Keep the keystore out of version control and back it up: an app signed with a key you have lost can never be updated on Play, unless Play App Signing holds your key.

### On a build server

A build server builds from the command line (see [Build from the command line](#build-from-the-command-line)) and gives what Player cannot hold in its environment, or for one build on the command line. Nothing it is given is written into the project.

| Variable | What it gives |
| --- | --- |
| `ABYSS_ANDROID_KEYSTORE` | The keystore, in place of Player's, which signs the build with a release key even where Player's is off |
| `ABYSS_ANDROID_KEYSTORE_PASSWORD` | The keystore's password |
| `ABYSS_ANDROID_KEY_ALIAS` | The key's alias, in place of Player's |
| `ABYSS_ANDROID_KEY_PASSWORD` | The key's own password, where it has one |
| `ABYSS_ANDROID_VERSION_CODE` | The version code, in place of Player's |
| `ABYSS_VERSION` | The Version, in place of Player's, for every platform |

`--android-version-code` and `--version` on the command line come before the environment's, which come before Player's. A build server's run number makes a good version code, as it rises with every build. Upload from one source only: once Play holds a larger code than your build server's, every upload after it is refused.

## Build for iOS

1. On a Mac, install Xcode from the App Store, open it once, and add the iOS platform it offers, or later under **Xcode ▸ Settings ▸ Components**: its SDKs and the Simulator. Until Xcode is there, Build Settings lists what is missing.
2. In **Player ▸ Identity**, give the game an **Identifier**: a domain you own reversed, then the game, as `net.example.game`. iOS's **Bundle Identifier** follows it, and iOS and the App Store know the app by it. The App Store never lets it change. iOS takes letters, digits and hyphens between dots, so an Identifier with an underscore needs a Bundle Identifier of its own under **Player ▸ iOS**. A build asks for one before it starts.
3. In Build Settings, pick **iOS** and what it **Runs On**: the **Simulator**, as it does until you choose, or an **iPhone or iPad** (see [On an iPhone or an iPad](#on-an-iphone-or-an-ipad)). Then click **Build** or **Build And Run**.

An iOS build is an app, `builds/ios/<Name>.app`: your C# compiled ahead of time for iOS and linked with the engine into one executable, with the packs and the notices beside it inside the app. It runs on iOS 18 or later, which every iPhone from the iPhone XS and XR has. For the Simulator it is signed ad hoc, and **Build And Run** starts a simulated iPhone, the one already started or else an iPhone 16e, shows it in Simulator, installs the game on it, starts it, and shows what it writes in the Console. The game goes on playing in the Simulator after the next Build And Run or the editor closes; only the Console stops following it.

### On an iPhone or an iPad

An app for a device is signed for your Apple Developer team, and runs only on the devices its provisioning profile lists:

1. In **Player ▸ iOS**, type your team's **Team ID**, ten letters and digits, as your account's Membership details at developer.apple.com show it.
2. In **Xcode ▸ Settings ▸ Accounts**, sign in with your Apple Account.
3. Plug the iPhone or iPad in by USB, unlock it and trust this Mac. Turn on its **Developer Mode** under **Settings ▸ Privacy & Security**; it restarts, and asks once more as it starts again.

The first build for a device finds your team's Apple Development certificate in this Mac's keychain, and a development profile for the app and the device among Xcode's. Where either is missing, Xcode makes it: the editor has it build an empty app with the same Bundle Identifier and team, which registers the device with your team, makes the certificate where this Mac has none, and makes the profile, in a few seconds. The app carries the profile, signed with your certificate. **Build And Run** installs it on the device plugged in, starts it, and shows what it writes in the Console until it ends; the game goes on playing after the next Build And Run or the editor closes.

The editor builds with the Xcode `DEVELOPER_DIR` names, else the one `xcode-select` names, else the newest in `/Applications`, so `xcode-select` may go on naming the Command Line Tools. The first build adds Rust's two iOS targets, for a device and for the Simulator. An Xcode whose iOS SDK is 27 or later is passed over: an app built with it launches only with UIKit's scene life cycle, which the engine does not have yet, while one built with Xcode 26 launches on iOS 27 too. Keep Xcode 26 to build for iOS.

On iOS the game fills the screen, whatever **Resolution** says, under the notch and the home bar too: keep its interface inside the [safe area](../ui/style-sheets.md#the-safe-area). **Player ▸ iOS** says how it is held and shown:

| Setting | What it does |
| --- | --- |
| **Orientation** | **Landscape**, on its side either way round, unless you choose; **Portrait**, upright, and on an iPad upside down too; or **Auto Rotation**, any way, as the device turns |
| **Hide Status Bar** | The time, the signal and the battery hidden over the game, as they are unless you untick it |
| **Team ID** | Your Apple Developer team, which an app for an iPhone or an iPad is signed for; the Simulator needs none |
| **Build Number** | The number App Store Connect tells one upload of a Version from another by: 1 until you type one (see [Publish on the App Store](#publish-on-the-app-store)) |
| **Icon** | Its layers, filling the square iOS rounds (see [Icons on macOS, Android and iOS](#icons-on-macos-android-and-ios)); the Default Icon until any is set |

Textures are imported for iOS as ASTC, as for Android, from each texture's **iOS** tab (see [Settings for each platform](../graphics/textures.md#settings-for-each-platform)): iPhones and iPads sample ASTC, and the Simulator samples no BC format. The engine's packages, Physics 2D, Physics 3D and Navigation, carry their libraries built for iOS, which the build links into the game's executable. Another package with native libraries is built for iOS once it carries them built for it too (see [Native libraries](../packages/making.md#native-libraries)); until then the build stops and says which. Gamepads are not read on iOS. The Simulator's GPU has fewer features than a device's: it has no cube map arrays, which the shadows of Bevy's point lights use, so a shader of your game's that draws a lit mesh is not drawn in the Simulator, and the Console says `Capability CUBE_ARRAY_TEXTURES is required`. Bevy's own materials draw there as they do everywhere.

### Publish on the App Store

App Store Connect takes an `.ipa`, signed with your team's Apple Distribution certificate and an App Store provisioning profile, whose build number it has not seen for that Version. TestFlight gives it to your testers from there, and the App Store to everyone once Apple has reviewed it.

- **App Store**: tick **App Store (TestFlight)** in Build Settings' iOS pane, and **Build** makes `builds/ios/<Name>.ipa`. **Build And Run** always makes an app to install, for the Simulator or the device as **Run On** says.
- **Team ID** in **Player ▸ iOS**, as for a device; no device need be plugged in.
- **An icon**: the **Default Icon**, or iOS's own **Icon** layers. App Store Connect takes no app without one, so a build for it without one stops before it starts, and one whose icon cannot be made stops too.
- **Upload to App Store Connect**, under the App Store tick: Build then sends the `.ipa` to App Store Connect with the Apple Account signed in to Xcode, no password asked of you. The app's record must be there first: in App Store Connect, **Apps ▸ + ▸ New App**, with the game's Bundle Identifier. TestFlight shows the build once Apple has processed it, in a few minutes, and your testers install it with the TestFlight app.
- **Build Number** in **Player ▸ iOS**, `CFBundleVersion`: 1 until you type one. App Store Connect takes each number once for a Version, so after each upload it takes, the editor raises the Build Number by one. Players never see it; they see the Version.

The build makes the app for a device and signs it ad hoc, then puts it in an Xcode archive, `builds/ios/<Name>.xcarchive`, and has Xcode export it, as Xcode's Organizer exports an archive of its own: Xcode signs it with your Apple Distribution certificate and an App Store profile for its Bundle Identifier, both made where your team has none yet, with the Apple Account signed in under **Xcode ▸ Settings ▸ Accounts**, and writes the `.ipa`. The app says which Xcode and SDK built it and that it uses no encryption but Apple's own, HTTPS's, so TestFlight does not ask of each build; and it carries a privacy manifest declaring the APIs the engine calls that Apple asks a reason for.

A build server gives the build number with `--ios-build-number` on the command line, or in `ABYSS_IOS_BUILD_NUMBER`, the command line's first; nothing it gives is written into the project, and its uploads leave Player's Build Number as it is. Upload from one source at a time: App Store Connect refuses a number it has seen, wherever it came from.

## Build from the command line

The editor builds a game and quits when you start it with `--build`, which suits scripts and build machines:

```shell
AbyssEditor --project path/to/SpaceRace --build
AbyssEditor --project path/to/SpaceRace --build path/to/out
AbyssEditor --project path/to/SpaceRace --build --platform web
```

- `--project` is the game's folder.
- `--build` with no folder builds into the game's own `builds` folder, as Build Settings does; with one, it builds there.
- `--platform` says what to build for: `web`, `android`, `ios`, or the desktop the editor runs on.
- `--version` gives the build its Version, `--android-version-code` its Android version code, and `--ios-build-number` its iOS build number, in place of Player's, for that build alone (see [On a build server](#on-a-build-server) and [Publish on the App Store](#publish-on-the-app-store)).

The exit code says whether the game built. A command line the editor doesn't wholly understand builds nothing and exits with 1, saying why: a switch it doesn't know, one with no value, or a version or version code it can't take. The editor's executable is `AbyssEditor.exe` on Windows and `AbyssEditor` on Linux and macOS; the Hub installs each version in `%LOCALAPPDATA%\AbyssEngine\Editors\<version>` on Windows. A command-line build of a project last opened by another engine version says so as a warning, rather than asking, and then moves the project to its own version, as **Open** does in the editor: it rewrites `settings/project.json` and the engine SDK version the `.csproj` names. Build with the editor of the version the project names to leave both as they are.

A command-line build opens no window and needs no GPU and no screen, so it runs on a build machine as well as on yours:

- **It needs nothing but the game's files.** From a fresh copy of the game, with no `cache` folder, it imports every asset from its source and compiles every shader variant in `settings/shader-variants.json` for the platform (see [Shaders compiled ahead for a build](../graphics/shaders.md#shaders-compiled-ahead-for-a-build)). A copy with a `cache` builds faster, importing only what changed.
- **It says what it does as it goes**, in the terminal it was started from, or in whatever reads its output, such as a build machine's log. On Windows, PowerShell does not wait for the editor to finish unless its output is read, so run it as `AbyssEditor.exe --project path/to/SpaceRace --build | Out-Host`.

To build only the executable, without its packs, publish the game's project with .NET:

```shell
dotnet publish SpaceRace.csproj -c Release -p:AbyssPlayer=true -p:AbyssPlayerOutput=path/to/out
```

| Property | What it does |
| --- | --- |
| `-p:AbyssPlayer=true` | Builds the game's executable |
| `-p:AbyssPlayerOutput=<folder>` | Where the executable goes |
| `-p:AbyssPlayerName=<name>` | What the executable is called, the project's name unless you say |
| `-p:AbyssPlayerOptimize=size` | Builds for `size` or for `speed`, in place of what **Optimize For** says |
| `-p:InvariantGlobalization=false` | Builds with each language's culture data, or with none for `true`, in place of what **Culture Data** says |

It needs Rust, and on Windows Visual Studio's C++ tools, which NativeAOT links with.

## The engine's SDK

A game's project names the engine as an MSBuild SDK, at a version, and needs no `nuget.config`:

```xml
<Project Sdk="AbyssEngine.Sdk/0.6.0" />
```

Every editor carries its version of the SDK in the `sdk` folder beside its executable: the package `AbyssEngine.Sdk`, and the engine's native library for the editor's computer as a package of its own, `AbyssEngine.Sdk.Native.<runtime>`. As it starts, the editor copies them into a folder of your own, `%LOCALAPPDATA%\AbyssEngine\Sdk` on Windows and `~/.local/share/AbyssEngine/Sdk` on Linux, and adds that folder to your NuGet sources once, as `AbyssEngine`. So `dotnet build`, Visual Studio and any code editor find the SDK anywhere on the computer, offline. Every editor leaves its own version there, so a game is built with the version its project names, as long as that editor has run on the computer.

The engine's native library is published for Windows (`win-x64`), Linux (`linux-x64`) and macOS on Apple Silicon (`osx-arm64`), and a game's build takes the one for its own computer. Macs with Intel processors are not supported. On any other computer, the game's build compiles the engine's library from the Rust the SDK carries, once for each version.

What Cargo builds of the engine for a game goes into `%LOCALAPPDATA%\AbyssEngine\cargo\<version>`, shared by every game built with that version, which is why the first build on a computer takes minutes and the next ones do not.

A computer that has never run an editor, such as a build server, needs the SDK's packages in a folder that NuGet knows. Copy the editor's `sdk` folder there, and name it in a `nuget.config` beside the game's project:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="AbyssEngine" value="path/to/sdk" />
  </packageSources>
</configuration>
```

A build server also has no sign-in to download your packages with: give it an access token as `ABYSS_REGISTRY_TOKEN`; see [Every build puts the packages back](../packages/using.md#every-build-puts-the-packages-back).

A project made with another version of the engine is asked about as the editor opens it. Opened, its project file names the editor's version of the SDK from then on.
