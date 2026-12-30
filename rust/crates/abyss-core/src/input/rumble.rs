//! A gamepad's motors, shaken as the game asks.
//!
//! The game says how strong and for how long ([`GameRumble::rumble`]), as often as every frame, and
//! the engine tells each gamepad only what changed: Bevy plays every request it is given at once,
//! two that overlap adding up (bevy_gilrs 0.20.1, `src/rumble.rs:41-43`), so a rumble asked again
//! each frame must not be sent each frame. Each gamepad is sent the rumble once, and again only as
//! its strengths change, or as the one sent is near its end while the game asked for longer.
//!
//! Gilrs shakes gamepads on Windows and Linux, where the gamepad's device file must be writable
//! (gilrs 0.11.2, `README.md:82-84`); on macOS and the web it shakes none, and on Android and iOS
//! the engine reads no gamepads ([`crate::window`]).

use core::time::Duration;

use bevy_ecs::entity::Entity;
use bevy_ecs::message::MessageWriter;
use bevy_ecs::query::With;
use bevy_ecs::resource::Resource;
use bevy_ecs::system::{Query, Res, ResMut};
use bevy_input::gamepad::{Gamepad, GamepadRumbleIntensity, GamepadRumbleRequest};
use bevy_time::{Real, Time};

use super::actions::InputActions;

/// How long before a rumble sent ends it is sent again, where the game asked for longer since: a
/// rumble asked for each frame is sent this often rather than each frame.
const LEAD: Duration = Duration::from_millis(100);

/// The motors' strengths, zero to one, until when by the real clock.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Shake {
    strong: f32,
    weak: f32,
    until: Duration,
}

/// What the game asked its gamepads' motors to do, and what each gamepad was last sent.
#[derive(Resource, Default)]
pub struct GameRumble {
    /// None while they are to be still.
    asked: Option<Shake>,
    sent: Vec<(Entity, Shake)>,
}

impl GameRumble {
    /// Asks every gamepad's motors to shake at `strong` and `weak`, zero to one, for `seconds` of
    /// real time from `now`, in place of what they did. Asked again at the same strengths, they
    /// shake until the later end; at zero both, they stop.
    pub fn rumble(&mut self, strong: f32, weak: f32, seconds: f32, now: Duration) {
        let strong = if strong.is_finite() { strong.clamp(0.0, 1.0) } else { 0.0 };
        let weak = if weak.is_finite() { weak.clamp(0.0, 1.0) } else { 0.0 };
        if strong == 0.0 && weak == 0.0 || seconds.is_nan() || seconds <= 0.0 {
            self.asked = None;
            return;
        }
        let until =
            now.saturating_add(Duration::try_from_secs_f32(seconds).unwrap_or(Duration::MAX));
        self.asked = Some(match self.asked {
            Some(asked) if asked.strong == strong && asked.weak == weak && asked.until > now => {
                Shake { until: asked.until.max(until), ..asked }
            }
            _ => Shake { strong, weak, until },
        });
    }

    /// Stops every gamepad's motors.
    pub fn stop(&mut self) {
        self.asked = None;
    }
}

