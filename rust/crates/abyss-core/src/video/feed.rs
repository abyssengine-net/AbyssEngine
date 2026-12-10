//! A video's decoder at work, on a thread of its own: it reads a few pictures ahead of what is
//! shown and half a second of each sound track that is heard, and hands them over as they come.
//!
//! # Seeking
//!
//! A decoder can start only at a key picture, which the pictures after it are made from, so a
//! seek lands at or before where it asks. What comes before that is decoded and passed over: of
//! the pictures, all but the last before the time asked, which is what shows there; of the sound,
//! every sample before it. A seek is numbered, and what follows it carries its number, so what was
//! already on its way from before it is told apart and dropped.
//!
//! # Looping
//!
//! A video that loops is sought to its start at its end, by the thread, without a pause; each
//! time round is a lap, and what it decodes carries its lap's number, so the main thread knows a
//! picture of the next lap from a late one of this.
//!
//! # Its sound
//!
//! Each sound track heard is written into a ring of its own, which the engine's audio reads as it
//! plays; one not heard is not decoded. A seek comes with new rings, so nothing from before it is
//! heard.
//!
//! # In a browser
//!
//! A page has one thread, and its decoders answer later, between frames. So there the decoder's
//! side runs a few steps each frame, as the player asks what was told, and goes on only with what
//! its decoder has ready (`Decoder::picture_ready`, `Decoder::sound_ready`).

use std::collections::VecDeque;
#[cfg(not(target_arch = "wasm32"))]
use std::sync::Arc;
use std::sync::Mutex;
#[cfg(not(target_arch = "wasm32"))]
use std::sync::atomic::{AtomicBool, Ordering};
#[cfg(not(target_arch = "wasm32"))]
use std::sync::mpsc::RecvTimeoutError;
use std::sync::mpsc::{self, Receiver, Sender, SyncSender, TrySendError};
#[cfg(not(target_arch = "wasm32"))]
use std::thread::JoinHandle;
#[cfg(not(target_arch = "wasm32"))]
use std::time::Duration;

use super::{Decoder, Picture, Run, SoundTrack, VideoSource};

/// Pictures decoded ahead of what is shown, waiting to be.
pub(crate) const PICTURES_AHEAD: usize = 4;

/// How long the thread waits for something to do when it has nothing, in milliseconds: well
/// under a picture's time.
#[cfg(not(target_arch = "wasm32"))]
const IDLE: u64 = 2;

/// The most steps a browser's decoding side takes in a frame: enough to hand over every picture
/// ahead and a run of each sound track, which take a step each.
#[cfg(target_arch = "wasm32")]
const STEPS: usize = 32;

/// A picture on its way to being shown: the seek it follows and the lap it is of.
#[derive(Debug)]
pub(crate) struct Decoded {
    pub(crate) picture: Picture,
    pub(crate) seek: u32,
    pub(crate) lap: u32,
}

/// What the thread tells as it goes.
#[derive(Debug)]
#[cfg_attr(not(feature = "audio"), allow(dead_code, reason = "laps are counted for a video heard"))]
pub(crate) enum Told {
    /// The file is open: each of its sound tracks in the file's order, none for one the platform
    /// does not decode.
    Opened { tracks: Vec<Option<SoundTrack>> },
    /// It could not be opened or decoded, and the thread has stopped: why.
    Failed(String),
    /// Everything up to the end of the lap numbered `lap` was handed over, after the seek numbered
    /// `seek`; a video that does not loop has nothing more until it is sought.
    Ended { seek: u32, lap: u32 },
    /// The sound track the clock follows ([`Feed::start`]'s `clock`) began a lap after `frames`
    /// frames of the lap before, after the seek numbered `seek`.
    Lapped { seek: u32, frames: u64 },
}

/// Where a sound track's samples go: the engine's audio reads them from the other end.
pub(crate) type Ring = rtrb::Producer<f32>;

