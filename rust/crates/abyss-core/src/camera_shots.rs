//! Camera shots: where a 3D game's camera is, said by components on entities of their own, as a
//! first-person view, a fixed camera turning after the player, or a view the mouse turns.
//!
//! # Shots and directors
//!
//! A [`CameraShot`] is a place a camera can be: an entity whose pose is the view, with a field of
//! view and a priority. A camera with a [`CameraDirector`] shows the live shot each frame during
//! play: the active shot of the highest Priority, and of those, the one made active last (an
//! inactive entity is Bevy's `Disabled`, which no query sees). Making a shot of a higher priority
//! active (or the live one inactive) cuts or blends the camera to another; blending,
//! the camera moves from the shot it showed, which keeps moving, to the new one over the new
//! shot's Blend In seconds, along its Blend Curve. A blend cut short by another starts from where
//! the camera was. A director with no shot to show leaves its camera where it is.
//!
//! What makes a shot's pose is on the shot's entity:
//!
//! - [`FirstPerson`] puts it at its Target's eyes: the target's position and its Eye Offset, turned
//!   as the target is turned.
//! - [`LookControl`] turns it by its Yaw and Pitch, which the player changes with its Look Action:
//!   the mouse's motion while the game holds the cursor, and a stick at a speed while it is held.
//! - [`LookAtTarget`] turns it toward its Target, over its Look Control's angles, which follow it so
//!   the view does not jump when the target goes.
//!
//! A shot with none of them is where it is placed, turned as it is. A First Person shot with no
//! Look Control faces the way its target does.
//!
//! # Input
//!
//! Only the live shot reads its Look Action, so a shot made live takes the angles the view had
//! before. A value the mouse gives is an amount it moved (`input::actions::action_flags::AMOUNT`),
//! turned by its Mouse Sensitivity in degrees a count; any other is a position, a stick's, turned
//! by its Stick Sensitivity in degrees a second at full tilt. The mouse turns the view only while
//! the game's window holds the cursor (`CursorGrabMode::Locked`), so a menu's pointer does not.
//!
//! # When
//!
//! After Bevy has propagated transforms (`TransformSystems::Propagate`), so a target is where
//! physics put it this frame, and before Bevy works out what the camera sees
//! ([`CameraShotSystems`]); before Camera Follow 2D, whose shake moves the camera from where its
//! director put it. A shot's pose is written to its own `Transform`, so game code reads where the
//! view is; the camera's to its `Transform`, its `GlobalTransform` and its perspective projection's
//! field of view, and to the projection Bevy has already worked out from that this frame, as a
//! Pixel Perfect Camera's is. While the editor is not playing nothing moves, and what each
//! director and shot did is forgotten when play stops ([`DirectedCameras`]).

use bevy_app::{App, PostUpdate};
use bevy_camera::visibility::VisibilitySystems;
use bevy_camera::{CameraProjection, Projection};
use bevy_ecs::entity::{EntityHashMap, EntityHashSet};
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::SystemSet;
use bevy_math::{EulerRot, Quat, Vec2, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_time::Time;
use bevy_transform::TransformSystems;
use bevy_transform::components::{GlobalTransform, Transform};
use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow};

use crate::error::{AbyssError, AbyssResult};
use crate::game::{GameMode, GamePlay};
use crate::hint::{EntitySlot, InputActionRef, Tooltip};
use crate::input::actions::{InputActions, action_flags};

#[cfg(test)]
mod tests;

/// The steepest a Look Control looks up or down, in degrees: past straight up its yaw would turn
/// over.
const STEEPEST: f32 = 89.0;

/// The narrowest and widest field of view a shot gives, in degrees.
const FIELD_OF_VIEW: (f32, f32) = (1.0, 179.0);

/// A camera that shows the live [`CameraShot`] while the game plays; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct CameraDirector;

