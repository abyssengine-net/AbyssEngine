//! The game's clock as the host reads it each frame, and what a project's Time settings say about
//! it.
//!
//! # Three clocks, one of them the game's
//!
//! Bevy keeps three: `Time<Real>`, the time that actually passed; `Time<Virtual>`, the game's,
//! which a pause holds, a scale speeds up or slows down, and a long frame advances by no more than
//! its largest step; and `Time<Fixed>`, which advances in fixed steps behind the game's and runs
//! `FixedUpdate` once per step. A game's C# gets the game's ([`FrameTime::delta`]), and the
//! editor around it the real one ([`FrameTime::unscaled_delta`]), so the editor's own panels keep
//! running while the game is paused or slowed.
//!
//! # What a project says
//!
//! [`TimeSettings`]: the fixed step, how far one frame may advance the game's clock, and how fast
//! it runs. Kept as a resource, so a world given them before its clock exists (a game's, before
//! its loop starts) has them applied to its clocks when it gets them ([`apply`]).

use std::time::Duration;

use bevy_app::{App, FixedFirst};
use bevy_ecs::resource::Resource;
use bevy_ecs::system::ResMut;
use bevy_ecs::world::World;
use bevy_time::{Fixed, Real, Time, Virtual};

use crate::error::{AbyssError, AbyssResult};
use crate::world::AbyssWorld;

/// What a project's Time settings say of the game's clock.
#[derive(Resource, Clone, Copy, Debug, PartialEq)]
pub struct TimeSettings {
    /// Seconds between two of `FixedUpdate`'s steps: a sixtieth of a second unless a project says
    /// otherwise.
    pub fixed_step: f64,
    /// The most a frame may move the game's clock on, in seconds, however long it took: a long
    /// frame is not made up for with a run of fixed steps.
    pub max_delta: f64,
    /// How fast the game's clock runs: 1 as fast as time passes, 0 not at all.
    pub scale: f64,
}

impl TimeSettings {
    /// The shortest fixed step a project can ask for: ten thousand steps a second.
    pub const SHORTEST_STEP: f64 = 0.0001;

    /// The longest fixed step, or largest frame, a project can ask for: a second.
    pub const LONGEST_STEP: f64 = 1.0;

    /// The fastest a project can make its clock run.
    pub const FASTEST: f64 = 100.0;

    /// Whether each number is one a clock can be given: a step between the shortest and the
    /// longest, a frame no shorter than a step, and a scale from 0 to the fastest.
    #[must_use]
    pub fn is_valid(&self) -> bool {
        (Self::SHORTEST_STEP..=Self::LONGEST_STEP).contains(&self.fixed_step)
            && (self.fixed_step..=Self::LONGEST_STEP).contains(&self.max_delta)
            && (0.0..=Self::FASTEST).contains(&self.scale)
    }
}

impl Default for TimeSettings {
    fn default() -> Self {
        Self { fixed_step: 1.0 / 60.0, max_delta: 1.0 / 3.0, scale: 1.0 }
    }
}

/// The game's clock as a frame of the host's sees it, laid out as the ABI hands it over.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct FrameTime {
    /// Seconds of the game's time since it started: since Play, in an editor.
    pub elapsed: f64,
    /// Seconds of the game's time this frame: none while it is paused, scaled, and no more than
    /// the largest step. In a fixed step, the step.
    pub delta: f32,
    /// Seconds that really passed since the previous frame.
    pub unscaled_delta: f32,
    /// How fast the game's clock runs.
    pub scale: f32,
    /// Seconds between two fixed steps.
    pub fixed_delta: f32,
    /// How far the game's clock is past its last fixed step, as a part of a step from 0 to 1: how
    /// far to draw a body between where two steps put it.
    pub fixed_overstep: f32,
    /// 1 where the world has a clock of Bevy's; 0 where it has none, and `delta` is the real time.
    pub clocked: u32,
    /// How many fixed steps the game has taken since it started ([`FixedSteps`]); in a fixed step,
    /// this one's number, counting from 1.
    pub fixed_steps: u64,
}

/// How many fixed steps the game has taken since it started: since Play, in an editor, where it
/// is put back to zero with the clock (`crate::game`'s `restart_clock`).
///
/// Counted as each step begins, in `FixedFirst`, so a step's own systems in `FixedUpdate` read its
/// number. It is the step a server and its players agree on: the same on every machine for the
/// same step, where the clock's seconds are a float that drifts.
#[derive(Resource, Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct FixedSteps(pub u64);

/// Counts the fixed steps, in every world: one with no clock takes none.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<FixedSteps>();
    app.add_systems(FixedFirst, count_step);
}

fn count_step(mut steps: ResMut<FixedSteps>) {
    steps.0 += 1;
}

