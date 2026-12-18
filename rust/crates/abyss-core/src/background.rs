//! Whether the game is in the background: on a phone, another app in front of it or its screen
//! off.
//!
//! The platform says so through winit's `suspended` and `resumed`, which `bevy_winit` passes on as
//! an [`AppLifecycle`] message (bevy_winit 0.20.1, `src/state.rs:515-519`, `:551-621`). Going to
//! the background, the app is updated once more, the message in that update, and then not again
//! until it comes back: a game's last frame before the system may stop it, and the one a game is
//! told in, as it reads [`in_background`] in its frame (`GameApplication.InBackground` on the C#
//! side). Coming back, the message arrives in the first update again.
//!
//! On a computer a game keeps playing behind other windows, and winit says neither; in a browser,
//! a hidden tab has no frames to be told in. So only a phone's game is ever in the background.

use bevy_app::{App, First};
use bevy_ecs::message::MessageReader;
use bevy_ecs::resource::Resource;
use bevy_ecs::system::ResMut;
use bevy_ecs::world::World;
use bevy_window::AppLifecycle;

/// Whether the game is in the background, as the platform last said.
#[derive(Resource, Debug, Default, Clone, Copy, PartialEq, Eq)]
pub struct InBackground(pub bool);

/// Follows the platform's word on the app with a window. After `WindowPlugin`, whose message it reads.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<InBackground>();

    // In `First`, so the frame the message comes in - the last before the app is stopped - is the
    // one a game's code, in `Update`, hears it in.
    app.add_systems(First, follow);
}

/// Whether the game is in the background: false for a world with no window, which none says.
pub fn in_background(world: &World) -> bool {
    world.get_resource::<InBackground>().is_some_and(|background| background.0)
}

fn follow(mut lifecycle: MessageReader<AppLifecycle>, mut background: ResMut<InBackground>) {
    for each in lifecycle.read() {
        // Idle is before the app first runs, which is in front.
        background.0 = matches!(each, AppLifecycle::WillSuspend | AppLifecycle::Suspended);
    }
}

#[cfg(test)]
mod tests {
    use bevy_ecs::message::Messages;

    use super::*;

    fn app() -> App {
        let mut app = App::new();
        app.add_message::<AppLifecycle>();
        install(&mut app);
        app
    }

    fn say(app: &mut App, lifecycle: AppLifecycle) {
        app.world_mut().resource_mut::<Messages<AppLifecycle>>().write(lifecycle);
    }

    /// The update the platform says the app is going in is the one that reads it in the
    /// background, and coming back the one after it is in front again.
    #[test]
    fn the_update_a_lifecycle_change_comes_in_reads_it() {
        let mut app = app();
        app.update();
        assert!(!in_background(app.world()));

        say(&mut app, AppLifecycle::Suspended);
        app.update();
        assert!(in_background(app.world()));

        say(&mut app, AppLifecycle::Running);
        app.update();
        assert!(!in_background(app.world()));
    }

    /// Both ways the platform says it is going are the background, and both ways it is coming
    /// back are the front.
    #[test]
    fn going_and_coming_back_are_read_either_way_they_are_said() {
        let mut app = app();
        say(&mut app, AppLifecycle::WillSuspend);
        app.update();
        assert!(in_background(app.world()));

        say(&mut app, AppLifecycle::WillResume);
        app.update();
        assert!(!in_background(app.world()));
    }

    /// Several messages in one update leave what the last said.
    #[test]
    fn the_last_word_of_an_update_stands() {
        let mut app = app();
        say(&mut app, AppLifecycle::WillSuspend);
        say(&mut app, AppLifecycle::Suspended);
        say(&mut app, AppLifecycle::WillResume);
        app.update();
        assert!(!in_background(app.world()));
    }

    /// A world with no window has nothing to say it is in the background.
    #[test]
    fn a_world_without_the_resource_is_in_front() {
        assert!(!in_background(&World::new()));
    }
}
