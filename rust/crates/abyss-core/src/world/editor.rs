//! The editor's Scene panel tools: picking, outlines, markers, bones, the grid and drawings.

use super::*;

impl AbyssWorld {
    /// How many of the game's sprites none of its cameras draws; see [`crate::sprite::unseen`].
    /// Zero without rendering.
    pub fn unseen_sprites(&mut self) -> u32 {
        if self.render_entities.is_none() {
            return 0;
        }

        self.try_bevy_world_mut().map(crate::sprite::unseen).unwrap_or(0)
    }

    /// The entities whose drawn meshes and sprites a ray passes through, topmost first; see
    /// [`crate::pick::cast_ray`]. None in a world with nothing drawn.
    pub fn cast_ray(&mut self, origin: [f32; 3], direction: [f32; 3]) -> Vec<crate::pick::RayHit> {
        self.try_bevy_world_mut()
            .map(|world| {
                crate::pick::cast_ray(
                    world,
                    bevy_math::Vec3::from(origin),
                    bevy_math::Vec3::from(direction),
                )
            })
            .unwrap_or_default()
    }

    /// Has the Scene panel drawn as `draw` says, and says how it is drawn: shaded where the GPU
    /// draws no lines, and in a world with no renderer; see [`crate::scene_draw::set_scene_draw`].
    #[cfg(feature = "editor")]
    pub fn set_scene_draw(
        &mut self,
        draw: crate::scene_draw::SceneDraw,
    ) -> crate::scene_draw::SceneDraw {
        self.try_bevy_world_mut()
            .map(|world| crate::scene_draw::set_scene_draw(world, draw))
            .unwrap_or_default()
    }