enum Asked {
    /// Go to `to` seconds from the start, as the seek numbered `seek`, writing each heard sound
    /// track into its new ring from there, the one numbered `clock` having its laps told.
    Seek { to: f64, seek: u32, rings: Vec<Option<Ring>>, clock: Option<usize> },
    /// Loop at the end, or not.
    Loop(bool),
}

/// A video being decoded, from the main thread's side. Dropped, its thread stops.
pub(crate) struct Feed {
    asked: Sender<Asked>,
    /// Kept behind locks, so a feed is shared as a resource of the world is; only the main thread
    /// takes them.
    pictures: Mutex<Receiver<Decoded>>,
    told: Mutex<Receiver<Told>>,
    #[cfg(not(target_arch = "wasm32"))]
    stop: Arc<AtomicBool>,
    #[cfg(not(target_arch = "wasm32"))]
    thread: Option<JoinHandle<()>>,
    /// In a browser: the decoder's side and what it is asked, run a few steps each frame; none
    /// once it has stopped.
    #[cfg(target_arch = "wasm32")]
    worker: Mutex<Option<(Worker, Receiver<Asked>)>>,
}

impl Feed {
    /// Starts decoding the video at `source` from its start, its sound tracks having `channels` each
    /// as the file says; each sound track that has a ring in `rings` is decoded into it, and the
    /// one numbered `clock`, where there is one, has its laps told. Loops where `looping`.
    pub(crate) fn start(
        source: VideoSource,
        channels: Vec<u16>,
        rings: Vec<Option<Ring>>,
        clock: Option<usize>,
        looping: bool,
    ) -> Self {
        let (asked, asks) = mpsc::channel();
        let (sender, pictures) = mpsc::sync_channel(PICTURES_AHEAD);
        let (teller, told) = mpsc::channel();
        #[cfg(target_arch = "wasm32")]
        {
            let worker = Worker::open(&source, &channels, rings, clock, looping, sender, teller);
            Self {
                asked,
                pictures: Mutex::new(pictures),
                told: Mutex::new(told),
                worker: Mutex::new(worker.map(|worker| (worker, asks))),
            }
        }
        #[cfg(not(target_arch = "wasm32"))]
        Self::spawn(
            (source, channels, rings, clock, looping),
            (asked, asks),
            (sender, pictures),
            (teller, told),
        )
    }

    /// Starts the thread that decodes the video, as [`Self::start`] says, with the channels it is
    /// asked, hands pictures over and tells by.
    #[cfg(not(target_arch = "wasm32"))]
    #[allow(clippy::type_complexity, reason = "the feed's parts, each made once by start")]
    fn spawn(
        (source, channels, rings, clock, looping): (
            VideoSource,
            Vec<u16>,
            Vec<Option<Ring>>,
            Option<usize>,
            bool,
        ),
        (asked, asks): (Sender<Asked>, Receiver<Asked>),
        (sender, pictures): (SyncSender<Decoded>, Receiver<Decoded>),
        (teller, told): (Sender<Told>, Receiver<Told>),
    ) -> Self {
        let stop = Arc::new(AtomicBool::new(false));
        let stopping = stop.clone();
        let thread = std::thread::Builder::new()
            .name("abyss video decoder".into())
            .spawn(move || {
                let Some(mut worker) =
                    Worker::open(&source, &channels, rings, clock, looping, sender, teller)
                else {
                    return;
                };
                worker.run(&asks, &stopping);
            })
            .ok();
        Self { asked, pictures: Mutex::new(pictures), told: Mutex::new(told), stop, thread }
    }

    /// Goes to `to` seconds from the start as the seek numbered `seek`, each heard sound track
    /// into its new ring, the one numbered `clock` having its laps told.
    pub(crate) fn seek(&self, to: f64, seek: u32, rings: Vec<Option<Ring>>, clock: Option<usize>) {
        let _ = self.asked.send(Asked::Seek { to, seek, rings, clock });
    }