/// A place a camera with a [`CameraDirector`] can be; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
#[require(Transform)]
pub struct CameraShot {
    /// Which shot the camera shows: the one of the highest, and of those the one made active last.
    #[reflect(@Tooltip("Which shot the camera shows: the active one of the highest Priority, and of those, the one made active last."))]
    pub priority: i32,
    /// How long the camera takes to move here from the shot before, in seconds; 0 cuts.
    #[reflect(@Tooltip("How long the camera takes to move here from the shot it showed, in seconds. 0 cuts."))]
    pub blend_in: f32,
    /// How the camera moves here over its Blend In.
    #[reflect(@Tooltip("How the camera moves here: Ease In Out starts and ends slowly, Linear goes at one speed."))]
    pub blend_curve: BlendCurve,
    /// How much the camera sees from top to bottom, in degrees.
    #[reflect(@Tooltip("How much the camera sees from top to bottom, in degrees."))]
    pub field_of_view: f32,
}

impl Default for CameraShot {
    /// A priority of 10, blending in over half a second, easing, seeing 60 degrees from top to
    /// bottom.
    fn default() -> Self {
        Self {
            priority: 10,
            blend_in: 0.5,
            blend_curve: BlendCurve::EaseInOut,
            field_of_view: 60.0,
        }
    }
}

/// How a camera moves to a [`CameraShot`] over its Blend In.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, PartialEq)]
pub enum BlendCurve {
    /// Slowly at first and at last.
    #[default]
    EaseInOut,
    /// At one speed.
    Linear,
}

impl BlendCurve {
    /// How far along the way the camera is at `t`, from 0 at the start to 1 at the end.
    fn along(self, t: f32) -> f32 {
        let t = t.clamp(0.0, 1.0);
        match self {
            Self::EaseInOut => t * t * (3.0 - 2.0 * t),
            Self::Linear => t,
        }
    }
}

/// A shot the player turns, by its Yaw and Pitch; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct LookControl {
    /// The input action that turns it, by its identity; 0 for none.
    #[reflect(@InputActionRef)]
    #[reflect(@Tooltip("The input action that turns the view: a vector, the mouse's motion and a stick, such as Player/Look."))]
    pub look_action: u64,
    /// How far a count of the mouse's motion turns it, in degrees.
    #[reflect(@Tooltip("How far the mouse turns the view, in degrees a count it moves."))]
    pub mouse_sensitivity: f32,
    /// How fast a stick held all the way turns it, in degrees a second.
    #[reflect(@Tooltip("How fast a stick held all the way turns the view, in degrees a second."))]
    pub stick_sensitivity: f32,
    /// Whether up looks down.
    #[reflect(@Tooltip("Whether pushing up looks down."))]
    pub invert_y: bool,
    /// The lowest it looks, in degrees.
    #[reflect(@Tooltip("The lowest the view looks, in degrees: -89 is nearly straight down."))]
    pub pitch_min: f32,
    /// The highest it looks, in degrees.
    #[reflect(@Tooltip("The highest the view looks, in degrees: 89 is nearly straight up."))]
    pub pitch_max: f32,
    /// How long it takes to turn as far as the input says, in seconds; 0 for at once.
    #[reflect(@Tooltip("How long the view takes to turn as far as the input says, in seconds: most of the way in that time. 0 turns at once."))]
    pub smoothing: f32,
    /// Whether its Look Action turns it, while it is the live shot.
    #[reflect(@Tooltip("Whether the Look Action turns the view, while it is the shot the camera shows. Off, only code turns it."))]
    pub reads_input: bool,
    /// Which way it faces about the up axis, in degrees: 0 along -Z, more to the left.
    #[reflect(@Tooltip("Which way the view faces, in degrees: 0 along -Z, more to the left."))]
    pub yaw: f32,
    /// How far up it looks, in degrees: 0 level, more up.
    #[reflect(@Tooltip("How far up the view looks, in degrees: 0 is level."))]
    pub pitch: f32,
}

impl Default for LookControl {
    /// Turned by no action yet, a tenth of a degree a count of the mouse, 180 degrees a second by a
    /// stick, up looking up, from 80 degrees down to 80 up, at once, facing along -Z.
    fn default() -> Self {
        Self {
            look_action: 0,
            mouse_sensitivity: 0.1,
            stick_sensitivity: 180.0,
            invert_y: false,
            pitch_min: -80.0,
            pitch_max: 80.0,
            smoothing: 0.0,
            reads_input: true,
            yaw: 0.0,
            pitch: 0.0,
        }
    }
}

