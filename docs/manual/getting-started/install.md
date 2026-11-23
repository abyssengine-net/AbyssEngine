# Install the Hub

Abyss Hub installs engine versions, creates and opens your projects, and signs your computer in to abyssengine.net.

## What the Hub does

The Hub's sidebar has two pages:

- **Projects** lists your games, most recently opened first, with the engine version of each. **Open** starts that version's editor. **New Project** creates a game from a template. See [Your first project](first-project.md).
- **Installs** lists the editors on your computer and the versions you can download. Each engine version is a separate editor, so you can keep several side by side.

The Hub opens each project in the editor version its C# project file names, such as `<Project Sdk="AbyssEngine.Sdk/0.7.0" />`.

## Download and install the Hub

1. Open [abyssengine.net/download](https://abyssengine.net/download).
2. Download the installer for your platform and run it.
3. Start **Abyss Hub**.

The Hub runs on 64-bit Windows 10 and later, on Macs with Apple silicon, and on 64-bit (x64) Linux. The Windows installer isn't code-signed yet, so Windows may warn that it comes from an unknown publisher.

### Updates

The Hub updates itself in the background, and shows **Restart to update** above your account when a new version is ready. If your Hub is too old for the website, a banner offers **Update Now**. On a Mac, **Abyss Hub ▸ Check for Updates…** checks right away.

## Install an engine version

1. Click **Installs** in the sidebar.
2. Under **FROM ABYSSENGINE.NET**, pick a channel, such as **Stable**, or **All** for every version.
3. Click **Install** beside the version you want.

The editor appears under **ON THIS COMPUTER** once it's installed. You don't need to be signed in.

If a project needs a version you don't have, its row shows **Install and Open**, which installs the editor and opens the project.

To add an editor you built or unpacked yourself, click **Locate…** and choose its executable. The trash button removes an editor the Hub installed. For an editor you located, it only removes it from the list.

## The tools games are built with

The editor compiles your game, so your computer needs some developer tools. The Hub checks for them when you install an editor and each time you open a project.

| Tool | Used for | Platform |
| --- | --- | --- |
| .NET SDK 10 | Building your C#. The editor needs it to open a project. | All |
| Rust | Building the game's executable, and any Rust in your game or its packages | All |
| Visual Studio C++ Build Tools (version 17, Visual Studio 2022) | Linking the executable | Windows |
| Xcode Command Line Tools | Linking the executable | macOS |
| `pkg-config`, `clang`, and the ALSA, udev, X11, xkbcommon and zlib development packages | Building for Linux | Linux |

If a tool is missing or too old, the Hub shows a sheet such as **Abyss Engine 0.7.0 needs**, with the tools you have ticked:

| Button | Description |
| --- | --- |
| **Install** or **Update** | Runs the tool's own installer, such as `dotnet-install` or `rustup`. The Visual Studio Build Tools installer asks for administrator rights. |
| **Copy** | On Linux, copies the `sudo apt install` command for the missing libraries, for you to run in a terminal. |
| **Install All** | Installs everything missing, in order. |
| **Check Again** | Checks again after you install something yourself. |
| **Open Anyway** | Opens the editor without the missing tools. The editor says what a build lacks when you build. |

Once everything is installed, the project opens.

The editor installs the tools for web and Android builds itself, the first time you build for each. You don't need Android Studio. See [Build for the web](build.md#build-for-the-web) and [Build for Android](build.md#build-for-android).

## Sign in

1. Click **Sign in** at the bottom of the Hub's sidebar. Your browser opens abyssengine.net.
2. Sign in on the website if you need to, and allow the Hub. While it waits, the sidebar shows **Signing in… (cancel)**.
3. The sidebar shows your account. Its menu has **My Assets**, **Access Tokens** and **Sign Out**.

You sign in once per computer. The Hub and every editor share the sign-in, so signing in or out in one does it in all of them. In the editor, it's **Sign In** at the right end of the menu bar.

The sign-in is an access token named after your computer, kept in your system's secret store. It lasts a year, and you can revoke it on the website's **Access tokens** page.

You need to sign in for templates and packages from the website, and for your My Assets. Installing editors, the built-in templates and the engine's own packages work without it.

## Where the Hub keeps things

The Hub keeps everything in `%LOCALAPPDATA%\AbyssEngine` on Windows and `~/.local/share/AbyssEngine` on Linux, so it needs no administrator rights.

| Path | Contents |
| --- | --- |
| `hub.json` | Your listed projects, editors located elsewhere, and where you last created a game |
| `Editors\<version>` | Each editor the Hub installed |
| `Templates` | Templates downloaded from the website |
| `Logs` | The output of each tool's installer |

## Notes

- On Linux, the editor needs glibc 2.38 or later, as in Ubuntu 24.04, Debian 13, Fedora 39 and newer.
- Editors before 0.1.5 don't list `clang` and zlib's development headers. Install them yourself for those versions.

## See also

- [Your first project](first-project.md)
- [The editor's windows](editor.md)
- [Build and run your game](build.md)
