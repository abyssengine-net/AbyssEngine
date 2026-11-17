# Physics 3D

3D physics for AbyssEngine games, on [Jolt Physics](https://github.com/jrouwe/JoltPhysics) 5.6.0.

Jolt is C++, so the package's C# calls the engine's own C entry points, built into the same library
as Jolt. The package carries a build of the library for each platform the engine is published for,
in `native/<runtime>/`, and a game's build puts the one for its platform beside the game. Jolt is
built cross-platform deterministic: the same steps give the same bodies on every platform. Jolt's
license is in `native/LICENSE-Jolt.txt`, and it goes into the notices beside a built game.

Particles meet its colliders: a Particle Emitter whose Collision module is in World mode, drawn in
3D, on Auto or naming `abyss.physics3d`, has its particles' moves cast against them as balls, on
the layers its Collides With says; a mesh's triangles are met from their front, as bodies meet
them. While the game is edited, the editor keeps a Jolt world of its own in step with the scene,
never stepped, so an effect meets the scene's colliders in the Scene panel as it will as the game
plays.

© Null Software LLC, 2026. MIT OR Apache-2.0; Jolt Physics is MIT, © Jorrit Rouwe.
