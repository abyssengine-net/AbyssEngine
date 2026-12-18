# Roadmap

What comes next for AbyssEngine. These are plans, not promises: the order may change, and so may
the plans. What the engine does today is in [the manual](https://abyssengine.net/docs).

## Near future

### The editor

- **Polish and bug fixes**: smoothing the editor's rough edges and fixing the bugs you report.

### Packages

New packages, installed from the Package Manager like Physics 2D, Purchases and Analytics:

- **Modding**: basic support for games that load mods their players make
- **Steamworks**: the Steam API

### Platforms and builds

- **VR**: builds for SteamVR, and possibly other headsets through OpenXR.
- **Cloud Build**: building a game on abyssengine.net's machines. Next:
  - a shared web build that plays in the browser from its link, where a shared build is downloaded
    today
  - builds started automatically from a linked GitLab repository, as they are from GitHub

### Graphics

- **Experimental ray tracing**: an optional package over Solari, Bevy's ray-traced lighting. It
  needs a GPU with ray-tracing hardware.

## Far future

- **Consoles**: builds for PlayStation 5, Xbox and Nintendo Switch. Their SDKs are under
  non-disclosure agreements, and using them needs the platform holders' approval, so console
  support will be a private extension, not open source.
- **Reloading Rust while the editor runs**: a change to a game's Rust code loaded in place, keeping
  the editor's state, where today the editor restarts to load it.
- **A deeper Profiler**: more of where a frame's time goes than the Profiler shows today.
- **GPU particles**, edited as a node graph, beside the Particle Emitter, which runs on the CPU.
- **Threads in web builds**: a web game runs on one thread today.
- **Custom render passes from C#**, for post-processing effects such as outlines and color grading.

Something you need that is not here? Open an issue to discuss it, as
[CONTRIBUTING.md](CONTRIBUTING.md) describes.