impl LookControl {
    /// Its pitch limits, the lower first, inside what a view can look.
    fn limits(&self) -> (f32, f32) {
        let (low, high) = if self.pitch_min <= self.pitch_max {
            (self.pitch_min, self.pitch_max)
        } else {
            (self.pitch_max, self.pitch_min)
        };
        (low.clamp(-STEEPEST, STEEPEST), high.clamp(-STEEPEST, STEEPEST))
    }

    /// Its yaw and pitch as a turn in the world.
    fn rotation(&self) -> Quat {
        Quat::from_euler(EulerRot::YXZ, self.yaw.to_radians(), self.pitch.to_radians(), 0.0)
    }
}

/// A shot at an entity's eyes; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct FirstPerson {
    /// The entity whose eyes it is at, by its bits; 0 for none.
    #[reflect(@EntitySlot)]
    #[reflect(@Tooltip("The entity whose eyes the view is at: drag the player here from the Hierarchy."))]
    pub target: u64,
    /// Where the eyes are from the target, in its units, turned as it is turned.
    #[reflect(@Tooltip("Where the eyes are from the target, in units, turned as the target is turned."))]
    pub eye_offset: Vec3,
}

impl Default for FirstPerson {
    /// At nothing yet, the eyes 1.6 units up.
    fn default() -> Self {
        Self { target: 0, eye_offset: Vec3::new(0.0, 1.6, 0.0) }
    }
}

/// A shot that turns toward an entity; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct LookAtTarget {
    /// The entity it looks at, by its bits; 0 for none.
    #[reflect(@EntitySlot)]
    #[reflect(@Tooltip("The entity the view turns toward: drag it here from the Hierarchy."))]
    pub target: u64,
    /// Where it looks from the target, in units.
    #[reflect(@Tooltip("Where the view looks from the target, in units: up to look at a head rather than the feet."))]
    pub offset: Vec3,
}

/// Where directed cameras are moved; see the module's notes.
#[derive(SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct CameraShotSystems;

/// Where a camera is and what it sees: a shot's view, or a blend of two.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Pose {
    at: Vec3,
    turn: Quat,
    /// From top to bottom, in radians.
    fov: f32,
}

impl Pose {
    fn blend(self, to: Pose, along: f32) -> Pose {
        Pose {
            at: self.at.lerp(to.at, along),
            turn: self.turn.slerp(to.turn, along),
            fov: self.fov + (to.fov - self.fov) * along,
        }
    }
}

/// What each shot and each director has done, kept from frame to frame while the game plays.
#[derive(Resource, Default)]
pub struct DirectedCameras {
    shots: EntityHashMap<Shot>,
    /// What the next shot made active is numbered.
    next: u64,
    /// The live shot last frame.
    live: Option<Entity>,
    directors: EntityHashMap<Directing>,
    /// The cameras a director put somewhere this frame.
    placed: EntityHashSet,
}

impl DirectedCameras {
    /// The shot `director` shows now, or blends to; none for a camera that shows none.
    pub fn live_shot(&self, director: Entity) -> Option<Entity> {
        self.directors.get(&director).and_then(|directing| directing.live)
    }

    /// Whether a director put `camera` somewhere this frame.
    pub(crate) fn placed(&self, camera: Entity) -> bool {
        self.placed.contains(&camera)
    }
}

/// One shot, as it has gone.
#[derive(Clone, Copy, Debug)]
struct Shot {
    /// When it was made active, counted: the later, the higher.
    order: u64,
    /// How far its Look Control has still to turn, in degrees across and up.
    owed: Vec2,
    /// Its pose this frame.
    pose: Pose,
}

/// One director, as it has gone.
#[derive(Clone, Copy, Debug, Default)]
struct Directing {
    /// The shot it shows, or blends to.
    live: Option<Entity>,
    blend: Option<Blend>,
    /// Where it put its camera last.
    shown: Option<Pose>,
}

/// A camera moving from one view to a shot's.
#[derive(Clone, Copy, Debug)]
struct Blend {
    /// The shot it comes from, while it is still there; none once the blend is cut short or the
    /// shot is gone.
    from_shot: Option<Entity>,
    /// Where it comes from: that shot's pose this frame, or where the camera was.
    from: Pose,
    gone: f32,
    seconds: f32,
    curve: BlendCurve,
}

