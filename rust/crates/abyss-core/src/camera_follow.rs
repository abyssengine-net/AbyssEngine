//! Camera Follow 2D: a camera that follows an entity through a level during play, kept inside the
//! Camera Bounds 2D box the entity is in, and shaken from game code.
//!
//! # Following
//!
//! A camera with a [`CameraFollow2D`] moves after its Target each frame during play ([`follow`]),
//! which it names by its bits as an entity slot does (`crate::hint::EntitySlot`), so the Inspector
//! sets it by dragging an entity onto it and a scene saves it. The target moves inside a box
//! around the view's center, its Dead Zone, without moving the camera; past it, the camera's aim
//! moves with it, and the camera follows its aim, most of the way within its Smoothing's seconds.
//! It leads by its Look Ahead in the target's last horizontal direction, and aims at the target
//! plus its Offset. Vertically it does the same where it follows ([`VerticalFollow::Follow`]);
//! where it settles on landing ([`VerticalFollow::SettleOnLanding`]) its aim moves to the target's
//! height only once the target has been vertically still a moment (landed, or walking), and
//! otherwise only past the dead zone, so a jump does not move the camera and a fall does.
//!
//! # Where it stops
//!
//! A [`CameraBounds2D`] is a box around its entity, its Size scaled by its transform: the camera
//! stays where everything it shows is inside the smallest box the target is in (a room, or an
//! arena inside one), and inside the last one while the target is in none. A box narrower or
//! lower than the camera's view holds the camera at its center on that axis. The camera's aim is
//! kept inside, so moving from one box to the next it glides there as it follows. What it shows
//! is its projection's area, or what a Pixel Perfect Camera shows
//! (`crate::pixel_camera::shown_area`).
//!
//! # Shaken
//!
//! [`shake`] moves any camera around its position by up to its strength, less as the shake fades
//! over its seconds, by the square of what remains; a stronger shake replaces a weaker one. On a
//! Pixel Perfect Camera it moves by whole art pixels. A camera with a perspective projection, a 3D
//! one, is turned instead about its own axes by up to its strength in degrees, half that about the
//! way it looks, and moved by up to a fiftieth of it in units along its own axes.
//!
//! # When
//!
//! After Bevy has propagated transforms (`TransformSystems::Propagate`), before Parallax 2D reads
//! the camera's position, a Pixel Perfect Camera places its texture and Bevy fits a directional
//! light's shadows to the camera ([`CameraFollowSystems`]);
//! after a Camera Director puts its camera at its shot (`crate::camera_shots`), so a shake moves
//! the camera from there.
//! The camera is moved as game code would move it, in its `Transform`, and where it is drawn this
//! frame (`GlobalTransform`). While the editor is not playing nothing moves, so the Scene panel
//! shows the camera where it was placed; when play starts the camera jumps to its aim. Each
//! camera's follow state is the engine's, kept beside the world ([`FollowedCameras`]) and
//! discarded when play stops.

use bevy_app::{App, PostUpdate};
use bevy_camera::visibility::VisibilitySystems;
use bevy_camera::{Camera, Projection};
use bevy_ecs::entity::EntityHashMap;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::SystemSet;
use bevy_light::SimulationLightSystems;
use bevy_math::{EulerRot, Quat, Rect, Vec2, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_time::Time;
use bevy_transform::TransformSystems;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::error::{AbyssError, AbyssResult};
use crate::game::{GameMode, GamePlay};
use crate::hint::{EntitySlot, Tooltip};

#[cfg(test)]
mod tests;

/// How fast the target may go up or down, in units a second, and still stand still that way.
const STILL_SPEED: f32 = 0.5;

/// How long the target stands still up and down before the camera settles on it, in seconds.
const STILL_SECONDS: f32 = 0.1;

/// How fast the target goes across, in units a second, before the camera leads it.
const MOVING_SPEED: f32 = 0.1;

/// How long the lead takes to turn round, in seconds: most of the way in three times this.
const LEAD_SECONDS: f32 = 0.2;

/// How far a 3D camera's shake moves it, in units, for each degree it turns it.
const SHAKE_UNITS_A_DEGREE: f32 = 0.02;

/// A camera following an entity through a level while the game plays; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct CameraFollow2D {
    /// The entity it follows, by its bits; 0 for none.
    #[reflect(@EntitySlot)]
    #[reflect(@Tooltip("The entity the camera follows: drag it here from the Hierarchy."))]
    pub target: u64,
    /// The box about the middle of the view the target moves in without moving the camera, in
    /// units.
    #[reflect(@Tooltip("A box about the middle of the view, in units across and up, the target moves in without moving the camera. 0 keeps the camera on it."))]
    pub dead_zone: Vec2,
    /// How long the camera takes to catch up, in seconds; 0 for at once.
    #[reflect(@Tooltip("How long the camera takes to catch up, in seconds: most of the way there in that time. 0 is at once."))]
    pub smoothing: f32,
    /// How far ahead the camera looks the way the target last went across, in units.
    #[reflect(@Tooltip("How far the camera leads the way the target last went across, in units."))]
    pub look_ahead: f32,
    /// Where the camera aims from the target, in units.
    #[reflect(@Tooltip("Where the camera aims from the target, in units: up to show more above it."))]
    pub offset: Vec2,
    /// How it follows up and down.
    #[reflect(@Tooltip("How the camera follows up and down: Settle On Landing moves it to a new height as the target lands, so jumps leave it still; Follow moves it as across."))]
    pub vertical: VerticalFollow,
}

