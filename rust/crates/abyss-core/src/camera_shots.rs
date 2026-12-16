//! Camera shots: where a 3D game's camera is, said by components on entities of their own, as a
//! first-person view, a view behind the player that keeps out of walls, a fixed camera turning
//! after the player, or a view the mouse turns.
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
//! - [`ThirdPerson`] puts it behind its Target, turned about a point above it; see below.
//! - [`LookControl`] turns it by its Yaw and Pitch, which the player changes with its Look Action:
//!   the mouse's motion while the game holds the cursor, and a stick at a speed while it is held.
//! - [`LookAtTarget`] turns it toward its Target, over its Look Control's angles, which follow it so
//!   the view does not jump when the target goes.
//!
//! A shot with none of them is where it is placed, turned as it is. A First Person shot with no
//! Look Control faces the way its target does. A shot with both a Third Person and a First Person
//! is a Third Person one. Either with no target, or one that is gone, counts for nothing. A target
//! spawned while the game plays is given with [`set_target`] and [`set_look_at_target`].
//!
//! # Third Person
//!
//! The view turns about its pivot, its target's position and its Pivot Offset along the world's
//! axes, which catches up with the target over its Follow Lag; another target starts it there at
//! once. It is Distance behind the pivot,
//! and Shoulder to its right, as its Look Control's Yaw and Pitch turn it; with no Look Control it
//! is level, behind the way the target faces. Its Zoom Action, read as the Look Action is, brings
//! it in and out between its Min and Max Distance, writing its Distance. Its Look Control's yaw
//! swings back behind the target once the player has not turned it for Recenter After seconds.
//!
//! Avoiding walls, it casts a ball Wall Radius wide against the colliders on its Wall Layers
//! ([`crate::colliders`], the first 3D provider): from the pivot out to its shoulder, then from
//! there back to its distance, and comes in to where each stops at once, going back out over a
//! moment once nothing is in the way. A ball cast from inside the target's own collider leaves it
//! without meeting it. With no provider registered, nothing is in the way.
//!
//! With a [`LookAtTarget`] too it is locked on: its yaw turns toward that target from the pivot,
//! written to its Look Control, while the player still turns its pitch, and it looks at the point
//! halfway between the pivot and the target.
//!
//! # Input
//!
//! Only the live shot reads its Look Action and Zoom Action, so a shot made live takes the angles
//! the view had before. A value the mouse gives is an amount it moved or its wheel turned
//! (`input::actions::action_flags::AMOUNT`), turned by its Mouse Sensitivity in degrees a count, or
//! zoomed a step a line; any other is a position, a stick's, turned by its Stick Sensitivity in
//! degrees a second at full tilt, or zoomed ten steps a second. The mouse turns and zooms the view
//! only while the game's window holds the cursor (`CursorGrabMode::Locked`), so a menu's pointer
//! and wheel do not.
//!
//! # When
//!
//! After Bevy has propagated transforms (`TransformSystems::Propagate`), so a target is where
//! physics put it this frame, and before Bevy works out what the camera sees and where a
//! directional light's shadows fall around it ([`CameraShotSystems`]); before Camera Follow 2D,
//! whose shake moves the camera from where its director put it. A shot's pose is written to its own
//! `Transform`, so game code reads where the view is; the camera's to its `Transform`, its
//! `GlobalTransform` and its perspective projection's field of view, and to the projection Bevy has
//! already worked out from that this frame, as a Pixel Perfect Camera's is. While the editor is not
//! playing nothing moves, and what each director and shot did is forgotten when play stops
//! ([`DirectedCameras`]).
//!
//! # While editing
//!
//! The editor names the shot it has selected ([`look_through`]), and while the game is edited each
//! camera with a director is drawn from where that shot would put it as play starts: its target's
//! pose now, nothing turned by the player, no lag, walls in the way at once. Only what Bevy draws
//! from is written, after it has worked out what the camera sees, and none of it marked changed, so
//! the camera's own `Transform` and projection, which a scene saves, stay as they are; the camera
//! is put back the frame the editor names another or none.

use bevy_app::{App, PostUpdate};
use bevy_camera::primitives::Frustum;
use bevy_camera::visibility::VisibilitySystems;
use bevy_camera::{CameraProjection, PerspectiveProjection, Projection};
use bevy_ecs::entity::{EntityHashMap, EntityHashSet};
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::SystemSet;
use bevy_light::SimulationLightSystems;
use bevy_math::{EulerRot, Quat, Vec2, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_time::Time;
use bevy_transform::TransformSystems;
use bevy_transform::components::{GlobalTransform, Transform};
use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow};