/// Sends each gamepad what changed of what the game asked of its motors; stops them while the game
/// has no gamepads, as while an editor edits it rather than plays it.
pub(crate) fn shake_pads(
    mut rumble: ResMut<GameRumble>,
    pads: Query<Entity, With<Gamepad>>,
    actions: Option<Res<InputActions>>,
    time: Option<Res<Time<Real>>>,
    mut requests: MessageWriter<GamepadRumbleRequest>,
) {
    let now = time.map_or(Duration::ZERO, |time| time.elapsed());
    let rumble = &mut *rumble;
    if actions.is_some_and(|actions| !actions.gate().pads) {
        rumble.asked = None;
    }
    let asked = rumble.asked.filter(|asked| asked.until > now);
    if asked.is_none() {
        rumble.asked = None;
    }
    rumble.sent.retain(|(pad, _)| pads.contains(*pad));
    for pad in &pads {
        let sent = rumble.sent.iter().position(|(sent, _)| *sent == pad);
        let running = sent.map(|at| rumble.sent[at].1).filter(|sent| sent.until > now);
        let Some(asked) = asked else {
            if running.is_some() {
                requests.write(GamepadRumbleRequest::Stop { gamepad: pad });
            }
            if let Some(at) = sent {
                rumble.sent.swap_remove(at);
            }
            continue;
        };
        if let Some(running) = running {
            let same = running.strong == asked.strong && running.weak == asked.weak;
            if same && (asked.until <= running.until || running.until - now > LEAD) {
                continue;
            }
            requests.write(GamepadRumbleRequest::Stop { gamepad: pad });
        }
        requests.write(GamepadRumbleRequest::Add {
            gamepad: pad,
            duration: asked.until - now,
            intensity: GamepadRumbleIntensity {
                strong_motor: asked.strong,
                weak_motor: asked.weak,
            },
        });
        match sent {
            Some(at) => rumble.sent[at].1 = asked,
            None => rumble.sent.push((pad, asked)),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn shook(rumble: &GameRumble) -> Option<(f32, f32, u128)> {
        rumble.asked.map(|asked| (asked.strong, asked.weak, asked.until.as_millis()))
    }

    #[test]
    fn a_rumble_asked_again_at_the_same_strengths_lasts_to_the_later_end() {
        let mut rumble = GameRumble::default();
        rumble.rumble(1.0, 0.5, 0.2, Duration::from_secs(10));
        rumble.rumble(1.0, 0.5, 0.2, Duration::from_millis(10_050));
        assert_eq!(shook(&rumble), Some((1.0, 0.5, 10_250)));
        // A shorter one asked again keeps the end it had.
        rumble.rumble(1.0, 0.5, 0.05, Duration::from_millis(10_060));
        assert_eq!(shook(&rumble), Some((1.0, 0.5, 10_250)));
        // Other strengths replace it.
        rumble.rumble(0.3, 0.0, 0.05, Duration::from_millis(10_060));
        assert_eq!(shook(&rumble), Some((0.3, 0.0, 10_110)));
    }

    /// What a frame sent the gamepads: each request, in order.
    fn sent(world: &mut crate::world::AbyssWorld) -> Vec<String> {
        world.update_bevy().unwrap();
        let requests =
            world.bevy_world().resource::<bevy_ecs::message::Messages<GamepadRumbleRequest>>();
        requests
            .iter_current_update_messages()
            .map(|request| match request {
                GamepadRumbleRequest::Add { intensity, .. } => {
                    format!("add {} {}", intensity.strong_motor, intensity.weak_motor)
                }
                GamepadRumbleRequest::Stop { .. } => "stop".to_owned(),
            })
            .collect()
    }

    /// A gamepad is sent a rumble once, however often the game asks for it, and again as its
    /// strengths change; it is stopped as the game stops it or has no gamepads, as while an editor
    /// edits it. A player after the first has no gamepads to shake.
    #[test]
    fn a_gamepad_is_sent_a_rumble_once_and_again_as_it_changes() {
        let mut world = crate::world::AbyssWorld::new();
        crate::input::actions::inject_pad(world.bevy_world_mut(), None);
        assert!(sent(&mut world).is_empty());

        world.rumble(0, 1.0, 0.5, 5.0).unwrap();
        assert_eq!(sent(&mut world), ["add 1 0.5"]);
        world.rumble(0, 1.0, 0.5, 5.0).unwrap();
        assert!(sent(&mut world).is_empty(), "asked again");
        world.rumble(0, 0.25, 0.0, 5.0).unwrap();
        assert_eq!(sent(&mut world), ["stop", "add 0.25 0"]);
        world.rumble(1, 1.0, 1.0, 5.0).unwrap();
        assert!(sent(&mut world).is_empty(), "player 1's");

        world.stop_rumble(0).unwrap();
        assert_eq!(sent(&mut world), ["stop"]);
        assert!(sent(&mut world).is_empty());

        world.rumble(0, 1.0, 0.0, 5.0).unwrap();
        assert_eq!(sent(&mut world), ["add 1 0"]);
        let gate = crate::input::actions::InputGate { pads: false, ..Default::default() };
        world.bevy_world_mut().resource_mut::<InputActions>().set_gate(gate);
        assert_eq!(sent(&mut world), ["stop"]);
        world.rumble(0, 1.0, 0.0, 5.0).unwrap();
        assert!(sent(&mut world).is_empty(), "no gamepads the game's");
    }

    #[test]
    fn a_rumble_of_nothing_stops_the_motors() {
        let mut rumble = GameRumble::default();
        rumble.rumble(1.0, 1.0, 1.0, Duration::ZERO);
        rumble.rumble(0.0, 0.0, 1.0, Duration::ZERO);
        assert_eq!(shook(&rumble), None);
        rumble.rumble(2.0, f32::NAN, 1.0, Duration::ZERO);
        assert_eq!(shook(&rumble), Some((1.0, 0.0, 1_000)));
        rumble.rumble(1.0, 0.0, f32::NAN, Duration::ZERO);
        assert_eq!(shook(&rumble), None);
    }
}