/// The steps taken, none in a world that counts none.
fn steps_taken(world: &World) -> u64 {
    world.get_resource::<FixedSteps>().map_or(0, |steps| steps.0)
}

/// What this frame of the host's is given: the game's clock as it is in `Update`, and
/// `unscaled_delta`, the real seconds since the frame before, which the host measures.
#[must_use]
pub fn frame_time(world: &World, unscaled_delta: f32) -> FrameTime {
    let Some(clock) = world.get_resource::<Time<Virtual>>() else {
        return FrameTime {
            delta: unscaled_delta,
            unscaled_delta,
            scale: 1.0,
            fixed_delta: fixed_step(world),
            fixed_steps: steps_taken(world),
            ..FrameTime::default()
        };
    };

    let fixed = world.get_resource::<Time<Fixed>>();
    FrameTime {
        elapsed: clock.elapsed_secs_f64(),
        delta: clock.delta_secs(),
        unscaled_delta,
        scale: clock.relative_speed(),
        fixed_delta: fixed
            .map_or_else(|| fixed_step(world), |fixed| fixed.timestep().as_secs_f32()),
        fixed_overstep: fixed.map_or(0.0, Time::<Fixed>::overstep_fraction),
        clocked: 1,
        fixed_steps: steps_taken(world),
    }
}

/// What one fixed step is given: the step as its time, the fixed clock's time since the game
/// started, and the real seconds of the frame it was taken in. Nothing of it is past a step, since
/// a step is taken whole.
#[must_use]
pub fn fixed_time(world: &World) -> FrameTime {
    let unscaled_delta = world.get_resource::<Time<Real>>().map_or(0.0, Time::<Real>::delta_secs);
    let fixed = world.get_resource::<Time<Fixed>>();
    let step = fixed.map_or_else(|| fixed_step(world), |fixed| fixed.timestep().as_secs_f32());
    FrameTime {
        elapsed: fixed.map_or(0.0, Time::<Fixed>::elapsed_secs_f64),
        delta: step,
        unscaled_delta,
        scale: world.get_resource::<Time<Virtual>>().map_or(1.0, Time::<Virtual>::relative_speed),
        fixed_delta: step,
        fixed_overstep: 0.0,
        clocked: u32::from(fixed.is_some()),
        fixed_steps: steps_taken(world),
    }
}

/// The fixed step the settings ask for, for a world with no fixed clock yet to say.
fn fixed_step(world: &World) -> f32 {
    world.get_resource::<TimeSettings>().copied().unwrap_or_default().fixed_step as f32
}

/// Puts the world's Time settings on the clocks it has: what a world given them before it had a
/// clock is given as it gets one. A world with none keeps Bevy's own.
pub fn apply(world: &mut World) {
    let Some(settings) = world.get_resource::<TimeSettings>().copied() else {
        return;
    };

    if let Some(mut clock) = world.get_resource_mut::<Time<Virtual>>() {
        clock.set_max_delta(Duration::from_secs_f64(settings.max_delta));
        clock.set_relative_speed_f64(settings.scale);
    }

    if let Some(mut fixed) = world.get_resource_mut::<Time<Fixed>>() {
        fixed.set_timestep(Duration::from_secs_f64(settings.fixed_step));
    }
}

impl AbyssWorld {
    /// Gives the game's clock what a project's Time settings say: the fixed step, the largest
    /// frame and the scale, on its clocks now and on any it gets later.
    ///
    /// A new step takes effect from the next one; what the fixed clock is already past its last
    /// step is kept.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTimeSettings`] for numbers no clock can be given (see
    /// [`TimeSettings::is_valid`]), and as [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn use_time_settings(&mut self, settings: TimeSettings) -> AbyssResult<()> {
        if !settings.is_valid() {
            return Err(AbyssError::InvalidTimeSettings(format!(
                "time settings out of range: a fixed step of {} s, frames of at most {} s, a scale of {}",
                settings.fixed_step, settings.max_delta, settings.scale
            )));
        }