impl Default for CameraFollow2D {
    /// Following nothing yet, with a dead zone two units across and three up, catching up in a
    /// fifth of a second, leading nowhere, and settling on landing.
    fn default() -> Self {
        Self {
            target: 0,
            dead_zone: Vec2::new(2.0, 3.0),
            smoothing: 0.2,
            look_ahead: 0.0,
            offset: Vec2::ZERO,
            vertical: VerticalFollow::SettleOnLanding,
        }
    }
}

/// How a [`CameraFollow2D`] follows up and down.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, PartialEq)]
pub enum VerticalFollow {
    /// To a new height as the target stands still up and down, and past the dead zone otherwise.
    #[default]
    SettleOnLanding,
    /// Past the dead zone, as across.
    Follow,
}

/// A box about its entity a following camera stays inside while what it follows is in it; see the
/// module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct CameraBounds2D {
    /// How big it is, across and up, in units, before its entity's scale.
    #[reflect(@Tooltip("How big the box is, in units across and up: a following camera shows nothing outside it while what it follows is inside. One the size of the view holds the camera still, as for a boss's arena."))]
    pub size: Vec2,
}

impl Default for CameraBounds2D {
    /// Twenty units across and twelve up: a room a 2D camera's default view fits.
    fn default() -> Self {
        Self { size: Vec2::new(20.0, 12.0) }
    }
}

/// Where following cameras are moved; see the module's notes.
#[derive(SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct CameraFollowSystems;

/// What each following or shaken camera has done, kept from frame to frame while the game plays.
#[derive(Resource, Default)]
pub struct FollowedCameras {
    following: EntityHashMap<Following>,
    shaking: EntityHashMap<Shaking>,
}

impl FollowedCameras {
    /// Where `camera` aims now, before any shake; none for one not following.
    pub fn aim_of(&self, camera: Entity) -> Option<Vec2> {
        self.following.get(&camera).map(|following| following.goal)
    }
}

/// One camera following.
#[derive(Clone, Copy, Debug)]
struct Following {
    /// Where it aims: moved as the target leaves the dead zone, kept in its bounds.
    goal: Vec2,
    /// Where it is, catching up with its aim.
    at: Vec2,
    /// How far it leads across now.
    lead: f32,
    /// Where the target was the frame before.
    last: Vec2,
    /// How long the target has stood still up and down, in seconds.
    still: f32,
    /// The bounds it keeps to.
    bounds: Option<Entity>,
}

/// One camera shaking.
#[derive(Clone, Copy, Debug, Default)]
struct Shaking {
    /// How far it moves at most as it starts, in units; a 3D camera's, how far it turns, in
    /// degrees.
    strength: f32,
    /// How long it lasts, in seconds.
    seconds: f32,
    /// How long it has gone on, in seconds.
    gone: f32,
    /// How far it moved the camera last in the world, which is taken away again first.
    offset: Vec3,
    /// How far it turned the camera last, about the camera's own axes, which is taken away again
    /// first.
    turn: Quat,
}

impl Shaking {
    /// How far it moves the camera at most now.
    fn reach(&self) -> f32 {
        let left = (1.0 - self.gone / self.seconds).max(0.0);
        self.strength * left * left
    }
}

/// Registers the components.
pub(crate) fn install(app: &mut App) {
    app.register_type::<CameraFollow2D>()
        .register_type::<CameraBounds2D>()
        .register_type::<VerticalFollow>();
}

