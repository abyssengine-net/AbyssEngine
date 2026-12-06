# AbyssEngine.Sdk

The MSBuild SDK for games made with [Abyss Engine](https://abyssengine.net), a game engine built on [Bevy](https://bevyengine.org), with gameplay written in C#.

A game's project file names it with a version:

```xml
<Project Sdk="AbyssEngine.Sdk/0.16.0" />
```

That one line gives the game the engine's C# API, its source generators and analyzers, and the engine's native library for the machine it builds on, from `AbyssEngine.Sdk.Native.<runtime>`. Games build for Windows, macOS, Linux, the web, Android and iOS.

## Get started

You don't need to reference this package by hand. Download the Abyss Hub from [abyssengine.net/download](https://abyssengine.net/download), install an engine version, and click **New Project**. The project it makes already names the SDK.

A build server that has never run the editor gets the SDK from nuget.org, as it gets any other package. See [Building a game](https://abyssengine.net/docs/manual/getting-started/build) in the manual.

## Links

- Website: [abyssengine.net](https://abyssengine.net)
- Manual: [abyssengine.net/docs](https://abyssengine.net/docs)
- Scripting API: [abyssengine.net/docs/api](https://abyssengine.net/docs/api)
- Source code and issues: [github.com/abyssengine-net/AbyssEngine](https://github.com/abyssengine-net/AbyssEngine)

## License

MIT or Apache-2.0, at your choice.
