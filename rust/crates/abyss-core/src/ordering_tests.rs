//! The engine's own Bevy systems, on the executor that runs several at once.
//!
//! Bevy's multi-threaded executor runs two systems in either order, or at once, unless something
//! orders them, so two of the engine's systems that touch the same data must say which goes first.
//! Under the executor that ran one at a time they ran in one fixed order whether they said so or
//! not, and a system added later could come to rely on it without anybody noticing.

use bevy_app::App;
use bevy_ecs::schedule::Schedules;
use bevy_ecs::world::Mut;

use crate::render::RenderSpec;
use crate::world::{AbyssWorld, WorldSetup};

/// Every pair of systems in `app`'s schedules, its sub-apps' included, that conflict over data
/// with nothing ordering them, and that `asked` says yes to by their names:
/// `schedule: a / b on [what]`.
fn unordered(app: &mut App, asked: impl Fn(&str, &str) -> bool) -> Vec<String> {
    let mut found = Vec::new();
    let mut gather = |world: &mut bevy_ecs::world::World| {
        world.resource_scope(|world, schedules: Mut<Schedules>| {
            for (label, schedule) in schedules.iter() {
                // Named through the schedule as it runs: once built, its systems are there rather
                // than in its graph.
                let Ok(systems) = schedule.systems() else {
                    continue;
                };
                let names: bevy_platform::collections::HashMap<_, String> =
                    systems.map(|(key, system)| (key, system.name().to_string())).collect();
                for (a, b, on) in &schedule.graph().conflicting_systems().0 {
                    let (Some(a), Some(b)) = (names.get(a), names.get(b)) else {
                        continue;
                    };
                    if asked(a, b) {
                        let on: Vec<String> = on
                            .iter()
                            .map(|id| {
                                world
                                    .components()
                                    .get_name(*id)
                                    .map_or_else(|| format!("{id:?}"), |name| name.to_string())
                            })
                            .collect();
                        found.push(format!("{label:?}: {a} / {b} on [{}]", on.join(", ")));
                    }
                }
            }
        });
    };
    gather(app.world_mut());
    let labels: Vec<_> = app.sub_apps().sub_apps.keys().copied().collect();
    for label in labels {
        gather(app.sub_app_mut(label).world_mut());
    }
    found.sort();
    found
}

/// A world with assets and painting, run a frame so its schedules are built: no two
/// of the engine's own systems in them conflict over data without saying which goes first.
#[test]
fn the_engine_s_systems_say_which_goes_first_where_they_share_data() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.enable_painting().unwrap();
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();

    // The engine's own: a Bevy system of an engine type, `Assets<..>::asset_events`, is named for
    // Bevy's crate first.
    let found = unordered(world.app_mut().unwrap(), |a, b| {
        a.starts_with("abyss_core") && b.starts_with("abyss_core")
    });
    assert!(found.is_empty(), "{} unordered:\n{}", found.len(), found.join("\n"));
}

/// A world that renders, run a frame so its schedules are built: each of the engine's systems that
/// moves a camera goes before Bevy fits a directional light's shadows to where the camera is, so
/// the shadows near a moving camera are not fitted to where it was.
#[test]
fn cameras_move_before_shadows_are_fitted_to_them() {
    let mut world = AbyssWorld::with(&WorldSetup {
        rendering: Some(RenderSpec { gpu: false, ..Default::default() }),
        ..Default::default()
    })
    .expect("no window, and no GPU");
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();

    let moves = |name: &str| {
        ["abyss_core::camera_shots::", "abyss_core::camera_follow::"]
            .iter()
            .any(|module| name.starts_with(module))
    };
    let fits = |name: &str| name.ends_with("build_directional_light_cascades");
    let found =
        unordered(world.app_mut().unwrap(), |a, b| (moves(a) && fits(b)) || (moves(b) && fits(a)));
    assert!(found.is_empty(), "{} unordered:\n{}", found.len(), found.join("\n"));
}