/// Moves following and shaken cameras each frame; see [`CameraFollowSystems`].
pub(crate) fn install_rendering(app: &mut App) {
    app.init_resource::<FollowedCameras>();
    app.configure_sets(
        PostUpdate,
        CameraFollowSystems
            .after(TransformSystems::Propagate)
            .before(crate::parallax::ParallaxShift)
            .before(VisibilitySystems::UpdateFrusta)
            .before(SimulationLightSystems::UpdateDirectionalLightCascades),
    );
    app.add_systems(PostUpdate, follow.in_set(CameraFollowSystems));
}

/// Shakes `camera` as far as `strength` units at most, or a 3D one by as many degrees, fading over
/// `seconds`; a stronger shake than the one going on takes over from it, and a weaker one does
/// nothing. See the module's notes.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::InvalidCameraEffect`] for one that is no camera, or a strength or a number of
/// seconds that is not a number or not more than none.
pub fn shake(world: &mut World, camera: Entity, strength: f32, seconds: f32) -> AbyssResult<()> {
    let found =
        world.get_entity(camera).map_err(|_| AbyssError::EntityNotFound(camera.to_bits()))?;
    if !found.contains::<Camera>() {
        return Err(AbyssError::InvalidCameraEffect(format!(
            "entity {} is no camera, so it cannot be shaken",
            camera.to_bits()
        )));
    }
    if !(strength.is_finite() && strength >= 0.0) {
        return Err(AbyssError::InvalidCameraEffect(format!(
            "a shake of {strength} units is not one; it is a distance of none or more"
        )));
    }
    if !(seconds.is_finite() && seconds > 0.0) {
        return Err(AbyssError::InvalidCameraEffect(format!(
            "a shake of {seconds} seconds is not one; it lasts more than none"
        )));
    }

    let mut cameras = world.get_resource_or_init::<FollowedCameras>();
    let shaking = cameras.shaking.entry(camera).or_default();
    if strength >= shaking.reach() {
        *shaking = Shaking { strength, seconds, gone: 0.0, ..*shaking };
    }
    Ok(())
}

/// The box a [`CameraBounds2D`] on an entity drawn as `global` holds, in the world.
pub fn bounds_rect(bounds: &CameraBounds2D, global: &GlobalTransform) -> Rect {
    let (scale, _, at) = global.to_scale_rotation_translation();
    let half = (bounds.size * scale.truncate().abs()).max(Vec2::ZERO) / 2.0;
    Rect::from_center_half_size(at.truncate(), half)
}

/// Where a camera seeing `view` about it is put, nearest `aim`, for everything it sees to be inside
/// `bounds`; in the middle of `bounds` any way it is narrower than what is seen.
pub fn kept_in(aim: Vec2, view: Rect, bounds: Rect) -> Vec2 {
    let keep = |aim: f32, view_min: f32, view_max: f32, min: f32, max: f32| {
        let (low, high) = (min - view_min, max - view_max);
        if low > high { (low + high) / 2.0 } else { aim.clamp(low, high) }
    };
    Vec2::new(
        keep(aim.x, view.min.x, view.max.x, bounds.min.x, bounds.max.x),
        keep(aim.y, view.min.y, view.max.y, bounds.min.y, bounds.max.y),
    )
}

/// What `camera` shows about where it is, in units: what a Pixel Perfect Camera shows, or its
/// orthographic projection's area; none for one that projects otherwise.
fn view_of(world: &World, camera: Entity) -> Option<Rect> {
    if let Some([left, bottom, right, top]) = crate::pixel_camera::shown_area(world, camera) {
        return Some(Rect::new(left, bottom, right, top));
    }
    match world.get::<Projection>(camera)? {
        Projection::Orthographic(orthographic) => Some(orthographic.area),
        _ => None,
    }
}

/// The smallest [`CameraBounds2D`] box `point` is in, or `kept` while it is in none and still is
/// one.
fn bounds_at(world: &mut World, point: Vec2, kept: Option<Entity>) -> Option<(Entity, Rect)> {
    let mut boxes = world.query::<(Entity, &CameraBounds2D, &GlobalTransform)>();
    let mut found: Option<(Entity, Rect)> = None;
    let mut still: Option<(Entity, Rect)> = None;
    for (entity, bounds, global) in boxes.iter(world) {
        let rect = bounds_rect(bounds, global);
        if Some(entity) == kept {
            still = Some((entity, rect));
        }
        if rect.contains(point) && found.is_none_or(|(_, best)| area(rect) < area(best)) {
            found = Some((entity, rect));
        }
    }
    found.or(still)
}

