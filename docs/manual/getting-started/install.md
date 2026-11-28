# Install the Hub

Abyss Hub installs engine versions, creates and opens your projects, and signs your computer in to abyssengine.net. Each engine version is a separate editor, so you can keep several side by side.

## Download and install the Hub

1. Open [abyssengine.net/download](https://abyssengine.net/download).
2. Download the installer for your platform and run it.
3. Start **Abyss Hub**.

The Hub runs on 64-bit Windows 10 and later, on Macs with Apple silicon, and on 64-bit (x64) Linux. On Linux, the editor needs glibc 2.34 or later, as in Ubuntu 22.04, Debian 12 and RHEL 9. The Windows installer isn't code-signed, so Windows may warn that it comes from an unknown publisher.

## Install an engine version

1. Click **Installs** in the sidebar.
2. Under **FROM ABYSSENGINE.NET**, pick a channel, such as **Stable**, or **All** for every version.
3. Click **Install** beside the version you want.

Several versions can download at once, and **Cancel** stops one. While any downloads, **Projects** shows a **Downloads** button beside **Add**, with each download's progress and a button to cancel it.

If a project needs a version you don't have, its row shows **Install and Open**. To add an editor you built or unpacked yourself, click **Locate…** and choose its executable.

## The tools games are built with

The editor compiles your game, so your computer needs some developer tools. The Hub checks for them when you install an editor and each time you open a project.

| Tool | Used for | Platform |
| --- | --- | --- |
| .NET SDK 10 | Building your C#. The editor needs it to open a project. | All |
| Rust | Building the game's executable, and any Rust in your game or its packages. Each editor uses the Rust release it was built with, which rustup downloads the first time a game builds. | All |
| Visual Studio C++ Build Tools (version 17, Visual Studio 2022) | Linking the executable | Windows |
| Xcode Command Line Tools | Linking the executable | macOS |
| `pkg-config`, `clang`, and the ALSA, udev, X11, xkbcommon and zlib development packages | Building for Linux | Linux |

If a tool is missing or too old, the Hub lists it. **Install All** installs everything missing. On Linux, **Copy** copies the install command for your package manager, apt, dnf, pacman or zypper, for you to run. **Open Anyway** opens the editor without the tools.

The editor installs the tools for web and Android builds itself, the first time you build for each. See [Build for the web](build.md#build-for-the-web) and [Build for Android](build.md#build-for-android).

## Sign in

1. Click **Sign in** at the bottom of the Hub's sidebar. Your browser opens abyssengine.net.
2. Sign in on the website if you need to, and allow the Hub.

The Hub and every editor share the sign-in. It lasts a year, and you can revoke it on the website's **Access tokens** page. To have the website ask for a code from an authenticator app on your phone after your password, turn on **Two-step sign-in** on your Profile there. You need it for templates and packages from the website, and for your My Assets. Installing editors, the built-in templates and the engine's own packages work without it.

## Where the Hub keeps things

The Hub keeps everything in `%LOCALAPPDATA%\AbyssEngine` on Windows and `~/.local/share/AbyssEngine` on Linux, so it needs no administrator rights. Its editors are in `Editors\<version>`, downloaded templates in `Templates`, and the output of each tool's installer in `Logs`.

## See also

- [Your first project](first-project.md)
- [The editor's windows](editor.md)
- [Build and run your game](build.md)