/// Registers the components.
pub(crate) fn install(app: &mut App) {
    app.register_type::<CameraDirector>()
        .register_type::<CameraShot>()
        .register_type::<BlendCurve>()
        .register_type::<LookControl>()
        .register_type::<FirstPerson>()
        .register_type::<LookAtTarget>();
}

/// Moves directed cameras each frame; see [`CameraShotSystems`].
pub(crate) fn install_rendering(app: &mut App) {
    app.init_resource::<DirectedCameras>();
    app.configure_sets(
        PostUpdate,
        CameraShotSystems
            .after(TransformSystems::Propagate)
            .before(crate::camera_follow::CameraFollowSystems)
            .before(VisibilitySystems::UpdateFrusta),
    );
    app.add_systems(PostUpdate, direct.in_set(CameraShotSystems));
}

/// The shot the camera on `director` shows now, or blends to; none where it shows none, has no
/// [`CameraDirector`], or the game does not play.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn live_shot(world: &World, director: Entity) -> AbyssResult<Option<Entity>> {
    world.get_entity(director).map_err(|_| AbyssError::EntityNotFound(director.to_bits()))?;
    Ok(world.get_resource::<DirectedCameras>().and_then(|directed| directed.live_shot(director)))
}

/// The yaw and pitch of the [`LookControl`] on `shot`, in degrees.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::InvalidCameraEffect`] for one with no Look Control.
pub fn look_of(world: &World, shot: Entity) -> AbyssResult<(f32, f32)> {
    let look = look_control(world, shot)?;
    Ok((look.yaw, look.pitch))
}

/// Turns the [`LookControl`] on `shot` to `yaw` and `pitch`, in degrees, the pitch kept inside its
/// limits, at once: whatever its smoothing still had to turn is dropped.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::InvalidCameraEffect`] for one with no Look Control, or an angle that is not a
/// number.
pub fn set_look(world: &mut World, shot: Entity, yaw: f32, pitch: f32) -> AbyssResult<()> {
    let look = look_control(world, shot)?;
    if !(yaw.is_finite() && pitch.is_finite()) {
        return Err(AbyssError::InvalidCameraEffect(format!(
            "a yaw of {yaw} and a pitch of {pitch} degrees is no way to look"
        )));
    }
    let (low, high) = look.limits();
    let (yaw, pitch) = (wrapped(yaw), pitch.clamp(low, high));
    if let Some(mut control) = world.get_mut::<LookControl>(shot)
        && (control.yaw != yaw || control.pitch != pitch)
    {
        control.yaw = yaw;
        control.pitch = pitch;
    }
    if let Some(mut directed) = world.get_resource_mut::<DirectedCameras>()
        && let Some(kept) = directed.shots.get_mut(&shot)
    {
        kept.owed = Vec2::ZERO;
    }
    Ok(())
}

fn look_control(world: &World, shot: Entity) -> AbyssResult<LookControl> {
    let found = world.get_entity(shot).map_err(|_| AbyssError::EntityNotFound(shot.to_bits()))?;
    found.get::<LookControl>().copied().ok_or_else(|| {
        AbyssError::InvalidCameraEffect(format!(
            "entity {} has no Look Control, so it has no yaw and pitch",
            shot.to_bits()
        ))
    })
}