use crate::colliders::{ColliderCast, ColliderHit, ColliderProvider, Colliders};
use crate::error::{AbyssError, AbyssResult};
use crate::game::{GameMode, GamePlay};
use crate::hint::{EntitySlot, InputActionRef, LayerMaskRef, Tooltip};
use crate::input::actions::{ActionType, InputActions, action_flags};

#[cfg(test)]
mod tests;

/// The steepest a Look Control looks up or down, in degrees: past straight up its yaw would turn
/// over.
const STEEPEST: f32 = 89.0;

/// The narrowest and widest field of view a shot gives, in degrees.
const FIELD_OF_VIEW: (f32, f32) = (1.0, 179.0);

/// How long a Third Person shot takes to swing back behind its target, in seconds: most of the way
/// in that time.
const RECENTER_SECONDS: f32 = 0.5;

/// How long a Third Person shot takes to go back out once a wall is no longer in the way, in
/// seconds: most of the way in that time.
const WALL_EASE_OUT: f32 = 0.3;

/// What a Third Person shot's distance is times for each line the wheel turns up, or each tenth of
/// a second a stick is held all the way up.
const ZOOM_STEP: f32 = 0.9;

/// How many of [`ZOOM_STEP`] a stick held all the way gives a second.
const ZOOM_STEPS_A_SECOND: f32 = 10.0;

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

/// A shot behind an entity, kept out of walls; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct ThirdPerson {
    /// The entity it follows, by its bits; 0 for none.
    #[reflect(@EntitySlot)]
    #[reflect(@Tooltip("The entity the view follows: drag the player here from the Hierarchy."))]
    pub target: u64,
    /// Where it turns about from the target, in units, along the world's axes.
    #[reflect(@Tooltip("The point the view turns about, from the target, in units along the world's axes: up to the shoulders rather than the feet."))]
    pub pivot_offset: Vec3,
    /// How far behind the point it turns about it is, in units.
    #[reflect(@Tooltip("How far behind the point it turns about the view is, in units. The Zoom Action changes it."))]
    pub distance: f32,
    /// The nearest its Zoom Action brings it, in units.
    #[reflect(@Tooltip("The nearest the Zoom Action brings the view, in units."))]
    pub min_distance: f32,
    /// The furthest its Zoom Action takes it, in units.
    #[reflect(@Tooltip("The furthest the Zoom Action takes the view, in units."))]
    pub max_distance: f32,
    /// The input action that brings it in and out, by its identity; 0 for none.
    #[reflect(@InputActionRef)]
    #[reflect(@Tooltip("The input action that brings the view in and out: the wheel, a stick's up and down, or two keys. Up brings it in. None leaves the Distance as it is."))]
    pub zoom_action: u64,
    /// How far to the right of the point it turns about it is, in units; less than 0 for the left.
    #[reflect(@Tooltip("How far to the right of the point it turns about the view is, in units, to look over a shoulder. Less than 0 for the left."))]
    pub shoulder: f32,
    /// How long it takes to catch up with the target, in seconds; 0 for at once.
    #[reflect(@Tooltip("How long the view takes to catch up with the target, in seconds: most of the way in that time. 0 keeps up at once."))]
    pub follow_lag: f32,
    /// How long its Look Control waits, not turned, before it swings back behind the target, in
    /// seconds; 0 for never.
    #[reflect(@Tooltip("How long the view waits, when the player has not turned it, before it swings back behind the target, in seconds. 0 never does."))]
    pub recenter_after: f32,
    /// Whether it comes in where a wall is between it and the point it turns about.
    #[reflect(@Tooltip("Whether the view comes in where a collider is between it and the target, at once, and goes back out slowly once it is not. Off, it goes through walls, for code that keeps it out itself."))]
    pub avoid_walls: bool,
    /// How far from a wall it stays, in units.
    #[reflect(@Tooltip("How far the view stays from a wall, in units: enough that the camera's near plane does not reach into it."))]
    pub wall_radius: f32,
    /// Which layers' colliders it keeps out of.
    #[reflect(@LayerMaskRef)]
    #[reflect(@Tooltip("Which layers' colliders the view keeps out of. The target's own collider never stops it."))]
    pub wall_layers: u32,
}