    /// The next picture handed over, where one is waiting.
    ///
    /// # Errors
    ///
    /// Where none is waiting, or the thread has stopped.
    pub(crate) fn next_picture(&self) -> Result<Decoded, mpsc::TryRecvError> {
        self.pictures.lock().map_err(|_| mpsc::TryRecvError::Disconnected)?.try_recv()
    }

    /// The next thing the thread told, where it told one. In a browser, the decoder's side takes
    /// its steps for the frame first.
    pub(crate) fn next_told(&self) -> Option<Told> {
        #[cfg(target_arch = "wasm32")]
        self.pump();
        self.told.lock().ok()?.try_recv().ok()
    }

    /// In a browser: the decoder's side does what it was asked and hands over what its decoder has
    /// ready, a few steps; stopped where it fails, as the thread elsewhere.
    #[cfg(target_arch = "wasm32")]
    fn pump(&self) {
        let Ok(mut worker) = self.worker.lock() else {
            return;
        };
        let Some((working, asks)) = worker.as_mut() else {
            return;
        };
        for _ in 0..STEPS {
            match working.step(asks) {
                Ok(true) => {}
                Ok(false) => break,
                Err(()) => {
                    *worker = None;
                    break;
                }
            }
        }
    }

    /// Loops at the end from now, or not.
    pub(crate) fn set_looping(&self, looping: bool) {
        let _ = self.asked.send(Asked::Loop(looping));
    }
}

#[cfg(not(target_arch = "wasm32"))]
impl Drop for Feed {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
        if let Some(thread) = self.thread.take() {
            let _ = thread.join();
        }
    }
}

/// A sound track as the thread reads it.
struct Track {
    /// Whether the platform decodes it.
    decoded: bool,
    ring: Option<Ring>,
    /// Samples a frame.
    channels: usize,
    /// Frames a second.
    rate: f64,
    /// What was decoded and did not fit the ring yet.
    leftover: Vec<f32>,
    ended: bool,
    /// Frames written this lap.
    frames: u64,
}

impl Track {
    /// Starts its lap again, into `ring` where it is given one.
    fn restart(&mut self, ring: Option<Option<Ring>>) {
        if let Some(ring) = ring {
            self.ring = ring.filter(|_| self.decoded);
            self.leftover.clear();
        }
        self.ended = self.ring.is_none();
        self.frames = 0;
    }
}

/// The thread's side: the decoder and where it is.
struct Worker {
    decoder: Decoder,
    pictures: SyncSender<Decoded>,
    told: Sender<Told>,
    tracks: Vec<Track>,
    clock: Option<usize>,
    looping: bool,
    seek: u32,
    lap: u32,
    /// Where the last seek asked to go, until a lap starts again.
    target: Option<f64>,
    /// Whether pictures are still passed over to reach the seek's target.
    seeking_picture: bool,
    /// The last picture before the seek's target so far: what shows there.
    held: Option<Picture>,
    /// Pictures decoded and not handed over yet, for want of room.
    waiting: VecDeque<Decoded>,
    picture_ended: bool,
    ended_told: bool,
}

impl Worker {
    fn open(
        source: &VideoSource,
        channels: &[u16],
        rings: Vec<Option<Ring>>,
        clock: Option<usize>,
        looping: bool,
        pictures: SyncSender<Decoded>,
        told: Sender<Told>,
    ) -> Option<Self> {
        let decoder = match Decoder::open(source, channels) {
            Ok(decoder) => decoder,
            Err(why) => {
                let _ = told.send(Told::Failed(why));
                return None;
            }
        };
        let sound_tracks = decoder.sound_tracks();
        let size = decoder.picture_size();
        let _ = told.send(Told::Opened { tracks: sound_tracks.clone() });
        let mut rings = rings.into_iter();
        let tracks = sound_tracks
            .iter()
            .map(|track| {
                let mut made = Track {
                    decoded: track.is_some(),
                    ring: None,
                    channels: track.map_or(1, |track| usize::from(track.channels.max(1))),
                    rate: track.map_or(48_000.0, |track| f64::from(track.rate.max(1))),
                    leftover: Vec::new(),
                    ended: true,
                    frames: 0,
                };
                made.restart(Some(rings.next().flatten()));
                made
            })
            .collect();
        Some(Self {
            decoder,
            pictures,
            told,
            tracks,
            clock,
            looping,
            seek: 0,
            lap: 0,
            target: None,
            seeking_picture: false,
            held: None,
            waiting: VecDeque::new(),
            picture_ended: size.is_none(),
            ended_told: false,
        })
    }