/// Puts each directed camera where the live shot is, or on its way there, while the game plays;
/// forgets them all while it does not. See the module's notes.
pub fn direct(world: &mut World) {
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    if mode != GameMode::Playing {
        if let Some(mut directed) = world.get_resource_mut::<DirectedCameras>() {
            directed.placed.clear();
            if mode == GameMode::Editing {
                *directed = DirectedCameras::default();
            }
        }
        return;
    }

    let dt = world.get_resource::<Time>().map_or(0.0, Time::delta_secs);
    let mut directed = std::mem::take(&mut *world.get_resource_or_init::<DirectedCameras>());
    directed.placed.clear();

    // The shots active now, those new to it numbered after the rest, the first spawned first so
    // the same scene goes the same way: by index, as an entity's own order is by its bits, which
    // are not (bevy_ecs 0.20.1, src/entity/mod.rs:468).
    let mut shots: Vec<(Entity, CameraShot)> = world
        .query::<(Entity, &CameraShot)>()
        .iter(world)
        .map(|(entity, shot)| (entity, *shot))
        .collect();
    shots.sort_by_key(|(entity, _)| entity.index_u32());
    let looked = directed.live.and_then(|before| directed.shots.get(&before)).map(|shot| shot.pose);
    directed.shots.retain(|entity, _| shots.iter().any(|(shot, _)| shot == entity));
    for (entity, shot) in &shots {
        if !directed.shots.contains_key(entity) {
            let order = directed.next;
            directed.next += 1;
            let pose = own_pose(world, *entity, shot.field_of_view);
            directed.shots.insert(*entity, Shot { order, owed: Vec2::ZERO, pose });
        }
    }

    let live = shots
        .iter()
        .max_by_key(|(entity, shot)| (shot.priority, directed.shots[entity].order))
        .map(|(entity, _)| *entity);

    // A shot made live looks the way the view did, from the shot before, gone or not.
    if live != directed.live
        && let Some(now) = live
        && let Some(before) = looked
    {
        let (yaw, pitch) = angles_of(before.turn);
        if let Some(mut look) = world.get_mut::<LookControl>(now) {
            let (low, high) = look.limits();
            look.yaw = yaw;
            look.pitch = pitch.clamp(low, high);
        }
    }
    for (entity, shot) in directed.shots.iter_mut() {
        if Some(*entity) != live {
            shot.owed = Vec2::ZERO;
        }
    }
    if let Some(now) = live {
        turn_by_input(world, now, &mut directed, dt);
    }

    for (entity, shot) in &shots {
        let pose = pose_of(world, *entity, shot);
        if let Some(kept) = directed.shots.get_mut(entity) {
            kept.pose = pose;
        }
    }

    let cameras: Vec<Entity> = world
        .query_filtered::<Entity, (With<CameraDirector>, With<bevy_camera::Camera>)>()
        .iter(world)
        .collect();
    directed.directors.retain(|camera, _| cameras.contains(camera));
    for camera in cameras {
        let mut directing = directed.directors.get(&camera).copied().unwrap_or_default();
        if directing.live != live {
            if let Some(now) = live {
                let seconds = shots
                    .iter()
                    .find(|(entity, _)| *entity == now)
                    .map_or(0.0, |(_, shot)| shot.blend_in);
                let curve = world
                    .get::<CameraShot>(now)
                    .map_or_else(Default::default, |shot| shot.blend_curve);
                let before = directing.live.filter(|_| directing.blend.is_none());
                let from_shot = before.filter(|shot| directed.shots.contains_key(shot));
                let from = from_shot
                    .map(|shot| directed.shots[&shot].pose)
                    .or(directing.shown)
                    .or_else(|| camera_pose(world, camera));
                directing.blend = match from {
                    Some(from)
                        if seconds.is_finite() && seconds > 0.0 && directing.shown.is_some() =>
                    {
                        Some(Blend { from_shot, from, gone: 0.0, seconds, curve })
                    }
                    _ => None,
                };
            } else {
                directing.blend = None;
            }
            directing.live = live;
        }

        let Some(now) = live.and_then(|now| directed.shots.get(&now)) else {
            directed.directors.insert(camera, directing);
            continue;
        };
        let mut pose = now.pose;
        if let Some(mut blend) = directing.blend {
            match blend.from_shot.and_then(|shot| directed.shots.get(&shot)) {
                Some(shot) => blend.from = shot.pose,
                None => blend.from_shot = None,
            }
            blend.gone += dt;
            pose = blend.from.blend(pose, blend.curve.along(blend.gone / blend.seconds));
            directing.blend = (blend.gone < blend.seconds).then_some(blend);
        }

        place(world, camera, pose.at, pose.turn);
        set_field_of_view(world, camera, pose.fov);
        directing.shown = Some(pose);
        directed.placed.insert(camera);
        directed.directors.insert(camera, directing);
    }

    directed.live = live;
    *world.resource_mut::<DirectedCameras>() = directed;
}

