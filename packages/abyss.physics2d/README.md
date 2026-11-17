# Physics 2D

2D physics for AbyssEngine games, on [Box2D](https://box2d.org) 3.1.1.

The package's C# calls Box2D's library directly. The package carries a build of the library for
each platform the engine is published for, in `native/<runtime>/`, and a game's build puts the one
for its platform beside the game. Box2D's license is in `native/LICENSE-Box2D.txt`, and it goes
into the notices beside a built game.

A Tilemap Collider 2D meets things with the outline of the Tilemap on its entity: a loop round each
region of solid tiles, each straight run of it one edge, and the top of each row of one-way tiles,
met from above alone. Which a tile is — Solid, None or One-Way — its slice says, as the Tile
Palette sets it. It needs the engine 0.1.4 or later, which works the outline out.

Particles meet its colliders: a Particle Emitter whose Collision module is in World mode, drawn
flat, on Auto or naming `abyss.physics2d`, has its particles' moves cast against them as circles,
on the layers its Collides With says. While the game is edited, the editor keeps a Box2D world of
its own in step with the scene, never stepped, so an effect meets the scene's colliders in the
Scene panel as it will as the game plays.

© Null Software LLC, 2026. MIT OR Apache-2.0; Box2D is MIT, © Erin Catto.