impl Default for ThirdPerson {
    /// Following nothing yet, about a point 1.5 units up, 4 units behind it, zoomed by no action
    /// from 1.5 to 8 units, not over a shoulder, a tenth of a second behind, never swinging back,
    /// keeping 0.2 units out of every layer's walls.
    fn default() -> Self {
        Self {
            target: 0,
            pivot_offset: Vec3::new(0.0, 1.5, 0.0),
            distance: 4.0,
            min_distance: 1.5,
            max_distance: 8.0,
            zoom_action: 0,
            shoulder: 0.0,
            follow_lag: 0.1,
            recenter_after: 0.0,
            avoid_walls: true,
            wall_radius: 0.2,
            wall_layers: u32::MAX,
        }
    }
}

impl ThirdPerson {
    /// Its zoom limits, the nearer first, neither behind the point it turns about.
    fn limits(&self) -> (f32, f32) {
        let (near, far) = if self.min_distance <= self.max_distance {
            (self.min_distance, self.max_distance)
        } else {
            (self.max_distance, self.min_distance)
        };
        let ahead = |distance: f32| if distance.is_finite() { distance.max(0.0) } else { 0.0 };
        (ahead(near), ahead(far))
    }

    /// How far behind the point it turns about it is, inside its limits.
    fn reach(&self) -> f32 {
        let (near, far) = self.limits();
        if self.distance.is_finite() { self.distance.clamp(near, far) } else { near }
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

/// The shot the editor has the directed cameras look through while the game is edited, and the
/// cameras it posed for it last frame; see [`look_through`].
#[derive(Resource, Default)]
pub struct ShotPreview {
    shot: Option<Entity>,
    posed: EntityHashSet,
}

/// One shot, as it has gone.
#[derive(Clone, Copy, Debug)]
struct Shot {
    /// When it was made active, counted: the later, the higher.
    order: u64,
    /// How far its Look Control has still to turn, in degrees across and up.
    owed: Vec2,
    /// How long since its Look Action or code last turned it, in seconds, while it is live.
    idle: f32,
    /// Its pose this frame.
    pose: Pose,
    /// The point its Third Person turned about this frame, as far as it has caught up with its
    /// target; none before it has one.
    pivot: Option<Vec3>,
    /// How much of its Third Person's shoulder and distance walls leave it this frame, each from 0
    /// to 1.
    reach: Vec2,
    /// The bits of the target its pivot and reach were worked out for; 0 before any.
    followed: u64,
}

impl Shot {
    /// One made active now, numbered `order`, at `pose`.
    fn new(order: u64, pose: Pose) -> Self {
        let (pivot, reach, followed) = (None, Vec2::ONE, 0);
        Self { order, owed: Vec2::ZERO, idle: 0.0, pose, pivot, reach, followed }
    }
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
        .register_type::<ThirdPerson>()
        .register_type::<LookAtTarget>();
}

/// Moves directed cameras each frame; see [`CameraShotSystems`].
pub(crate) fn install_rendering(app: &mut App) {
    app.init_resource::<DirectedCameras>().init_resource::<ShotPreview>();
    app.configure_sets(
        PostUpdate,
        CameraShotSystems
            .after(TransformSystems::Propagate)
            .before(crate::camera_follow::CameraFollowSystems)
            .before(VisibilitySystems::UpdateFrusta)
            .before(SimulationLightSystems::UpdateDirectionalLightCascades),
    );
    app.add_systems(PostUpdate, direct.in_set(CameraShotSystems));
    // After Bevy has worked out the camera's frustum, from its own pose if that moved this frame
    // (bevy_camera 0.20.1, src/visibility/mod.rs:627), and before anything culls by it or
    // fits a light's shadows to it.
    app.add_systems(
        PostUpdate,
        preview
            .after(VisibilitySystems::UpdateFrusta)
            .before(VisibilitySystems::CheckVisibility)
            .before(SimulationLightSystems::UpdateDirectionalLightCascades),
    );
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
        kept.idle = 0.0;
    }
    Ok(())
}

/// Has every camera with a [`CameraDirector`] look through `shot` while the game is edited, as it
/// would as play starts, from the next frame until another or none is named: what the editor does
/// for the shot it has selected. None, or an entity with no [`CameraShot`], has them show what
/// they show without it. Nothing a scene saves is written; see the module's notes.
pub fn look_through(world: &mut World, shot: Option<Entity>) {
    let mut preview = world.get_resource_or_init::<ShotPreview>();
    if preview.shot != shot {
        preview.shot = shot;
    }
}

/// Has `shot` follow `target`, or nothing for none: the Target of its [`FirstPerson`] and of its
/// [`ThirdPerson`], whichever it has, as for a player spawned while the game plays. A Third Person
/// view starts behind a new target, rather than catching up with it from the last.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for a shot or a target that is gone, and
/// [`AbyssError::InvalidCameraEffect`] for a shot with neither First Person nor Third Person.
pub fn set_target(world: &mut World, shot: Entity, target: Option<Entity>) -> AbyssResult<()> {
    let bits = target_bits(world, target)?;
    let mut found =
        world.get_entity_mut(shot).map_err(|_| AbyssError::EntityNotFound(shot.to_bits()))?;
    let mut follows = false;
    if let Some(mut first) = found.get_mut::<FirstPerson>() {
        follows = true;
        if first.target != bits {
            first.target = bits;
        }
    }
    if let Some(mut third) = found.get_mut::<ThirdPerson>() {
        follows = true;
        if third.target != bits {
            third.target = bits;
        }
    }
    if !follows {
        return Err(AbyssError::InvalidCameraEffect(format!(
            "entity {} has neither First Person nor Third Person, so it follows no target",
            shot.to_bits()
        )));
    }
    Ok(())
}

/// Has the [`LookAtTarget`] on `shot` turn toward `target`, or nothing for none: what a Third
/// Person shot locks on to.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for a shot or a target that is gone, and
/// [`AbyssError::InvalidCameraEffect`] for a shot with no Look At Target.
pub fn set_look_at_target(
    world: &mut World,
    shot: Entity,
    target: Option<Entity>,
) -> AbyssResult<()> {
    let bits = target_bits(world, target)?;
    let mut found =
        world.get_entity_mut(shot).map_err(|_| AbyssError::EntityNotFound(shot.to_bits()))?;
    let Some(mut look_at) = found.get_mut::<LookAtTarget>() else {
        return Err(AbyssError::InvalidCameraEffect(format!(
            "entity {} has no Look At Target to turn toward one",
            shot.to_bits()
        )));
    };
    if look_at.target != bits {
        look_at.target = bits;
    }
    Ok(())
}

/// `target`'s bits once it is found to be there, 0 for none.
fn target_bits(world: &World, target: Option<Entity>) -> AbyssResult<u64> {
    let Some(target) = target else {
        return Ok(0);
    };
    world.get_entity(target).map_err(|_| AbyssError::EntityNotFound(target.to_bits()))?;
    Ok(target.to_bits())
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
            directed.shots.insert(*entity, Shot::new(order, pose));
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
            shot.idle = 0.0;
        }
    }
    if let Some(now) = live {
        let mouse = mouse_turns(world);
        turn_by_input(world, now, &mut directed, mouse, dt);
        zoom_by_input(world, now, mouse, dt);
    }

    for (entity, shot) in &shots {
        if let Some(mut kept) = directed.shots.get(entity).copied() {
            kept.pose = pose_of(world, *entity, shot, &mut kept, dt);
            directed.shots.insert(*entity, kept);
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

/// Has each directed camera look through the shot the editor names while the game is edited, as it
/// would as play starts, and puts back each it did that no longer does; see [`look_through`].
pub fn preview(world: &mut World) {
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    let Some(mut preview) = world.get_resource_mut::<ShotPreview>() else {
        return;
    };
    let before = std::mem::take(&mut preview.posed);
    let named = preview.shot.filter(|_| mode == GameMode::Editing);
    let shot =
        named.and_then(|shot| world.get::<CameraShot>(shot).map(|settings| (shot, *settings)));

    let mut posed = EntityHashSet::default();
    if let Some((shot, settings)) = shot {
        // As the first frame of play works it out: caught up with its target, nothing turned yet.
        let mut fresh = Shot::new(0, own_pose(world, shot, settings.field_of_view));
        let pose = work_out(world, shot, &settings, &mut fresh, 0.0).pose;
        let cameras: Vec<Entity> = world
            .query_filtered::<Entity, (With<CameraDirector>, With<bevy_camera::Camera>)>()
            .iter(world)
            .collect();
        for camera in cameras {
            show_through(world, camera, pose);
            posed.insert(camera);
        }
    }
    for camera in before.iter().filter(|camera| !posed.contains(*camera)) {
        put_back(world, *camera);
    }
    world.resource_mut::<ShotPreview>().posed = posed;
}

/// Shows `pose` through `camera` this frame, nothing it saves written: where it is drawn, the
/// projection Bevy has worked out from what it sees, and the frustum Bevy culls by, none of them
/// marked changed so nothing of Bevy's works them out again from what it says. See
/// [`look_through`].
fn show_through(world: &mut World, camera: Entity, pose: Pose) {
    let Ok(mut entity) = world.get_entity_mut(camera) else {
        return;
    };
    let Some(global) = entity.get::<GlobalTransform>().copied() else {
        return;
    };
    let (scale, _, _) = global.to_scale_rotation_translation();
    let drawn =
        GlobalTransform::from(Transform { translation: pose.at, rotation: pose.turn, scale });
    let seen = entity.get::<Projection>().map(|projection| match projection {
        Projection::Perspective(perspective) => {
            Projection::Perspective(PerspectiveProjection { fov: pose.fov, ..perspective.clone() })
        }
        other => other.clone(),
    });

    if let Some(mut global) = entity.get_mut::<GlobalTransform>()
        && *global != drawn
    {
        *global.bypass_change_detection() = drawn;
    }
    if let Some(seen) = seen {
        if matches!(seen, Projection::Perspective(_))
            && let Some(mut drawing) = entity.get_mut::<bevy_camera::Camera>()
        {
            drawing.bypass_change_detection().computed.clip_from_view = seen.get_clip_from_view();
        }
        if let Some(mut frustum) = entity.get_mut::<Frustum>() {
            *frustum.bypass_change_detection() = seen.compute_frustum(&drawn);
        }
    }
    carry_down(world, camera, Carry::Shown);
}

/// Puts `camera` back where it says it is and as it says it sees, after [`show_through`], all of it
/// this frame, as Bevy has worked out its frustum already: where it is drawn, marked changed for
/// whatever missed it moving while it was shown through a shot, what it sees, and its frustum.
fn put_back(world: &mut World, camera: Entity) {
    let Some(placed) = said(world, camera) else {
        return;
    };
    let Ok(mut entity) = world.get_entity_mut(camera) else {
        return;
    };
    if let Some(mut global) = entity.get_mut::<GlobalTransform>() {
        *global = placed;
    }
    if let Some(seen) = entity.get::<Projection>().cloned() {
        if let Some(mut drawing) = entity.get_mut::<bevy_camera::Camera>() {
            drawing.bypass_change_detection().computed.clip_from_view = seen.get_clip_from_view();
        }
        if let Some(mut frustum) = entity.get_mut::<Frustum>() {
            *frustum = seen.compute_frustum(&placed);
        }
    }
    carry_down(world, camera, Carry::PutBack);
}

/// Where `camera` says it is, from its own `Transform` and its parent's place: where it is drawn
/// but while it is shown through a shot.
fn said(world: &World, camera: Entity) -> Option<GlobalTransform> {
    let transform = *world.get::<Transform>(camera)?;
    let parent = world
        .get::<ChildOf>(camera)
        .and_then(|child_of| world.get::<GlobalTransform>(child_of.parent()));
    Some(parent.map_or_else(|| transform.into(), |parent| parent.mul_transform(transform)))
}

/// Where `camera` says it is while the editor has it look through a shot, for the Scene panel to
/// mark it there; none while it does not, and it is drawn where it says.
#[cfg(feature = "editor")]
pub(crate) fn said_while_looking_through(world: &World, camera: Entity) -> Option<GlobalTransform> {
    let preview = world.get_resource::<ShotPreview>()?;
    if preview.posed.contains(&camera) { said(world, camera) } else { None }
}

/// Where a shot is, as the Scene panel marks it: while the game is edited, where it would put a
/// camera as play starts, and while it plays, where it is.
#[cfg(feature = "editor")]
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct ShotMark {
    /// Where the view is, in the world.
    pub(crate) at: Vec3,
    /// How the view is turned.
    pub(crate) turn: Quat,
    /// How much it sees from top to bottom, in radians.
    pub(crate) fov: f32,
    /// A Third Person shot's pivot, where its target is now, and its Distance inside its limits.
    pub(crate) orbit: Option<(Vec3, f32)>,
}

/// Where `shot` is, as the Scene panel marks it; none for an entity with no [`CameraShot`].
#[cfg(feature = "editor")]
pub(crate) fn mark_of(world: &World, shot: Entity) -> Option<ShotMark> {
    let settings = *world.get::<CameraShot>(shot)?;
    let own = own_pose(world, shot, settings.field_of_view);
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    let pose = if mode == GameMode::Editing {
        let mut fresh = Shot::new(0, own);
        work_out(world, shot, &settings, &mut fresh, 0.0).pose
    } else {
        own
    };
    let orbit = world.get::<ThirdPerson>(shot).and_then(|third| {
        target_pose(world, third.target).map(|(at, _)| (at + third.pivot_offset, third.reach()))
    });
    Some(ShotMark { at: pose.at, turn: pose.turn, fov: pose.fov, orbit })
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

/// How much the input action `id` moves a view this frame, and what its value is: an amount the
/// mouse gave times `per_amount`, counted only where `mouse` says the window holds the cursor, or a
/// stick's or keys' position times `per_second` for the frame's `dt` seconds. None for no action.
fn action_input(
    world: &mut World,
    id: u64,
    mouse: bool,
    per_amount: f32,
    per_second: f32,
    dt: f32,
) -> Option<(Vec2, ActionType)> {
    if id == 0 {
        return None;
    }
    let mut actions = world.get_resource_mut::<InputActions>()?;
    let (index, kind) = actions
        .set()
        .actions()
        .iter()
        .enumerate()
        .find(|(_, action)| action.id == id)
        .map(|(index, action)| (index, action.kind))?;
    let state = *actions.states(0).ok()?.get(index)?;
    let value = Vec2::new(state.x, state.y);
    let moved = if state.flags & action_flags::AMOUNT != 0 {
        if mouse { value * per_amount } else { Vec2::ZERO }
    } else {
        value * per_second * dt
    };
    Some((moved, kind))
}

/// Turns the live shot's Look Control by what its Look Action says this frame, the mouse counted
/// where `mouse` says.
fn turn_by_input(
    world: &mut World,
    shot: Entity,
    directed: &mut DirectedCameras,
    mouse: bool,
    dt: f32,
) {
    let Some(look) = world.get::<LookControl>(shot).copied() else {
        return;
    };
    let mut turn = Vec2::ZERO;
    if look.reads_input
        && let Some((moved, _)) = action_input(
            world,
            look.look_action,
            mouse,
            look.mouse_sensitivity,
            look.stick_sensitivity,
            dt,
        )
    {
        turn = if look.invert_y { Vec2::new(moved.x, -moved.y) } else { moved };
    }

    let Some(kept) = directed.shots.get_mut(&shot) else {
        return;
    };
    kept.idle = if turn == Vec2::ZERO { kept.idle + dt } else { 0.0 };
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

/// Brings the live shot's Third Person in or out by what its Zoom Action says this frame, the
/// wheel counted where `mouse` says: up, its distance times [`ZOOM_STEP`] for each line, or each
/// tenth of a second a stick is held all the way, inside its limits.
fn zoom_by_input(world: &mut World, shot: Entity, mouse: bool, dt: f32) {
    let Some(third) = world.get::<ThirdPerson>(shot).copied() else {
        return;
    };
    let Some((moved, kind)) =
        action_input(world, third.zoom_action, mouse, 1.0, ZOOM_STEPS_A_SECOND, dt)
    else {
        return;
    };
    // A wheel and a stick are two numbers, up the second; a trigger or two keys one.
    let steps = if kind == ActionType::Vector2 { moved.y } else { moved.x };
    if steps == 0.0 || !steps.is_finite() {
        return;
    }
    let (near, far) = third.limits();
    let distance = (third.reach() * ZOOM_STEP.powf(steps)).clamp(near, far);
    if let Some(mut third) = world.get_mut::<ThirdPerson>(shot)
        && third.distance != distance
    {
        third.distance = distance;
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

/// Where `shot` puts a camera this frame, `dt` seconds after the last, which is written to its own
/// transform where something moves it, and its Look Control's angles where something other than
/// the player turned it; what it keeps from frame to frame in `kept`.
fn pose_of(
    world: &mut World,
    shot: Entity,
    settings: &CameraShot,
    kept: &mut Shot,
    dt: f32,
) -> Pose {
    let worked = work_out(world, shot, settings, kept, dt);
    if let Some((yaw, pitch)) = worked.look
        && let Some(mut control) = world.get_mut::<LookControl>(shot)
        && (control.yaw != yaw || control.pitch != pitch)
    {
        control.yaw = yaw;
        control.pitch = pitch;
    }
    // Written only where something moves it, so a shot placed by hand stays as it was placed.
    if worked.moves {
        place(world, shot, worked.pose.at, worked.pose.turn);
    }
    worked.pose
}

/// What working out a shot's pose comes to: the pose, and what follows from it.
#[derive(Clone, Copy, Debug)]
struct Worked {
    pose: Pose,
    /// The yaw and pitch its Look Control follows, where something other than the player turned
    /// the view: a target it looks at, or a swing back behind the one it follows.
    look: Option<(f32, f32)>,
    /// Whether something moves it, so its own transform says where the view is.
    moves: bool,
}

/// Where `shot` puts a camera this frame, `dt` seconds after the last, what it keeps from frame to
/// frame in `kept`; nothing of the world written.
fn work_out(
    world: &World,
    shot: Entity,
    settings: &CameraShot,
    kept: &mut Shot,
    dt: f32,
) -> Worked {
    let own = own_pose(world, shot, settings.field_of_view);
    let third = world
        .get::<ThirdPerson>(shot)
        .copied()
        .and_then(|third| target_pose(world, third.target).map(|target| (third, target)));
    if let Some((third, target)) = third {
        return third_person(world, shot, &third, target, kept, dt, own.fov);
    }
    kept.pivot = None;
    kept.reach = Vec2::ONE;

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
    let mut follows = None;
    let turn = if let Some(toward) = look_at.filter(|toward| toward.length_squared() > 1e-8) {
        let turn = Transform::IDENTITY.looking_to(toward, Vec3::Y).rotation;
        // Its Look Control follows, so the view stays where it is when the target goes.
        if let Some(look) = look {
            let (yaw, pitch) = angles_of(turn);
            let (low, high) = look.limits();
            follows = Some((yaw, pitch.clamp(low, high)));
        }
        turn
    } else if let Some(look) = look {
        look.rotation()
    } else if let Some((_, turn)) = eyes {
        turn
    } else {
        own.turn
    };

    Worked {
        pose: Pose { at, turn, fov: own.fov },
        look: follows,
        moves: eyes.is_some() || look_at.is_some() || look.is_some(),
    }
}

/// Where the Third Person shot `shot` puts a camera this frame, seeing `fov` radians, behind its
/// target, which is at `target_at` turned by `target_turn`; see the module's notes.
fn third_person(
    world: &World,
    shot: Entity,
    third: &ThirdPerson,
    (target_at, target_turn): (Vec3, Quat),
    kept: &mut Shot,
    dt: f32,
    fov: f32,
) -> Worked {
    // Another target, a player spawned again or another to follow, starts the view behind it, not
    // flying over from the last one's; a smooth move to it is a second shot blended to.
    if kept.followed != third.target {
        kept.followed = third.target;
        kept.pivot = None;
        kept.reach = Vec2::ONE;
    }
    let wanted = target_at + third.pivot_offset;
    let pivot = kept.pivot.map_or(wanted, |was| {
        was.lerp(wanted, crate::camera_follow::caught_up(dt, third.follow_lag))
    });
    kept.pivot = Some(pivot);

    // Which way the view looks across: its Look Control's, toward what it is locked on, swinging
    // back behind the target once the player has let it be, or behind the target with no control.
    let look = world.get::<LookControl>(shot).copied();
    let lock = world
        .get::<LookAtTarget>(shot)
        .copied()
        .and_then(|look_at| target_pose(world, look_at.target).map(|(at, _)| at + look_at.offset));
    let (behind, _) = angles_of(target_turn);
    let mut yaw = look.map_or(behind, |look| look.yaw);
    let pitch = look.map_or(0.0, |look| look.pitch);
    let across = lock
        .map(|lock| lock - pivot)
        .filter(|toward| Vec2::new(toward.x, toward.z).length() > 1e-3);
    if let Some(toward) = across {
        yaw = (-toward.x).atan2(-toward.z).to_degrees();
    } else if lock.is_none()
        && look.is_some()
        && third.recenter_after > 0.0
        && kept.idle >= third.recenter_after
    {
        let along = crate::camera_follow::caught_up(dt, RECENTER_SECONDS);
        yaw = wrapped(yaw + wrapped(behind - yaw) * along);
    }

    let orbit = Quat::from_euler(EulerRot::YXZ, yaw.to_radians(), pitch.to_radians(), 0.0);
    let shoulder = orbit * Vec3::X * if third.shoulder.is_finite() { third.shoulder } else { 0.0 };
    let back = orbit * Vec3::Z * third.reach();
    let walls = third
        .avoid_walls
        .then(|| world.get_resource::<Colliders>().and_then(|known| known.chosen("", false)))
        .flatten();
    let radius = if third.wall_radius.is_finite() { third.wall_radius.max(0.0) } else { 0.0 };
    let room = |from: Vec3, by: Vec3| {
        walls.map_or(1.0, |provider| room_along(provider, from, by, radius, third.wall_layers))
    };
    kept.reach.x = pulled(kept.reach.x, room(pivot, shoulder), dt);
    let shouldered = pivot + shoulder * kept.reach.x;
    kept.reach.y = pulled(kept.reach.y, room(shouldered, back), dt);
    let at = shouldered + back * kept.reach.y;

    // Locked on, it looks between the player and what the player is locked on.
    let turn = lock
        .map(|lock| (pivot + lock) * 0.5 - at)
        .filter(|toward| toward.length_squared() > 1e-8)
        .map_or(orbit, |toward| Transform::IDENTITY.looking_to(toward, Vec3::Y).rotation);
    Worked {
        pose: Pose { at, turn, fov },
        // Its Look Control follows, so the view stays where it is when the lock or the swing ends.
        look: look.map(|look| (yaw, look.pitch)),
        moves: true,
    }
}

/// How much of the move from `from` by `by` a ball `radius` wide makes before `provider`'s
/// colliders on `layers` stop it, from 0 to 1.
fn room_along(provider: &ColliderProvider, from: Vec3, by: Vec3, radius: f32, layers: u32) -> f32 {
    let length = by.length_squared();
    if length < 1e-12 {
        return 1.0;
    }
    let mut hit = [ColliderHit::default()];
    let cast = ColliderCast { from: from.to_array(), to: (from + by).to_array(), radius };
    provider.cast(&[cast], layers, &mut hit);
    if hit[0].met != 1 {
        return 1.0;
    }
    // Where its middle stopped, which the provider leaves clear of the wall, rather than how far
    // along it met it.
    let made = (Vec3::from_array(hit[0].point) - from).dot(by) / length;
    if made.is_finite() { made.clamp(0.0, 1.0) } else { 0.0 }
}

/// How much of a length walls leave a view this frame, `dt` seconds after it had `was`, where they
/// leave `room`: all of it at once where less, and going back out slowly where more.
fn pulled(was: f32, room: f32, dt: f32) -> f32 {
    if room <= was {
        room
    } else {
        was + (room - was) * crate::camera_follow::caught_up(dt, WALL_EASE_OUT)
    }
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
/// whatever it is under, and where it is drawn, with everything under it.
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

    let mut placing = world.entity_mut(entity);
    if let Some(mut transform) = placing.get_mut::<Transform>()
        && (transform.translation != local.translation || transform.rotation != local.rotation)
    {
        transform.translation = local.translation;
        transform.rotation = local.rotation;
    }
    if let Some(mut global) = placing.get_mut::<GlobalTransform>()
        && *global != drawn
    {
        *global = drawn;
    }
    carry_down(world, entity, Carry::Moved);
}

/// How [`carry_down`] writes what is under an entity.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Carry {
    /// Moved before Bevy works out frusta: marked changed, so it works out a camera's under it.
    Moved,
    /// Shown through a shot: marked changed for nothing, and a camera's frustum worked out here.
    Shown,
    /// Put back after Bevy worked out frusta: marked changed, and a camera's frustum worked out here.
    PutBack,
}

/// Carries `entity`'s place down to everything under it, as Bevy's propagation does
/// (bevy_transform 0.20.1, `src/systems.rs:451`), for an entity moved after that ran: a gun or a
/// second camera held under a directed camera is drawn with it this frame, not where it was the
/// frame before.
pub(crate) fn carry_down(world: &mut World, entity: Entity, carry: Carry) {
    let Some(above) = world.get::<GlobalTransform>(entity).copied() else {
        return;
    };
    let mut index = 0;
    while let Some(child) =
        world.get::<Children>(entity).and_then(|children| children.get(index).copied())
    {
        index += 1;
        let Some(local) = world.get::<Transform>(child).copied() else {
            continue;
        };
        let drawn = above.mul_transform(local);
        let Ok(mut under) = world.get_entity_mut(child) else {
            continue;
        };
        if let Some(mut global) = under.get_mut::<GlobalTransform>() {
            match carry {
                Carry::Shown => *global.bypass_change_detection() = drawn,
                Carry::Moved | Carry::PutBack => {
                    global.set_if_neq(drawn);
                }
            }
        }
        if carry != Carry::Moved
            && let Some(projection) = under.get::<Projection>().cloned()
            && let Some(mut frustum) = under.get_mut::<Frustum>()
        {
            let worked = projection.compute_frustum(&drawn);
            match carry {
                Carry::Shown => *frustum.bypass_change_detection() = worked,
                Carry::Moved | Carry::PutBack => *frustum = worked,
            }
        }
        carry_down(world, child, carry);
    }
}
