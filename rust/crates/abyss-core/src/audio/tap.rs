//! What a video being recorded hears of the game: its track's sound, copied as Kira mixes it.
//!
//! An effect, the last on the game's track ([`TapBuilder`]): Kira runs a track's effects on all it
//! has mixed - every sound of the game's and every bus under it - before the track's own volume
//! (kira 0.12.5, `src/track/sub.rs:203-241`), so the copy is the game's sound whatever the editor's
//! Mute Audio does to what is heard, and none of the editor's own. It copies only while a video
//! is recorded ([`Tap::listen`]), into a queue the audio thread writes and the engine reads
//! without either waiting (`rtrb`); what the queue has no room for is counted, so the video keeps
//! its time with as much silence. Kira tells it the rate it mixes at, as it is made and as the
//! output changes (kira 0.12.5, `src/effect.rs:40-43`), which a game playing through Kira's own
//! output has no other way to know.

use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicU32, AtomicU64, Ordering};

use kira::Frame;
use kira::effect::{Effect, EffectBuilder};
use kira::info::Info;
use rtrb::{Consumer, Producer, RingBuffer};

/// How many frames the queue holds: almost three seconds at 48 kHz, which a frame of the game's
/// reading it each takes a sixtieth of.
const ROOM: usize = 1 << 17;

/// What the effect and the engine share.
struct Shared {
    /// Whether the effect copies.
    listening: AtomicBool,
    /// Frames it had no room for since they were last counted.
    dropped: AtomicU64,
    /// The rate Kira mixes at, in frames a second; 0 until it says.
    rate: AtomicU32,
}

/// Makes the tap's effect, for a track's builder, and the tap the engine reads it by.
pub(crate) struct TapBuilder {
    shared: Arc<Shared>,
    producer: Producer<Frame>,
    consumer: Consumer<Frame>,
}

impl TapBuilder {
    pub(crate) fn new() -> Self {
        let (producer, consumer) = RingBuffer::new(ROOM);
        let shared = Arc::new(Shared {
            listening: AtomicBool::new(false),
            dropped: AtomicU64::new(0),
            rate: AtomicU32::new(0),
        });
        Self { shared, producer, consumer }
    }
}

impl EffectBuilder for TapBuilder {
    type Handle = Tap;

    fn build(self) -> (Box<dyn Effect>, Tap) {
        let effect = TapEffect { shared: self.shared.clone(), producer: self.producer };
        (Box::new(effect), Tap { shared: self.shared, consumer: self.consumer })
    }
}

/// The effect on the audio thread.
struct TapEffect {
    shared: Arc<Shared>,
    producer: Producer<Frame>,
}

impl Effect for TapEffect {
    fn init(&mut self, sample_rate: u32, _internal_buffer_size: usize) {
        self.shared.rate.store(sample_rate, Ordering::Release);
    }

    fn on_change_sample_rate(&mut self, sample_rate: u32) {
        self.shared.rate.store(sample_rate, Ordering::Release);
    }

    fn process(&mut self, input: &mut [Frame], _dt: f64, _info: &Info) {
        if !self.shared.listening.load(Ordering::Acquire) {
            return;
        }
        let mut dropped = 0;
        for frame in input.iter() {
            if self.producer.push(*frame).is_err() {
                dropped += 1;
            }
        }
        if dropped > 0 {
            self.shared.dropped.fetch_add(dropped, Ordering::Relaxed);
        }
    }
}

/// The engine's end of the tap.
pub(crate) struct Tap {
    shared: Arc<Shared>,
    consumer: Consumer<Frame>,
}

impl Tap {
    /// Starts copying the game's sound, from nothing - or stops, forgetting what it had.
    pub(crate) fn listen(&mut self, on: bool) {
        self.shared.listening.store(false, Ordering::Release);
        while self.consumer.pop().is_ok() {}
        self.shared.dropped.store(0, Ordering::Relaxed);
        self.shared.listening.store(on, Ordering::Release);
    }

    /// The rate Kira mixes the game's sound at, in frames a second, once it has said.
    #[cfg_attr(
        all(feature = "editor", not(target_arch = "wasm32")),
        allow(dead_code, reason = "the editor's own output says its rate")
    )]
    pub(crate) fn rate(&self) -> Option<u32> {
        Some(self.shared.rate.load(Ordering::Acquire)).filter(|&rate| rate > 0)
    }

    /// Adds what it has copied since it was last read to `out`, two channels a frame, and as much
    /// silence after as it had no room for, so the sound keeps its length; what it added is how
    /// many frames.
    pub(crate) fn take(&mut self, out: &mut Vec<[f32; 2]>) -> usize {
        let before = out.len();
        let dropped = self.shared.dropped.swap(0, Ordering::Relaxed);
        while let Ok(frame) = self.consumer.pop() {
            out.push([frame.left, frame.right]);
        }
        #[allow(clippy::cast_possible_truncation, reason = "at most a few seconds of frames")]
        out.extend(core::iter::repeat_n([0.0; 2], dropped as usize));
        out.len() - before
    }
}