/// Has `camera`, where it projects in perspective, see `fov` radians from top to bottom this
/// frame: in its projection, and in the projection Bevy worked out from it before transforms were
/// propagated, as the 2D camera's twin follows the 3D one before then (`crate::sprite::follow`)
/// and Bevy's camera update before that.
fn set_field_of_view(world: &mut World, camera: Entity, fov: f32) {
    let Ok(mut entity) = world.get_entity_mut(camera) else {
        return;
    };
    let Some(clip_from_view) = entity.get_mut::<Projection>().and_then(|mut projection| {
        match &*projection {
            Projection::Perspective(perspective) if perspective.fov != fov => {}
            _ => return None,
        }
        let Projection::Perspective(perspective) = &mut *projection else {
            return None;
        };
        perspective.fov = fov;
        Some(perspective.get_clip_from_view())
    }) else {
        return;
    };
    if let Some(mut drawn) = entity.get_mut::<bevy_camera::Camera>() {
        drawn.bypass_change_detection().computed.clip_from_view = clip_from_view;
    }
}

/// Turns the live shot's Look Control by what its Look Action says this frame.
fn turn_by_input(world: &mut World, shot: Entity, directed: &mut DirectedCameras, dt: f32) {
    let Some(look) = world.get::<LookControl>(shot).copied() else {
        return;
    };
    let mouse_turns = mouse_turns(world);
    let mut turn = Vec2::ZERO;
    if look.reads_input
        && look.look_action != 0
        && let Some(mut actions) = world.get_resource_mut::<InputActions>()
        && let Some(index) =
            actions.set().actions().iter().position(|action| action.id == look.look_action)
        && let Ok(states) = actions.states(0)
        && let Some(state) = states.get(index)
    {
        let value = Vec2::new(state.x, state.y);
        turn = if state.flags & action_flags::AMOUNT != 0 {
            if mouse_turns { value * look.mouse_sensitivity } else { Vec2::ZERO }
        } else {
            value * look.stick_sensitivity * dt
        };
        if look.invert_y {
            turn.y = -turn.y;
        }
    }

    let Some(kept) = directed.shots.get_mut(&shot) else {
        return;
    };
    kept.owed += turn;
    let taken = kept.owed * crate::camera_follow::caught_up(dt, look.smoothing);
    kept.owed -= taken;
    if taken == Vec2::ZERO {
        return;
    }

    let (low, high) = look.limits();
    let yaw = wrapped(look.yaw - taken.x);
    let pitch = (look.pitch + taken.y).clamp(low, high);
    if let Some(mut look) = world.get_mut::<LookControl>(shot)
        && (look.yaw != yaw || look.pitch != pitch)
    {
        look.yaw = yaw;
        look.pitch = pitch;
    }
}

/// Whether the mouse turns a view now: while the window the game is shown in holds the cursor.
fn mouse_turns(world: &mut World) -> bool {
    let shown = world
        .get_resource::<InputActions>()
        .and_then(|actions| actions.gate().picture)
        .and_then(|picture| picture.window);
    let mut windows = world.query::<(Entity, &CursorOptions, Has<PrimaryWindow>)>();
    windows
        .iter(world)
        .find(|(entity, _, primary)| shown.map_or(*primary, |shown| *entity == shown))
        .is_some_and(|(_, options, _)| options.grab_mode == CursorGrabMode::Locked)
}

/// Where `shot` puts a camera this frame, which is written to its own transform where something
/// moves it.
fn pose_of(world: &mut World, shot: Entity, settings: &CameraShot) -> Pose {
    let own = own_pose(world, shot, settings.field_of_view);
    let first = world.get::<FirstPerson>(shot).copied();
    let eyes = first.and_then(|first| target_pose(world, first.target));
    let at = match (first, eyes) {
        (Some(first), Some((place, turn))) => place + turn * first.eye_offset,
        _ => own.at,
    };

    let look = world.get::<LookControl>(shot).copied();
    let look_at = world.get::<LookAtTarget>(shot).copied().and_then(|look_at| {
        target_pose(world, look_at.target).map(|(place, _)| place + look_at.offset - at)
    });
    let turn = if let Some(toward) = look_at.filter(|toward| toward.length_squared() > 1e-8) {
        let turn = Transform::IDENTITY.looking_to(toward, Vec3::Y).rotation;
        // Its Look Control follows, so the view stays where it is when the target goes.
        if let Some(look) = look {
            let (yaw, pitch) = angles_of(turn);
            let (low, high) = look.limits();
            let pitch = pitch.clamp(low, high);
            if let Some(mut control) = world.get_mut::<LookControl>(shot)
                && (control.yaw != yaw || control.pitch != pitch)
            {
                control.yaw = yaw;
                control.pitch = pitch;
            }
        }
        turn
    } else if let Some(look) = look {
        look.rotation()
    } else if let Some((_, turn)) = eyes {
        turn
    } else {
        own.turn
    };

    // Written only where something moves it, so a shot placed by hand stays as it was placed.
    let pose = Pose { at, turn, fov: own.fov };
    if eyes.is_some() || look_at.is_some() || look.is_some() {
        place(world, shot, pose.at, pose.turn);
    }
    pose
}

