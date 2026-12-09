//! A video's sound: its heard tracks as one of Kira's sounds, each read from the ring its decoder
//! writes into (`super::feed`), at its own volume, mixed into what Kira asks for.
//!
//! # One sound, every track
//!
//! The tracks are mixed in one sound, so they are heard in step to the sample: each frame Kira asks
//! for takes the same time from every track. Where any track's ring has not the samples for a
//! frame - its decoder is behind - the sound gives silence and takes nothing until it has, rather
//! than let the tracks drift apart; a track whose decoder is done, its ring let go of, is heard as
//! silence from its end.
//!
//! # The video's clock
//!
//! How far through the clock track - the first heard - the sound has played is the video's time
//! (`super::player`): the picture shown follows what is heard, so it stays in step with it however
//! the sound is held, slowed or paused.
//!
//! # On the audio thread
//!
//! Kira asks for frames on its own thread, which must not wait or let go of memory: what the main
//! thread says - volumes, pause, rate - is atomics, new rings after a seek come through a ring of
//! their own, and the rings they replace go back the same way to be let go of on the main thread.

use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicU32, AtomicU64, Ordering};

use kira::Frame;
use kira::info::Info;
use kira::sound::{Sound, SoundData};

/// A sound track's samples, from its decoder.
pub(crate) type Reading = rtrb::Consumer<f32>;

/// What the main thread and the sound share.
pub(crate) struct Shared {
    /// Each track's volume, as an `f32`'s bits, in the file's order: zero muted.
    volumes: Box<[AtomicU32]>,
    /// How loud the whole of it is, as an `f32`'s bits: the player's volume, zero muted.
    volume: AtomicU32,
    /// How fast it plays, as an `f64`'s bits: its speed and the game's time scale.
    rate: AtomicU64,
    paused: AtomicBool,
    stopped: AtomicBool,
    /// How far through the clock track it has played since the rings of the swap numbered
    /// [`swap`](Self::swap) came, in the track's frames, as an `f64`'s bits.
    played: AtomicU64,
    swap: AtomicU32,
    /// Whether every track is done and heard to its end.
    finished: AtomicBool,
}

impl Shared {
    /// How far through the clock track it has played since the rings of which swap came.
    pub(crate) fn played(&self) -> (u32, f64) {
        // The swap first: one read before its rings came reads as the swap before.
        let swap = self.swap.load(Ordering::Acquire);
        (swap, f64::from_bits(self.played.load(Ordering::Acquire)))
    }

    /// Whether every track is done and heard to its end.
    pub(crate) fn finished(&self) -> bool {
        self.finished.load(Ordering::Acquire)
    }

    /// Makes the track at `track` this loud, from zero, silent.
    pub(crate) fn set_volume(&self, track: usize, volume: f32) {
        if let Some(held) = self.volumes.get(track) {
            held.store(volume.max(0.0).to_bits(), Ordering::Relaxed);
        }
    }
}

/// New rings for every track, from a seek: none for one not heard.
pub(crate) struct Swap {
    pub(crate) number: u32,
    pub(crate) rings: Vec<Option<(Reading, u16, u32)>>,
}

/// The player's side of a video's sound: new rings after a seek, and what it shares with it.
pub(crate) struct VideoSoundHandle {
    pub(crate) shared: Arc<Shared>,
    /// Its rings' ends behind locks, so a player is shared as a resource of the world is; only
    /// the main thread takes them.
    swaps: std::sync::Mutex<rtrb::Producer<Swap>>,
    /// Rings the sound let go of, to be dropped here.
    let_go: std::sync::Mutex<rtrb::Consumer<Vec<Option<Reader>>>>,
}

impl VideoSoundHandle {
    /// Gives the sound new rings, from a seek numbered `number`.
    pub(crate) fn swap(&mut self, number: u32, rings: Vec<Option<(Reading, u16, u32)>>) {
        if let Ok(mut swaps) = self.swaps.lock() {
            let _ = swaps.push(Swap { number, rings });
        }
        self.let_go_of();
    }

    /// Drops what the sound let go of.
    pub(crate) fn let_go_of(&mut self) {
        if let Ok(mut let_go) = self.let_go.lock() {
            while let_go.pop().is_ok() {}
        }
    }
}

/// The engine's audio's side of a video's sound, as it holds any sound it plays: held, let go,
/// stopped, how loud and how fast.
pub(crate) struct VideoControl {
    shared: Arc<Shared>,
}

impl VideoControl {
    pub(crate) fn pause(&self) {
        self.shared.paused.store(true, Ordering::Relaxed);
    }