    /// Has the Scene panel's grid drawn, or not, upright on the XY plane for its 2D view or on the
    /// ground; see [`crate::scene_grid::set_scene_grid`]. Nothing in a world with no renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_grid(&mut self, shown: bool, upright: bool) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_grid::set_scene_grid(world, shown, upright);
        }
    }

    /// Draws `triangles` in `fill` and `lines` in `line_color` in the Scene panel under `name`,
    /// replacing what was drawn under it; see [`crate::scene_drawing`]. Nothing in a world with no
    /// renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_drawing(
        &mut self,
        name: &str,
        triangles: &[[f32; 3]],
        fill: [f32; 4],
        lines: &[[f32; 3]],
        line_color: [f32; 4],
    ) {
        if let Ok(world) = self.try_bevy_world_mut() {
            let corners = |at: &[[f32; 3]]| {
                at.iter().copied().map(bevy_math::Vec3::from_array).collect::<Vec<_>>()
            };
            crate::scene_drawing::set_scene_drawing(
                world,
                name,
                &corners(triangles),
                fill,
                &corners(lines),
                line_color,
            );
        }
    }

    /// Draws `triangles` in `fill` and `lines` in `line_color` flat in the Scene panel, on the
    /// XY plane at `depth`, over what a scene draws in 2D, under `name`, replacing what was drawn
    /// under it; see [`crate::scene_drawing::set_scene_drawing_2d`]. Nothing in a world with no
    /// renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_drawing_2d(
        &mut self,
        name: &str,
        triangles: &[[f32; 2]],
        fill: [f32; 4],
        lines: &[[f32; 2]],
        line_color: [f32; 4],
        depth: f32,
    ) {
        if let Ok(world) = self.try_bevy_world_mut() {
            let corners = |at: &[[f32; 2]]| {
                at.iter().copied().map(bevy_math::Vec2::from_array).collect::<Vec<_>>()
            };
            crate::scene_drawing::set_scene_drawing_2d(
                world,
                name,
                &corners(triangles),
                fill,
                &corners(lines),
                line_color,
                depth,
            );
        }
    }

    /// Takes away what was drawn in the Scene panel under `name`; see [`crate::scene_drawing`].
    #[cfg(feature = "editor")]
    pub fn forget_scene_drawing(&mut self, name: &str) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_drawing::forget_scene_drawing(world, name);
        }
    }

    /// Has the Scene panel lit by the scene's own lights, 2D lights included, or by the editor's,
    /// its art drawn as it is; see [`crate::scene_lighting`]. Nothing in a world with no renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_lighting(&mut self, shown: bool) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_lighting::set_scene_lighting(world, shown);
        }
    }

    /// Has the Scene panel draw the sky the game's camera draws, or its clear color; see
    /// [`crate::scene_sky`]. Nothing in a world with no renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_sky(&mut self, shown: bool) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_sky::set_scene_sky(world, shown);
        }
    }

    /// The entities seen in the rectangle from `from` to `to` of the view `lens` sees, each once;
    /// see [`crate::seen::seen_in`]. None in a world with no meshes.
    #[cfg(feature = "editor")]
    pub fn seen_in(&mut self, lens: &crate::gizmo::Lens, from: [f32; 2], to: [f32; 2]) -> Vec<u64> {
        self.try_bevy_world_mut()
            .map(|world| {
                crate::seen::seen_in(
                    world,
                    lens,
                    bevy_math::Vec2::from(from),
                    bevy_math::Vec2::from(to),
                )
            })
            .unwrap_or_default()
    }

    /// Every light and camera the editor's Scene panel marks; see
    /// [`crate::gizmo::scene_markers`]. None in a world with none.
    #[cfg(feature = "editor")]
    pub fn scene_markers(&mut self) -> Vec<crate::gizmo::SceneMarker> {
        self.try_bevy_world_mut().map(crate::gizmo::scene_markers).unwrap_or_default()
    }

    /// Every joint of every skin the editor's Scene panel draws the bones of; see
    /// [`crate::gizmo::scene_bones`]. None in a world with none.
    #[cfg(feature = "editor")]
    pub fn scene_bones(&mut self) -> Vec<crate::gizmo::SceneBone> {
        self.try_bevy_world_mut().map(crate::gizmo::scene_bones).unwrap_or_default()
    }

    /// The outline of what `picked` draws, and of what is under it, seen through `lens`; see
    /// [`crate::gizmo::outline`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`Self::try_bevy_world`] says where the world cannot be reached.
    #[cfg(feature = "editor")]
    pub fn outline(
        &self,
        picked: &[u64],
        lens: &crate::gizmo::Lens,
    ) -> AbyssResult<Vec<crate::gizmo::OutlineEdge>> {
        let ids = picked.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;

        Ok(crate::gizmo::outline(self.try_bevy_world()?, &ids, lens))
    }

    /// Each of `picked` that the editor's handles can move, as they move it; see
    /// [`crate::handle::placements`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`Self::try_bevy_world`] says where the world cannot be reached.
    pub fn placements(&self, picked: &[u64]) -> AbyssResult<Vec<crate::handle::Placement>> {
        let ids = picked.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;

        Ok(crate::handle::placements(self.try_bevy_world()?, &ids))
    }

    /// Gives each entity its transform, and works out at once where it and what is under it are;
    /// see [`crate::handle::place`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, what
    /// [`crate::handle::place`] refuses, and what [`Self::try_bevy_world_mut`] says where the world
    /// cannot be reached. Nothing is written then.
    pub fn place(&mut self, moves: &[crate::handle::Placed]) -> AbyssResult<()> {
        let moves = moves
            .iter()
            .map(|placed| {
                Entity::try_from_bits(placed.entity)
                    .map(|entity| (entity, placed.transform()))
                    .ok_or(AbyssError::MalformedEntityId(placed.entity))
            })
            .collect::<AbyssResult<Vec<_>>>()?;

        crate::handle::place(self.try_bevy_world_mut()?, &moves)
    }

    /// The lines a game's gizmos last drew, for the editor to draw; see
    /// [`crate::game_gizmos::segments`].
    ///
    /// # Errors
    ///
    /// What [`Self::try_bevy_world`] says where the world cannot be reached.
    pub fn game_gizmos(&self) -> AbyssResult<Vec<crate::game_gizmos::GizmoSegment>> {
        Ok(crate::game_gizmos::segments(self.try_bevy_world()?))
    }

    /// Says what the editor has picked, for a game's systems to read, and gives back those of them
    /// in the world, each once; see [`crate::game_gizmos::select`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`Self::try_bevy_world_mut`] says where the world cannot be reached. Nothing is said then.
    pub fn select(&mut self, picked: &[u64]) -> AbyssResult<Vec<u64>> {
        let ids = picked.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<_>>>()?;

        let kept = crate::game_gizmos::select(self.try_bevy_world_mut()?, &ids);
        Ok(kept.into_iter().map(Entity::to_bits).collect())
    }
}