    #[cfg(not(target_arch = "wasm32"))]
    fn run(&mut self, asks: &Receiver<Asked>, stop: &AtomicBool) {
        while !stop.load(Ordering::Relaxed) {
            let Ok(worked) = self.step(asks) else {
                return;
            };
            if !worked {
                // Nothing to do until what is shown and heard makes room, or a seek.
                match asks.recv_timeout(Duration::from_millis(IDLE)) {
                    Ok(asked) => {
                        if self.ask(asked).is_err() {
                            return;
                        }
                    }
                    Err(RecvTimeoutError::Timeout) => {}
                    Err(RecvTimeoutError::Disconnected) => return,
                }
            }
        }
    }

    /// Does all the main thread asked, then decodes and hands over what there is room for: whether
    /// it did anything. An error stops it, told why.
    fn step(&mut self, asks: &Receiver<Asked>) -> Result<bool, ()> {
        let mut worked = false;
        loop {
            match asks.try_recv() {
                Ok(asked) => {
                    self.ask(asked)?;
                    worked = true;
                }
                Err(mpsc::TryRecvError::Empty) => break,
                Err(mpsc::TryRecvError::Disconnected) => return Err(()),
            }
        }
        Ok(self.work()? | worked)
    }

    /// Does what the main thread asked. An error stops the thread, told why.
    fn ask(&mut self, asked: Asked) -> Result<(), ()> {
        match asked {
            Asked::Seek { to, seek, rings, clock } => {
                self.seek_to(to)?;
                self.clock = clock;
                self.seek = seek;
                self.lap = 0;
                self.target = Some(to);
                self.seeking_picture = true;
                self.waiting.clear();
                let mut rings = rings.into_iter();
                for track in &mut self.tracks {
                    track.restart(Some(rings.next().flatten()));
                }
            }
            Asked::Loop(looping) => self.looping = looping,
        }
        Ok(())
    }

    fn seek_to(&mut self, to: f64) -> Result<(), ()> {
        self.decoder.seek(to).map_err(|why| {
            let _ = self.told.send(Told::Failed(why));
        })?;
        self.held = None;
        self.picture_ended = self.decoder.picture_size().is_none();
        self.ended_told = false;
        Ok(())
    }

    /// Decodes and hands over what there is room for: whether it did anything.
    fn work(&mut self) -> Result<bool, ()> {
        let mut worked = self.work_pictures()?;
        worked |= self.work_sound()?;

        // The end of a lap: everything decoded and handed over.
        let sound_ended = self.tracks.iter().all(|track| track.ended && track.leftover.is_empty());
        if self.picture_ended && self.waiting.is_empty() && self.held.is_none() && sound_ended {
            if self.looping {
                self.seek_to(0.0)?;
                let frames =
                    self.clock.and_then(|clock| self.tracks.get(clock)).map(|clock| clock.frames);
                self.lap += 1;
                if let Some(frames) = frames {
                    let _ = self.told.send(Told::Lapped { seek: self.seek, frames });
                }
                self.target = None;
                self.seeking_picture = false;
                for track in &mut self.tracks {
                    track.restart(None);
                }
                worked = true;
            } else if !self.ended_told {
                let _ = self.told.send(Told::Ended { seek: self.seek, lap: self.lap });
                self.ended_told = true;
            }
        }
        Ok(worked)
    }