    pub(crate) fn resume(&self) {
        self.shared.paused.store(false, Ordering::Relaxed);
    }

    pub(crate) fn stop(&self) {
        self.shared.stopped.store(true, Ordering::Relaxed);
    }

    pub(crate) fn is_paused(&self) -> bool {
        self.shared.paused.load(Ordering::Relaxed)
    }

    pub(crate) fn is_stopped(&self) -> bool {
        self.shared.stopped.load(Ordering::Relaxed)
    }

    /// Makes the whole of it this loud, from zero, silent.
    pub(crate) fn set_volume(&self, volume: f32) {
        self.shared.volume.store(volume.max(0.0).to_bits(), Ordering::Relaxed);
    }

    /// Makes it play this fast: its speed and the game's time scale.
    pub(crate) fn set_rate(&self, rate: f64) {
        self.shared.rate.store(rate.max(0.0).to_bits(), Ordering::Relaxed);
    }
}

/// What a playing video's sound is made of, given to Kira to play.
pub(crate) struct VideoSoundData {
    sound: VideoSound,
}

impl VideoSoundData {
    /// A sound of a track for each of `rings`, each heard with its ring - its samples, its
    /// channels and its rate - the first heard the clock, at `volumes` each; and the player's side
    /// of it.
    pub(crate) fn new(
        rings: Vec<Option<(Reading, u16, u32)>>,
        volumes: &[f32],
    ) -> (Self, VideoSoundHandle) {
        let shared = Arc::new(Shared {
            volumes: (0..rings.len())
                .map(|track| AtomicU32::new(volumes.get(track).copied().unwrap_or(1.0).to_bits()))
                .collect(),
            volume: AtomicU32::new(1.0f32.to_bits()),
            rate: AtomicU64::new(1.0f64.to_bits()),
            paused: AtomicBool::new(false),
            stopped: AtomicBool::new(false),
            played: AtomicU64::new(0.0f64.to_bits()),
            swap: AtomicU32::new(0),
            finished: AtomicBool::new(false),
        });
        let (swaps, swapped) = rtrb::RingBuffer::new(4);
        let (letting_go, let_go) = rtrb::RingBuffer::new(4);
        let sound =
            VideoSound { shared: shared.clone(), readers: readers(rings), swapped, letting_go };
        (
            Self { sound },
            VideoSoundHandle {
                shared,
                swaps: std::sync::Mutex::new(swaps),
                let_go: std::sync::Mutex::new(let_go),
            },
        )
    }
}

/// A video's sound on its way to the engine's audio, through a request that is cloned and
/// printed as requests are: taken out once, as it starts.
#[derive(Clone)]
pub(crate) struct VideoSoundCell(Arc<std::sync::Mutex<Option<VideoSoundData>>>);

impl VideoSoundCell {
    pub(crate) fn new(data: VideoSoundData) -> Self {
        Self(Arc::new(std::sync::Mutex::new(Some(data))))
    }

    /// The sound, the first time; none after.
    pub(crate) fn take(&self) -> Option<VideoSoundData> {
        self.0.lock().ok()?.take()
    }
}

impl std::fmt::Debug for VideoSoundCell {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("a video's sound")
    }
}

impl SoundData for VideoSoundData {
    type Error = std::convert::Infallible;
    type Handle = VideoControl;

    fn into_sound(self) -> Result<(Box<dyn Sound>, Self::Handle), Self::Error> {
        let control = VideoControl { shared: self.sound.shared.clone() };
        Ok((Box::new(self.sound), control))
    }
}

/// A track as the sound reads it: two frames of it, between which the one heard now is, and how far
/// between them.
pub(crate) struct Reader {
    ring: Reading,
    channels: usize,
    rate: f64,
    before: [f32; 2],
    after: [f32; 2],
    /// How far from `before` to `after` it is, from zero to one.
    between: f64,
    /// Whether `before` and `after` are read.
    primed: bool,
    /// Frames passed since its ring came.
    passed: f64,
}

impl Reader {
    /// The next frame of its ring, as two channels: a mono track heard in both, a stereo one as it
    /// is, one of more channels by its first two.
    fn next(&mut self) -> Option<[f32; 2]> {
        let chunk = self.ring.read_chunk(self.channels).ok()?;
        let (first, second) = chunk.as_slices();
        let sample =
            |at: usize| if at < first.len() { first[at] } else { second[at - first.len()] };
        let frame = if self.channels == 1 { [sample(0); 2] } else { [sample(0), sample(1)] };
        chunk.commit_all();
        Some(frame)
    }