/// Where `entity` is and how it is turned in the world, before this frame's shots moved it, with
/// `field_of_view` degrees.
fn own_pose(world: &World, entity: Entity, field_of_view: f32) -> Pose {
    let (_, turn, at) = world.get::<GlobalTransform>(entity).map_or(
        (Vec3::ONE, Quat::IDENTITY, Vec3::ZERO),
        GlobalTransform::to_scale_rotation_translation,
    );
    let degrees = if field_of_view.is_finite() { field_of_view } else { 60.0 }
        .clamp(FIELD_OF_VIEW.0, FIELD_OF_VIEW.1);
    Pose { at, turn, fov: degrees.to_radians() }
}

/// Where the entity of `bits` is and how it is turned in the world; none for none, or one gone.
fn target_pose(world: &World, bits: u64) -> Option<(Vec3, Quat)> {
    let global =
        Entity::try_from_bits(bits).and_then(|target| world.get::<GlobalTransform>(target))?;
    let (_, turn, at) = global.to_scale_rotation_translation();
    Some((at, turn))
}

/// Where `camera` is and what it sees now.
fn camera_pose(world: &World, camera: Entity) -> Option<Pose> {
    let global = world.get::<GlobalTransform>(camera)?;
    let (_, turn, at) = global.to_scale_rotation_translation();
    let fov = match world.get::<Projection>(camera) {
        Some(Projection::Perspective(perspective)) => perspective.fov,
        _ => 60f32.to_radians(),
    };
    Some(Pose { at, turn, fov })
}

/// The yaw and pitch, in degrees, of a view turned by `turn`: which way its forward faces about the
/// up axis, 0 along -Z, and how far up.
fn angles_of(turn: Quat) -> (f32, f32) {
    let forward = turn * Vec3::NEG_Z;
    let yaw = (-forward.x).atan2(-forward.z).to_degrees();
    let pitch = forward.y.clamp(-1.0, 1.0).asin().to_degrees();
    (yaw, pitch)
}

/// `degrees` kept from -180 up to 180.
fn wrapped(degrees: f32) -> f32 {
    let wrapped = (degrees + 180.0).rem_euclid(360.0) - 180.0;
    if wrapped.is_finite() { wrapped } else { 0.0 }
}

/// Puts `entity` at `at`, turned by `turn`, in the world, as big as it was: in what it says, under
/// whatever it is under, and where it is drawn.
pub(crate) fn place(world: &mut World, entity: Entity, at: Vec3, turn: Quat) {
    let Some(global) = world.get::<GlobalTransform>(entity).copied() else {
        return;
    };
    let (scale, _, _) = global.to_scale_rotation_translation();
    let drawn = GlobalTransform::from(Transform { translation: at, rotation: turn, scale });
    let parent = world
        .get::<ChildOf>(entity)
        .and_then(|child_of| world.get::<GlobalTransform>(child_of.parent()))
        .copied();
    let local =
        parent.map_or_else(|| drawn.compute_transform(), |parent| drawn.reparented_to(&parent));

    let mut entity = world.entity_mut(entity);
    if let Some(mut transform) = entity.get_mut::<Transform>()
        && (transform.translation != local.translation || transform.rotation != local.rotation)
    {
        transform.translation = local.translation;
        transform.rotation = local.rotation;
    }
    if let Some(mut global) = entity.get_mut::<GlobalTransform>()
        && *global != drawn
    {
        *global = drawn;
    }
}
