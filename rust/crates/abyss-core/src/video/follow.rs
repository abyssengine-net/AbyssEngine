//! Sounds played along with a video: each Audio Source whose Video names a Video Player, and each
//! sound a game's code added to one. Each is heard from where the video is, less where in the video
//! it starts: started as the video reaches its start, held as the video is held, started again
//! where the video goes as it is sought or loops, and stopped as it stops.
//!
//! A clip plays on the engine's audio as any sound does, at the video's speed, so it keeps in step
//! by itself; where it does not - its clip slow to start, a hitch - it is started again where the
//! video is once it is more than [`DRIFT`] out.

use std::collections::HashMap;

use bevy_ecs::prelude::*;

use super::player::{VideoState, Videos};
use crate::audio::{
    AudioRequests, AudioSource, ClipRef, Control, Place, PlayOptions, Sound, SoundState, options_of,
};
use crate::game::{GameMode, GamePlay};

/// How far a sound may be from where the video is, in seconds, before it is started again there:
/// more than a few of the audio's blocks, so it is not started again and again.
const DRIFT: f64 = 0.08;

/// A sound played along with a video.
pub(crate) struct Follower {
    /// The Video Player it plays along with.
    player: Entity,
    clip: ClipRef,
    /// The clip an Audio Source names, as its field holds it; zero for a sound code added.
    named: [u64; 2],
    place: Place,
    options: PlayOptions,
    /// Where in the video its clip starts, in seconds.
    start: f64,
    sound: Option<Sound>,
    /// The seek and lap of the video it was last started in, and whether its clip was heard to its
    /// end there.
    at: Option<(u32, u32)>,
    over: bool,
    held: bool,
    /// The video's speed its sound was last told.
    speed: f64,
}

impl Follower {
    fn new(player: Entity, clip: ClipRef, place: Place, options: PlayOptions, start: f64) -> Self {
        Self {
            player,
            clip,
            named: [0; 2],
            place,
            options,
            start,
            sound: None,
            at: None,
            over: false,
            held: false,
            speed: 1.0,
        }
    }

    /// The sound the Audio Source on `entity` plays along with the video of `player`.
    fn of(player: Entity, entity: Entity, source: &AudioSource) -> Self {
        let clip = ClipRef::File(crate::audio::file_of(source.clip));
        let start = f64::from(source.video_start);
        Self {
            named: source.clip,
            ..Self::new(player, clip, Place::On(entity), options_of(source), start)
        }
    }

    /// Plays along with the video of `player` as `source` says now. Another player or clip is
    /// heard from where its video is; louder or softer at once, as an Audio Source's own sound is;
    /// anything else that places it, its bus or how it falls off, by starting it again there.
    fn settle(&mut self, player: Entity, source: &AudioSource, requests: &AudioRequests) {
        let options = options_of(source);
        if self.player != player || self.named != source.clip {
            self.stop(requests);
            self.at = None;
            self.player = player;
            self.named = source.clip;
            self.clip = ClipRef::File(crate::audio::file_of(source.clip));
        } else if self.options != options {
            let louder = PlayOptions { volume: self.options.volume, ..options };
            match self.sound {
                Some(sound) if louder == self.options => {
                    requests.control(sound, Control::Volume(options.volume, 0.0));
                }
                _ => self.stop(requests),
            }
        }
        self.options = options;
        self.start = f64::from(source.video_start);
    }

    fn stop(&mut self, requests: &AudioRequests) {
        if let Some(sound) = self.sound.take() {
            requests.control(sound, Control::Stop(0.0));
        }
        self.held = false;
    }

    /// Starts its clip `from` seconds into it, at the video's `speed`.
    fn play(&mut self, requests: &AudioRequests, from: f64, speed: f64) {
        self.stop(requests);
        let options = PlayOptions {
            start: from.max(0.0) as f32,
            pitch: speed as f32,
            looped: false,
            ..self.options
        };
        let sound = requests.play(self.clip.clone(), self.place, options);
        requests.watch(sound);
        self.sound = Some(sound);
        self.speed = speed;
    }
}

/// Every sound played along with a video: the Audio Sources', by their entities, and those a
/// game's code added, by the numbers it was given.
#[derive(Resource, Default)]
pub struct Followers {
    sources: HashMap<Entity, Follower>,
    added: HashMap<u64, Follower>,
    next: u64,
}