    fn work_pictures(&mut self) -> Result<bool, ()> {
        if let Some(decoded) = self.waiting.pop_front() {
            return match self.pictures.try_send(decoded) {
                Ok(()) => Ok(true),
                Err(TrySendError::Full(decoded)) => {
                    self.waiting.push_front(decoded);
                    Ok(false)
                }
                Err(TrySendError::Disconnected(_)) => Err(()),
            };
        }
        if self.picture_ended {
            return Ok(false);
        }
        #[cfg(target_arch = "wasm32")]
        if !self.decoder.picture_ready() {
            return Ok(false);
        }
        let (seek, lap) = (self.seek, self.lap);
        match self.decoder.picture() {
            Err(why) => {
                let _ = self.told.send(Told::Failed(why));
                return Err(());
            }
            Ok(None) => {
                self.picture_ended = true;
                // The last picture before where a seek asked, past which there is none.
                if let Some(picture) = self.held.take() {
                    self.waiting.push_back(Decoded { picture, seek, lap });
                }
            }
            Ok(Some(picture)) => match self.target {
                Some(to) if self.seeking_picture && picture.time <= to + 1e-4 => {
                    self.held = Some(picture);
                }
                _ => {
                    self.seeking_picture = false;
                    if let Some(before) = self.held.take() {
                        self.waiting.push_back(Decoded { picture: before, seek, lap });
                    }
                    self.waiting.push_back(Decoded { picture, seek, lap });
                }
            },
        }
        Ok(true)
    }

    fn work_sound(&mut self) -> Result<bool, ()> {
        let mut worked = false;
        for (index, track) in self.tracks.iter_mut().enumerate() {
            // A track decoded to its end and written out, of a video that does not loop: its ring
            // let go of, so its sound hears it is over rather than waiting for more.
            if track.ended && track.leftover.is_empty() && !self.looping {
                track.ring = None;
            }
            let Some(ring) = &mut track.ring else {
                continue;
            };
            if !track.leftover.is_empty() {
                let written = write_into(ring, &track.leftover);
                if written > 0 {
                    track.leftover.drain(..written);
                    track.frames += (written / track.channels) as u64;
                    worked = true;
                }
                continue;
            }
            // Read ahead while the ring is less than half full.
            if track.ended || ring.slots() < ring.buffer().capacity() / 2 {
                continue;
            }
            #[cfg(target_arch = "wasm32")]
            if !self.decoder.sound_ready(index) {
                continue;
            }
            worked = true;
            match self.decoder.sound(index) {
                Err(why) => {
                    let _ = self.told.send(Told::Failed(why));
                    return Err(());
                }
                Ok(None) => track.ended = true,
                Ok(Some(run)) => {
                    let mut samples = from(run, self.target, track.channels, track.rate);
                    let written = write_into(ring, &samples);
                    track.frames += (written / track.channels) as u64;
                    samples.drain(..written);
                    track.leftover = samples;
                }
            }
        }
        Ok(worked)
    }
}

/// Writes as much of `samples` into `ring` as it has room for: how many samples.
fn write_into(ring: &mut Ring, samples: &[f32]) -> usize {
    let room = ring.slots().min(samples.len());
    if room == 0 {
        return 0;
    }
    match ring.write_chunk_uninit(room) {
        Ok(chunk) => chunk.fill_from_iter(samples[..room].iter().copied()),
        Err(_) => 0,
    }
}

/// A run's samples from where a seek asked to go on, `channels` a frame at `rate` frames a second:
/// none of a run that ends before it, and the rest of one it falls within.
fn from(run: Run, target: Option<f64>, channels: usize, rate: f64) -> Vec<f32> {
    let Some(to) = target else {
        return run.samples;
    };
    let frames = run.samples.len() / channels;
    let skip = ((to - run.time) * rate).round();
    if skip <= 0.0 {
        return run.samples;
    }
    let skip = (skip as usize).min(frames);
    run.samples[skip * channels..].to_vec()
}

#[cfg(all(test, windows, feature = "editor"))]
mod tests;