        let world = self.try_bevy_world_mut()?;
        world.insert_resource(settings);
        apply(world);
        Ok(())
    }

    /// How fast the game's clock runs from now on: 1 as fast as time passes, 0 held. What a game
    /// sets for slow motion; kept by the settings too, so a clock the world gets later runs at it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTimeSettings`] for a scale below 0, above [`TimeSettings::FASTEST`] or
    /// not a number, and as [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn set_time_scale(&mut self, scale: f64) -> AbyssResult<()> {
        if !(0.0..=TimeSettings::FASTEST).contains(&scale) {
            return Err(AbyssError::InvalidTimeSettings(format!(
                "a time scale of {scale}: it runs from 0 to {}",
                TimeSettings::FASTEST
            )));
        }

        let world = self.try_bevy_world_mut()?;
        let mut settings = world.get_resource::<TimeSettings>().copied().unwrap_or_default();
        settings.scale = scale;
        world.insert_resource(settings);
        if let Some(mut clock) = world.get_resource_mut::<Time<Virtual>>() {
            clock.set_relative_speed_f64(scale);
        }

        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use bevy_app::{App, FixedUpdate};
    use bevy_ecs::resource::Resource;
    use bevy_ecs::system::ResMut;
    use bevy_time::{TimePlugin, TimeUpdateStrategy};

    use super::*;

    /// A sixtieth of a second, as a frame of a game at 60 frames a second takes.
    const FRAME: Duration = Duration::from_nanos(16_666_667);

    /// How many fixed steps have been taken.
    #[derive(Resource, Default)]
    struct Steps(u32);

    /// An app whose clock moves on by `frame` every frame, counting its fixed steps.
    fn clocked(frame: Duration) -> App {
        let mut app = App::new();
        app.add_plugins(TimePlugin)
            .insert_resource(TimeUpdateStrategy::ManualDuration(frame))
            .init_resource::<Steps>()
            .add_systems(FixedUpdate, |mut steps: ResMut<Steps>| steps.0 += 1);
        app.update();
        app
    }

    fn steps(app: &App) -> u32 {
        app.world().resource::<Steps>().0
    }

    /// The settings a project starts with: sixty steps a second, frames of a third of a second at
    /// most, at the speed time passes.
    #[test]
    fn a_project_starts_at_sixty_steps_a_second() {
        let settings = TimeSettings::default();
        assert!((settings.fixed_step - 1.0 / 60.0).abs() < 1e-12);
        assert!((settings.max_delta - 1.0 / 3.0).abs() < 1e-12);
        assert!((settings.scale - 1.0).abs() < f64::EPSILON);
        assert!(settings.is_valid());
    }

    /// Bevy's own step is 64 a second; given the settings, the fixed clock steps at sixty, a step
    /// each frame of a sixtieth of a second.
    #[test]
    fn the_settings_step_the_fixed_clock() {
        let mut app = clocked(FRAME);
        apply_settings(&mut app, TimeSettings::default());
        assert_eq!(
            app.world().resource::<Time<Fixed>>().timestep(),
            Duration::from_secs_f64(1.0 / 60.0)
        );

        let before = steps(&app);
        for _ in 0..60 {
            app.update();
        }
        let taken = steps(&app) - before;
        assert!((59..=61).contains(&taken), "{taken} steps in a second");
    }

    /// A long frame moves the game's clock on by no more than the largest step, so it is followed
    /// by as many fixed steps as fit in that, not in the whole frame.
    #[test]
    fn a_long_frame_moves_the_clock_by_the_largest_step_at_most() {
        let mut app = clocked(Duration::from_secs(2));
        apply_settings(
            &mut app,
            TimeSettings { fixed_step: 0.025, max_delta: 0.1, ..TimeSettings::default() },
        );

        let before = steps(&app);
        app.update();
        assert_eq!(app.world().resource::<Time<Virtual>>().delta(), Duration::from_millis(100));
        assert_eq!(steps(&app) - before, 4, "a tenth of a second is four steps");
    }

    /// Scaled, the game's clock and its steps run at the scale; at 0, no step is taken.
    #[test]
    fn the_scale_speeds_the_clock_and_its_steps() {
        let mut world = AbyssWorld::new();
        world
            .app_mut()
            .unwrap()
            .add_plugins(TimePlugin)
            .insert_resource(TimeUpdateStrategy::ManualDuration(FRAME))
            .init_resource::<Steps>()
            .add_systems(FixedUpdate, |mut steps: ResMut<Steps>| steps.0 += 1);
        world.use_time_settings(TimeSettings { scale: 2.0, ..TimeSettings::default() }).unwrap();
        let frames = |world: &mut AbyssWorld, count: u32| {
            for _ in 0..count {
                world.app_mut().unwrap().update();
            }
            world.bevy_world().resource::<Steps>().0
        };

        let before = frames(&mut world, 1);
        let taken = frames(&mut world, 30) - before;
        assert!((59..=61).contains(&taken), "{taken} steps in half a second at double speed");

        world.set_time_scale(0.0).unwrap();
        let held = frames(&mut world, 1);
        assert_eq!(frames(&mut world, 10), held);
        assert!(world.bevy_world().resource::<TimeSettings>().scale.abs() < f64::EPSILON);
    }

    /// What a frame is given: the game's clock, the real time the host measured, and how far past
    /// its last step the fixed clock is; a world with no clock is given the real time as the
    /// game's.
    #[test]
    fn a_frame_is_given_the_game_s_clock() {
        let mut app = clocked(Duration::from_millis(25));
        apply_settings(
            &mut app,
            TimeSettings { fixed_step: 0.02, scale: 0.5, ..TimeSettings::default() },
        );
        app.update();
        app.update();

        let time = frame_time(app.world(), 0.03);
        assert_eq!(time.clocked, 1);
        assert!((time.delta - 0.0125).abs() < 1e-6, "{time:?}");
        assert!((time.unscaled_delta - 0.03).abs() < f32::EPSILON);
        assert!((time.scale - 0.5).abs() < f32::EPSILON);
        assert!((time.fixed_delta - 0.02).abs() < 1e-6);
        let expected = app.world().resource::<Time<Fixed>>().overstep_fraction();
        assert!((time.fixed_overstep - expected).abs() < f32::EPSILON && expected > 0.0);

        let step = fixed_time(app.world());
        assert!((step.delta - 0.02).abs() < 1e-6);
        assert!(step.fixed_overstep.abs() < f32::EPSILON);

        let bare = frame_time(&World::new(), 0.03);
        assert_eq!(bare.clocked, 0);
        assert!((bare.delta - 0.03).abs() < f32::EPSILON);
        assert!((bare.fixed_delta - 1.0 / 60.0).abs() < 1e-6);
    }

    /// Numbers no clock can be given are refused, and nothing changes.
    #[test]
    fn settings_out_of_range_are_refused() {
        let mut world = AbyssWorld::new();
        for wrong in [
            TimeSettings { fixed_step: 0.0, ..TimeSettings::default() },
            TimeSettings { fixed_step: 2.0, max_delta: 2.0, ..TimeSettings::default() },
            TimeSettings { max_delta: 0.001, ..TimeSettings::default() },
            TimeSettings { scale: -1.0, ..TimeSettings::default() },
            TimeSettings { scale: f64::NAN, ..TimeSettings::default() },
        ] {
            assert!(
                matches!(world.use_time_settings(wrong), Err(AbyssError::InvalidTimeSettings(_))),
                "{wrong:?}"
            );
        }
        assert!(matches!(world.set_time_scale(101.0), Err(AbyssError::InvalidTimeSettings(_))));
        assert_eq!(
            world.bevy_world().resource::<TimeSettings>(),
            &TimeSettings::default(),
            "as a world starts"
        );

        let given = TimeSettings { fixed_step: 0.02, ..TimeSettings::default() };
        world.use_time_settings(given).unwrap();
        assert_eq!(world.bevy_world().resource::<TimeSettings>(), &given);
    }

    fn apply_settings(app: &mut App, settings: TimeSettings) {
        app.world_mut().insert_resource(settings);
        apply(app.world_mut());
    }

    /// The fixed steps each step's systems saw, in order.
    #[derive(Resource, Default)]
    struct Numbered(Vec<u64>);

    /// Each fixed step reads its own number, counting from 1, as `FixedUpdate`'s systems and the
    /// host's fixed systems are given it; and a frame reads how many steps were taken.
    #[test]
    fn each_fixed_step_reads_its_own_number() {
        let mut app = clocked(FRAME);
        apply_settings(&mut app, TimeSettings::default());
        install(&mut app);
        app.init_resource::<Numbered>().add_systems(FixedUpdate, |world: &mut World| {
            let number = fixed_time(world).fixed_steps;
            world.resource_mut::<Numbered>().0.push(number);
        });

        for _ in 0..5 {
            app.update();
        }

        let numbered = &app.world().resource::<Numbered>().0;
        let taken = steps(&app) as u64;
        assert!(taken >= 4, "a step a frame of a sixtieth of a second: {taken}");
        assert_eq!(*numbered, (1..=taken).collect::<Vec<_>>(), "one number a step, in order");
        assert_eq!(frame_time(app.world(), 0.0).fixed_steps, taken, "the frame reads them all");
    }

    /// A world that takes no fixed steps - no clock, or none counted - reads none.
    #[test]
    fn a_world_with_no_steps_reads_none() {
        let mut world = World::new();
        assert_eq!(frame_time(&world, 0.016).fixed_steps, 0);
        world.insert_resource(FixedSteps(7));
        assert_eq!((frame_time(&world, 0.016).fixed_steps, fixed_time(&world).fixed_steps), (7, 7));
    }

    /// The record C# reads is laid out as its own is (`GameTimeTests` in Abyss.Core.Tests): the
    /// count last, after the flag, on an eight-byte boundary.
    #[test]
    fn the_record_is_laid_out_as_c_sharp_reads_it() {
        assert_eq!(core::mem::size_of::<FrameTime>(), 40);
        assert_eq!(core::mem::offset_of!(FrameTime, clocked), 28);
        assert_eq!(core::mem::offset_of!(FrameTime, fixed_steps), 32);
    }
}