fn area(rect: Rect) -> f32 {
    rect.width() * rect.height()
}

/// How much of the way to its aim something catching up in `seconds` goes in `dt`: most of it in
/// that time, all of it at once for none.
pub(crate) fn caught_up(dt: f32, seconds: f32) -> f32 {
    if seconds > 0.0 && seconds.is_finite() { 1.0 - (-3.0 * dt / seconds).exp() } else { 1.0 }
}

/// How far a shake moves the camera at `gone` seconds into it, no further than `reach`: smooth, and
/// differently across and up.
fn wobble(gone: f32, reach: f32) -> Vec2 {
    let across = 0.6 * (gone * 41.3).sin() + 0.4 * (gone * 23.7 + 1.3).sin();
    let up = 0.6 * (gone * 37.1 + 2.1).sin() + 0.4 * (gone * 29.3 + 0.7).sin();
    Vec2::new(across, up).clamp_length_max(1.0) * reach
}

/// How a 3D camera trembles at `gone` seconds into a shake, each way from -1 to 1: smooth, and
/// differently about each axis; `phase` seconds on, another way.
fn tremble(gone: f32, phase: f32) -> Vec3 {
    let at = gone + phase;
    let x = 0.6 * (at * 41.3).sin() + 0.4 * (at * 23.7 + 1.3).sin();
    let y = 0.6 * (at * 37.1 + 2.1).sin() + 0.4 * (at * 29.3 + 0.7).sin();
    let z = 0.6 * (at * 31.9 + 4.2).sin() + 0.4 * (at * 19.1 + 2.9).sin();
    Vec3::new(x, y, z).clamp_length_max(1.0)
}

