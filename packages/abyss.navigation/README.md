# Navigation

Navigation meshes for AbyssEngine games, on [Recast & Detour](https://github.com/recastnavigation/recastnavigation)
1.6.0.

A Nav Mesh Surface 3D bakes a level's floors into a navmesh in the editor, keeping an agent's width
from walls, with the steps and slopes it climbs. In 2D, a Nav Mesh Surface 2D bakes the painted
cells of a level's Tilemaps, its solid tiles cut out. As the game plays, agents walk the navmesh,
steering round one another and round obstacles, and a game's code asks it for paths. Links let
agents cross gaps, ledges and ladders, and areas give floors such as roads or water their own cost
to walk.

Recast & Detour are C++, so the package's C# calls the engine's own C entry points, built into the
same library as them. The package carries a build of the library for each platform the engine is
published for, in `native/<runtime>/`, and a game's build puts the one for its platform beside the
game. Recast & Detour's license is in `native/LICENSE-Recast.txt`, and it goes into the notices
beside a built game.

© Null Software LLC, 2026. MIT OR Apache-2.0; Recast & Detour is zlib, © Mikko Mononen.