    /// Whether its ring has the frames it needs to move on by `step` frames.
    fn can_move(&self, step: f64) -> bool {
        let needed = if self.primed { (self.between + step).floor() as usize } else { 2 };
        self.ring.slots() >= needed * self.channels
    }

    /// Whether it is done: its decoder let go of its ring, which it read to its end.
    fn done(&self) -> bool {
        self.ring.is_abandoned() && self.ring.slots() < self.channels
    }

    fn heard(&self) -> [f32; 2] {
        let between = self.between as f32;
        [
            self.before[0] + (self.after[0] - self.before[0]) * between,
            self.before[1] + (self.after[1] - self.before[1]) * between,
        ]
    }

    /// Moves on by `step` frames, as [`can_move`](Self::can_move) said it can.
    fn move_on(&mut self, step: f64) {
        if !self.primed {
            self.before = self.next().unwrap_or_default();
            self.after = self.next().unwrap_or_default();
            self.primed = true;
            return;
        }
        self.between += step;
        while self.between >= 1.0 {
            self.before = self.after;
            self.after = self.next().unwrap_or(self.after);
            self.between -= 1.0;
            self.passed += 1.0;
        }
    }
}

fn readers(rings: Vec<Option<(Reading, u16, u32)>>) -> Vec<Option<Reader>> {
    rings
        .into_iter()
        .map(|ring| {
            ring.map(|(ring, channels, rate)| Reader {
                ring,
                channels: usize::from(channels.max(1)),
                rate: f64::from(rate.max(1)),
                before: [0.0; 2],
                after: [0.0; 2],
                between: 0.0,
                primed: false,
                passed: 0.0,
            })
        })
        .collect()
}

/// The sound on Kira's thread.
struct VideoSound {
    shared: Arc<Shared>,
    readers: Vec<Option<Reader>>,
    swapped: rtrb::Consumer<Swap>,
    letting_go: rtrb::Producer<Vec<Option<Reader>>>,
}

impl VideoSound {
    /// The clock track: the first heard.
    fn clock(&self) -> Option<&Reader> {
        self.readers.iter().flatten().next()
    }
}

impl Sound for VideoSound {
    fn on_start_processing(&mut self) {
        while let Ok(swap) = self.swapped.pop() {
            let old = std::mem::replace(&mut self.readers, readers(swap.rings));
            // Back to the main thread to be let go of; kept here, rather than dropped, where there
            // is no room.
            if let Err(rtrb::PushError::Full(old)) = self.letting_go.push(old) {
                std::mem::forget(old);
            }
            self.shared.played.store(0.0f64.to_bits(), Ordering::Release);
            self.shared.swap.store(swap.number, Ordering::Release);
            self.shared.finished.store(false, Ordering::Release);
        }
    }

    fn process(&mut self, out: &mut [Frame], dt: f64, _info: &Info) {
        out.fill(Frame::ZERO);
        if self.shared.paused.load(Ordering::Relaxed) || self.shared.stopped.load(Ordering::Relaxed)
        {
            return;
        }
        let rate = f64::from_bits(self.shared.rate.load(Ordering::Relaxed));
        let whole = f32::from_bits(self.shared.volume.load(Ordering::Relaxed));
        for frame in out.iter_mut() {
            // Every track moves on together, or none does.
            let live = self.readers.iter().flatten().filter(|reader| !reader.done());
            let ready = live.clone().all(|reader| reader.can_move(reader.rate * dt * rate));
            if !ready || live.count() == 0 {
                break;
            }
            let mut mixed = [0.0f32; 2];
            for (track, reader) in self.readers.iter_mut().enumerate() {
                let Some(reader) = reader else {
                    continue;
                };
                if reader.done() {
                    continue;
                }
                reader.move_on(reader.rate * dt * rate);
                let volume = f32::from_bits(self.shared.volumes[track].load(Ordering::Relaxed));
                let heard = reader.heard();
                mixed[0] += heard[0] * volume;
                mixed[1] += heard[1] * volume;
            }
            *frame = Frame { left: mixed[0] * whole, right: mixed[1] * whole };
        }
        if let Some(clock) = self.clock() {
            self.shared.played.store((clock.passed + clock.between).to_bits(), Ordering::Release);
        }
        if self.readers.iter().flatten().all(Reader::done) {
            self.shared.finished.store(true, Ordering::Release);
        }
    }

    fn finished(&self) -> bool {
        self.shared.stopped.load(Ordering::Relaxed)
    }
}

#[cfg(test)]
mod tests;