impl Followers {
    /// Plays `clip` along with the video of `player`, from `place` as `options` say, its clip
    /// starting `start` seconds into the video: what number it is, to take it away by.
    pub(crate) fn add(
        &mut self,
        player: Entity,
        clip: ClipRef,
        place: Place,
        options: PlayOptions,
        start: f64,
    ) -> u64 {
        self.next += 1;
        self.added.insert(self.next, Follower::new(player, clip, place, options, start));
        self.next
    }

    /// Takes away the sound numbered `number`, stopping it; whether there was one.
    pub(crate) fn remove(&mut self, number: u64, requests: &AudioRequests) -> bool {
        self.added.remove(&number).map(|mut follower| follower.stop(requests)).is_some()
    }
}

/// Keeps every sound played along with a video where the video is; see the module's notes.
#[allow(clippy::needless_pass_by_value, reason = "a system's resources")]
pub(crate) fn follow_videos(
    videos: Res<Videos>,
    mut followers: ResMut<Followers>,
    requests: Option<Res<AudioRequests>>,
    play: Option<Res<GamePlay>>,
    sources: Query<(Entity, &AudioSource)>,
) {
    let Some(requests) = requests else {
        return;
    };
    let mode = play.map_or(GameMode::Playing, |play| play.mode());
    let followers = &mut *followers;
    if mode == GameMode::Editing {
        // The engine's audio stops every sound as play stops.
        followers.sources.clear();
        followers.added.clear();
        return;
    }

    // Each Audio Source with a clip that names a Video Player follows it, as it says now.
    for (entity, source) in &sources {
        let Some(player) = (source.video != 0 && source.clip != [0; 2])
            .then(|| Entity::try_from_bits(source.video))
            .flatten()
        else {
            if let Some(mut gone) = followers.sources.remove(&entity) {
                gone.stop(&requests);
            }
            continue;
        };
        followers
            .sources
            .entry(entity)
            .or_insert_with(|| Follower::of(player, entity, source))
            .settle(player, source, &requests);
    }
    let gone: Vec<Entity> =
        followers.sources.keys().copied().filter(|entity| !sources.contains(*entity)).collect();
    for entity in gone {
        if let Some(mut follower) = followers.sources.remove(&entity) {
            follower.stop(&requests);
        }
    }

    for follower in followers.sources.values_mut().chain(followers.added.values_mut()) {
        follow(follower, &videos, &requests);
    }
}

/// Keeps `follower` where its video is.
fn follow(follower: &mut Follower, videos: &Videos, requests: &AudioRequests) {
    let Some(playback) = videos.playing.get(&follower.player) else {
        follower.stop(requests);
        follower.at = None;
        return;
    };
    let clock = playback.clock();
    if clock.state == VideoState::Ended {
        follower.stop(requests);
        return;
    }
    // A seek, or a lap: heard from where the video went.
    if follower.at != Some((clock.seek, clock.lap)) {
        follower.stop(requests);
        follower.at = Some((clock.seek, clock.lap));
        follower.over = false;
    }
    if clock.state == VideoState::Paused {
        if let (Some(sound), false) = (follower.sound, follower.held) {
            requests.control(sound, Control::Pause(0.0));
            follower.held = true;
        }
        return;
    }
    if follower.held {
        if let Some(sound) = follower.sound {
            requests.control(sound, Control::Resume(0.0));
        }
        follower.held = false;
    }
    if let Some(sound) = follower.sound
        && (clock.speed - follower.speed).abs() > 1e-6
    {
        requests.control(sound, Control::Pitch(clock.speed as f32, 0.0));
        follower.speed = clock.speed;
    }
    let from = clock.time - follower.start;
    if !clock.started || from < 0.0 || follower.over {
        return;
    }
    let Some(sound) = follower.sound else {
        follower.play(requests, from, clock.speed);
        return;
    };
    match requests.state(sound) {
        // Heard to its end in this lap: not again until the video goes back or loops.
        SoundState::Stopped => {
            follower.sound = None;
            follower.over = true;
        }
        SoundState::Playing => {
            let heard = requests.position(sound);
            if heard.is_some_and(|heard| (heard - from).abs() > DRIFT) {
                follower.play(requests, from, clock.speed);
            }
        }
        SoundState::Waiting | SoundState::Paused => {}
    }
}

#[cfg(test)]
mod tests;