/// Moves each following camera after its target and each shaken one about where it is, while the
/// game plays; forgets them all while it does not. See the module's notes.
pub fn follow(world: &mut World) {
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    if mode != GameMode::Playing {
        if mode == GameMode::Editing
            && let Some(mut cameras) = world.get_resource_mut::<FollowedCameras>()
        {
            cameras.following.clear();
            cameras.shaking.clear();
        }
        return;
    }

    let dt = world.get_resource::<Time>().map_or(0.0, Time::delta_secs);
    let mut cameras = std::mem::take(&mut *world.get_resource_or_init::<FollowedCameras>());

    let followers: Vec<(Entity, CameraFollow2D)> = world
        .query_filtered::<(Entity, &CameraFollow2D), With<Camera>>()
        .iter(world)
        .map(|(entity, follow)| (entity, *follow))
        .collect();
    cameras.following.retain(|camera, _| followers.iter().any(|(entity, _)| entity == camera));
    cameras.shaking.retain(|camera, _| world.get::<Camera>(*camera).is_some());

    let mut moved: Vec<Entity> = Vec::new();
    for (camera, settings) in followers {
        let target = Entity::try_from_bits(settings.target)
            .and_then(|target| world.get::<GlobalTransform>(target))
            .map(|global| global.translation().truncate());
        let Some(point) = target else {
            continue;
        };
        let view = view_of(world, camera);

        let aim_now = point + settings.offset;
        let fresh = !cameras.following.contains_key(&camera);
        let mut following = cameras.following.get(&camera).copied().unwrap_or(Following {
            goal: aim_now,
            at: aim_now,
            lead: 0.0,
            last: point,
            still: 0.0,
            bounds: None,
        });

        let velocity = if dt > 0.0 { (point - following.last) / dt } else { Vec2::ZERO };
        following.last = point;

        let lead = if velocity.x.abs() > MOVING_SPEED {
            velocity.x.signum() * settings.look_ahead
        } else {
            following.lead.clamp(-settings.look_ahead.abs(), settings.look_ahead.abs())
        };
        following.lead += (lead - following.lead) * caught_up(dt, LEAD_SECONDS * 3.0);
        let aim = aim_now + Vec2::new(following.lead, 0.0);

        let half = settings.dead_zone.max(Vec2::ZERO) / 2.0;
        let past = |aim: f32, goal: f32, half: f32| {
            if aim > goal + half {
                aim - half
            } else if aim < goal - half {
                aim + half
            } else {
                goal
            }
        };
        following.goal.x = past(aim.x, following.goal.x, half.x);
        following.goal.y = match settings.vertical {
            VerticalFollow::Follow => past(aim.y, following.goal.y, half.y),
            VerticalFollow::SettleOnLanding => {
                following.still =
                    if velocity.y.abs() < STILL_SPEED { following.still + dt } else { 0.0 };
                if following.still >= STILL_SECONDS {
                    aim.y
                } else {
                    past(aim.y, following.goal.y, half.y)
                }
            }
        };

        let kept = bounds_at(world, point, following.bounds);
        following.bounds = kept.map(|(entity, _)| entity);
        if let (Some((_, rect)), Some(view)) = (kept, view) {
            following.goal = kept_in(following.goal, view, rect);
        }

        let toward = if fresh { 1.0 } else { caught_up(dt, settings.smoothing) };
        following.at += (following.goal - following.at) * toward;
        if fresh {
            following.at = following.goal;
        }

        cameras.following.insert(camera, following);
        place(world, camera, following.at);
        moved.push(camera);
    }

    // Shaken about where each is now: where it follows or its director put it, or where it was
    // less the last shake.
    let shaken: Vec<Entity> = cameras.shaking.keys().copied().collect();
    for camera in shaken {
        let Some(mut shaking) = cameras.shaking.get(&camera).copied() else {
            continue;
        };
        let Some(global) = world.get::<GlobalTransform>(camera).copied() else {
            continue;
        };
        let placed = moved.contains(&camera)
            || world
                .get_resource::<crate::camera_shots::DirectedCameras>()
                .is_some_and(|directed| directed.placed(camera));
        let (_, turn, at) = global.to_scale_rotation_translation();
        let (base_at, base_turn) =
            if placed { (at, turn) } else { (at - shaking.offset, turn * shaking.turn.inverse()) };

        shaking.gone += dt;
        let reach = shaking.reach();
        if matches!(world.get::<Projection>(camera), Some(Projection::Perspective(_))) {
            let angles = tremble(shaking.gone, 0.0) * reach;
            shaking.turn = Quat::from_euler(
                EulerRot::YXZ,
                angles.x.to_radians(),
                angles.y.to_radians(),
                (angles.z / 2.0).to_radians(),
            );
            shaking.offset =
                base_turn * (tremble(shaking.gone, 5.0) * reach * SHAKE_UNITS_A_DEGREE);
            crate::camera_shots::place(
                world,
                camera,
                base_at + shaking.offset,
                base_turn * shaking.turn,
            );
        } else {
            let mut offset = wobble(shaking.gone, reach);
            if let Some(per_unit) = world
                .get::<crate::pixel_camera::PixelPerfectCamera>(camera)
                .map(|pixel| pixel.pixels_per_unit)
                .filter(|per_unit| per_unit.is_finite() && *per_unit > 0.0)
            {
                offset = (offset * per_unit).round() / per_unit;
            }
            place(world, camera, base_at.truncate() + offset);
            shaking.offset = offset.extend(0.0);
            shaking.turn = Quat::IDENTITY;
        }

        if shaking.gone >= shaking.seconds {
            cameras.shaking.remove(&camera);
        } else {
            cameras.shaking.insert(camera, shaking);
        }
    }

    *world.resource_mut::<FollowedCameras>() = cameras;
}

/// Puts `camera` at `at` across and up in the world, as far from the screen as it was: in what it
/// says, under whatever it is under, and where it is drawn, with everything under it.
fn place(world: &mut World, camera: Entity, at: Vec2) {
    let Some(global) = world.get::<GlobalTransform>(camera).copied() else {
        return;
    };
    let world_at = at.extend(global.translation().z);
    let parent = world
        .get::<ChildOf>(camera)
        .and_then(|child_of| world.get::<GlobalTransform>(child_of.parent()))
        .copied();
    let local: Vec3 =
        parent.map_or(world_at, |parent| parent.affine().inverse().transform_point3(world_at));

    let mut affine = global.affine();
    affine.translation = world_at.into();
    let mut entity = world.entity_mut(camera);
    if let Some(mut transform) = entity.get_mut::<Transform>()
        && transform.translation != local
    {
        transform.translation = local;
    }
    if let Some(mut drawn) = entity.get_mut::<GlobalTransform>() {
        *drawn = GlobalTransform::from(affine);
    }
    crate::camera_shots::carry_down(world, camera, crate::camera_shots::Carry::Moved);
}
