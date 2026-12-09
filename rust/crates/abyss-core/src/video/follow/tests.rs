use bevy_ecs::system::RunSystemOnce;

use super::*;
use crate::audio::Sound;

/// A world with an entity to play along with, and an Audio Source naming it with a clip.
fn world() -> (World, Entity, AudioSource) {
    let mut world = World::new();
    world.init_resource::<Videos>();
    world.init_resource::<Followers>();
    world.init_resource::<AudioRequests>();
    let player = world.spawn_empty().id();
    let source = AudioSource { clip: [7, 9], video: player.to_bits(), ..AudioSource::default() };
    (world, player, source)
}

/// A sound asked for, which is asked things until it is over.
fn sounding(requests: &AudioRequests) -> Sound {
    let clip = ClipRef::Path("voice.ogg".into());
    let sound = requests.play(clip, Place::Nowhere, PlayOptions::default());
    requests.take_controls();
    sound
}

/// An Audio Source made louder or softer while its sound plays along is heard so at once, from
/// where it is; one on another bus, or another clip, is started again where its video is.
#[test]
fn a_source_changed_as_it_plays_along_is_heard_as_it_says() {
    let (world, player, source) = world();
    let requests = world.resource::<AudioRequests>();
    let mut follower = Follower::of(player, player, &source);
    let first = sounding(requests);
    follower.sound = Some(first);
    follower.at = Some((1, 0));

    follower.settle(player, &source, requests);
    assert!(requests.take_controls().is_empty(), "nothing changed, nothing is asked");

    let softer = AudioSource { volume: 0.25, ..source };
    follower.settle(player, &softer, requests);
    assert_eq!(requests.take_controls(), [(first, Control::Volume(0.25, 0.0))]);
    assert_eq!(follower.sound, Some(first));

    let muted = AudioSource { mute: true, ..softer };
    follower.settle(player, &muted, requests);
    assert_eq!(requests.take_controls(), [(first, Control::Volume(0.0, 0.0))]);

    let elsewhere = AudioSource { output: 42, ..muted };
    follower.settle(player, &elsewhere, requests);
    assert_eq!(requests.take_controls(), [(first, Control::Stop(0.0))]);
    assert_eq!(follower.sound, None);
    assert_eq!(follower.at, Some((1, 0)), "started again where its video is, in the same run");

    let second = sounding(requests);
    follower.sound = Some(second);
    let other = AudioSource { clip: [8, 9], ..elsewhere };
    follower.settle(player, &other, requests);
    assert_eq!(requests.take_controls(), [(second, Control::Stop(0.0))]);
    assert_eq!((follower.sound, follower.at, follower.named), (None, None, [8, 9]));
}

/// An Audio Source plays along with a video only with a clip to play: one without, or one that
/// names no player, follows nothing, and one that stops naming its player stops following it.
#[test]
fn a_source_plays_along_only_with_a_clip_and_a_player() {
    let (mut world, _, source) = world();
    let silent = world.spawn(AudioSource { clip: [0; 2], ..source }).id();
    let plain = world.spawn(AudioSource { video: 0, ..source }).id();
    let along = world.spawn(source).id();

    world.run_system_once(follow_videos).expect("the system runs");
    let followers = world.resource::<Followers>();
    assert!(followers.sources.contains_key(&along));
    assert!(!followers.sources.contains_key(&silent));
    assert!(!followers.sources.contains_key(&plain));

    world.entity_mut(along).insert(AudioSource { video: 0, ..source });
    world.run_system_once(follow_videos).expect("the system runs");
    assert!(world.resource::<Followers>().sources.is_empty());
}
