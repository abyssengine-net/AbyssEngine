//! The platform's output, as the editor plays sound to it: a stream of cpal's that Kira's renderer
//! fills as the platform asks, and that a video the editor records can take from the platform, so
//! the engine fills the renderer itself a frame of the game's at a time.
//!
//! # Why the editor's own
//!
//! Kira's own cpal backend hands its renderer to the stream it opens and keeps it there (kira
//! 0.12.5, `src/backend/cpal/desktop.rs:140-158`): nothing else can fill it. A video recorded at a
//! steady rate steps the game's clock by a picture's time each frame, however long the frame takes,
//! and its sound has to be made at the same pace — a frame's time of it at every frame — or the
//! two part. So the editor plays to this instead, which keeps the renderer where both can reach it
//! ([`DeviceOutput::render`]) and, while it is stepped, plays what the engine made, a little behind.
//! Kira's
//! [`Backend`] and [`Renderer`] are public for this, as its mock backend uses them
//! (`src/backend/mock.rs`). A game on its own plays to Kira's backend, unchanged.
//!
//! # The stream
//!
//! Opened on the platform's default output, in the format and at the rate it says, on a thread of
//! its own that keeps it, since a stream is not to be moved between threads on every platform.
//! Every half second the thread looks again: a stream that failed, or a default output that is
//! another device now — headphones plugged in — is opened again there, the renderer told of a new
//! rate. With no output at all, it waits for one, playing nothing.
//!
//! # Stepped, and heard
//!
//! What the engine makes while it steps the renderer is queued for the stream to play
//! ([`play_ahead`]): it starts once a twentieth of a second is queued, so the engine making a frame's
//! worth at each frame keeps it fed, and where it runs dry — the machine behind, the game played
//! slower than its clock — it plays silence and waits for a twentieth again rather than crackling.
//! Where more than a quarter of a second is queued, the engine having run ahead, what is older than a
//! twentieth is let go of, so what is heard stays that near to what is drawn.

use std::sync::atomic::{AtomicBool, AtomicU32, Ordering};
use std::sync::{Arc, Mutex, mpsc};
use std::thread::JoinHandle;
use std::time::Duration;

use kira::backend::cpal::cpal;
use kira::backend::{Backend, Renderer};
use rtrb::{Consumer, Producer, RingBuffer};

use cpal::traits::{DeviceTrait, HostTrait, StreamTrait};
use cpal::{Device, FromSample, SampleFormat, SizedSample, Stream, SupportedStreamConfig};

/// How long the thread waits before looking at the output again.
const LOOK_AGAIN: Duration = Duration::from_millis(500);

/// How many frames of what the engine made can be queued for the stream: more than two seconds at
/// 48 kHz, where no more than a quarter of one is kept.
const QUEUED: usize = 1 << 17;

/// What the stream's thread and the engine share.
struct Shared {
    renderer: Mutex<Option<Renderer>>,
    /// Whether the engine fills the renderer.
    stepped: AtomicBool,
    /// Whether what the engine makes while it is stepped is played too, rather than silence.
    heard: AtomicBool,
    /// What the engine made while stepped, for the stream to play: the end the engine writes.
    made: Mutex<Producer<[f32; 2]>>,
    /// The end the stream reads.
    playing: Mutex<Consumer<[f32; 2]>>,
    /// Whether the stream said it failed since it was opened.
    failed: AtomicBool,
    quit: AtomicBool,
    /// The rate the renderer makes frames at.
    rate: AtomicU32,
}

/// The editor's output; see the module's notes.
pub(crate) struct DeviceOutput {
    shared: Arc<Shared>,
    /// The device and its format between `setup` and `start`.
    opening: Option<(Device, SupportedStreamConfig)>,
    thread: Option<JoinHandle<()>>,
}

impl Backend for DeviceOutput {
    type Settings = ();
    type Error = String;

    fn setup((): (), _internal_buffer_size: usize) -> Result<(Self, u32), String> {
        let device = cpal::default_host()
            .default_output_device()
            .ok_or_else(|| "the platform has no output".to_owned())?;
        let config = device.default_output_config().map_err(|error| error.to_string())?;
        let rate = config.sample_rate();
        let (made, playing) = RingBuffer::new(QUEUED);
        let shared = Arc::new(Shared {
            renderer: Mutex::new(None),
            stepped: AtomicBool::new(false),
            heard: AtomicBool::new(false),
            made: Mutex::new(made),
            playing: Mutex::new(playing),
            failed: AtomicBool::new(false),
            quit: AtomicBool::new(false),
            rate: AtomicU32::new(rate),
        });
        Ok((Self { shared, opening: Some((device, config)), thread: None }, rate))
    }

    fn start(&mut self, renderer: Renderer) -> Result<(), String> {
        let (device, config) =
            self.opening.take().ok_or_else(|| "the output was started twice".to_owned())?;
        *self
            .shared
            .renderer
            .lock()
            .map_err(|_| "the renderer's lock was poisoned".to_owned())? = Some(renderer);

        let (opened, first) = mpsc::channel();
        let shared = self.shared.clone();
        let thread = std::thread::Builder::new()
            .name("abyss sound output".into())
            .spawn(move || keep(&shared, device, config, &opened))
            .map_err(|error| error.to_string())?;
        self.thread = Some(thread);
        first.recv().map_err(|_| "the output's thread ended before it opened".to_owned())?
    }
}

impl Drop for DeviceOutput {
    fn drop(&mut self) {
        self.shared.quit.store(true, Ordering::Release);
        if let Some(thread) = self.thread.take() {
            thread.thread().unpark();
            let _ = thread.join();
        }
    }
}

impl DeviceOutput {
    /// Has the engine fill the renderer, what it makes played a little behind where `heard` and
    /// silence played otherwise; or the platform again. What was queued and not played is let go of.
    pub(crate) fn set_stepped(&self, stepped: bool, heard: bool) {
        self.shared.heard.store(stepped && heard, Ordering::Release);
        self.shared.stepped.store(stepped, Ordering::Release);
        if let Ok(mut playing) = self.shared.playing.lock() {
            while playing.pop().is_ok() {}
        }
    }

    /// The rate the renderer makes frames at.
    pub(crate) fn rate(&self) -> u32 {
        self.shared.rate.load(Ordering::Acquire)
    }

    /// How many frames of what the engine made are queued for the stream and not yet played.
    #[cfg(test)]
    pub(crate) fn queued(&self) -> usize {
        self.shared.playing.lock().map_or(0, |playing| playing.slots())
    }

    /// Fills `out` from the renderer, two channels a frame, as the platform's stream would: what
    /// the engine does while it is stepped. Queued for the stream to play where it is heard.
    pub(crate) fn render(&self, out: &mut [f32]) {
        let Ok(mut held) = self.shared.renderer.lock() else {
            return;
        };
        if let Some(renderer) = held.as_mut() {
            renderer.on_start_processing();
            renderer.process(out, 2);
        }
        drop(held);

        if self.shared.heard.load(Ordering::Acquire)
            && let Ok(mut made) = self.shared.made.lock()
        {
            for frame in out.chunks_exact(2) {
                if made.push([frame[0], frame[1]]).is_err() {
                    break;
                }
            }
        }
    }
}

/// The stream's thread: opens it, tells `opened` how that went, and keeps it, opening it again
/// where it failed or the default output moved, until it is told to quit.
fn keep(
    shared: &Arc<Shared>,
    device: Device,
    config: SupportedStreamConfig,
    opened: &mpsc::Sender<Result<(), String>>,
) {
    let mut kept = match open(shared, &device, &config) {
        Ok(stream) => {
            let _ = opened.send(Ok(()));
            Some((stream, device.id().ok()))
        }
        Err(error) => {
            let _ = opened.send(Err(error));
            return;
        }
    };

    while !shared.quit.load(Ordering::Acquire) {
        std::thread::park_timeout(LOOK_AGAIN);
        if shared.quit.load(Ordering::Acquire) {
            break;
        }

        let default = cpal::default_host().default_output_device();
        let default_id = default.as_ref().and_then(|device| device.id().ok());
        let failed = shared.failed.swap(false, Ordering::AcqRel);
        let moved = kept.as_ref().is_none_or(|(_, id)| *id != default_id);
        if !failed && !moved {
            continue;
        }

        // Let go of the old stream before the new one opens on what may be the same device.
        kept = None;
        let Some(device) = default else {
            continue;
        };
        let Ok(config) = device.default_output_config() else {
            continue;
        };
        let rate = config.sample_rate();
        if rate != shared.rate.load(Ordering::Acquire)
            && let Ok(mut held) = shared.renderer.lock()
            && let Some(renderer) = held.as_mut()
        {
            renderer.on_change_sample_rate(rate);
            shared.rate.store(rate, Ordering::Release);
        }
        if let Ok(stream) = open(shared, &device, &config) {
            kept = Some((stream, default_id));
        }
    }
}

/// A playing stream on `device` in `config`'s format, filled from the renderer.
fn open(
    shared: &Arc<Shared>,
    device: &Device,
    config: &SupportedStreamConfig,
) -> Result<Stream, String> {
    let stream = match config.sample_format() {
        SampleFormat::F32 => stream::<f32>(shared, device, config),
        SampleFormat::F64 => stream::<f64>(shared, device, config),
        SampleFormat::I8 => stream::<i8>(shared, device, config),
        SampleFormat::I16 => stream::<i16>(shared, device, config),
        SampleFormat::I32 => stream::<i32>(shared, device, config),
        SampleFormat::I64 => stream::<i64>(shared, device, config),
        SampleFormat::U8 => stream::<u8>(shared, device, config),
        SampleFormat::U16 => stream::<u16>(shared, device, config),
        SampleFormat::U32 => stream::<u32>(shared, device, config),
        SampleFormat::U64 => stream::<u64>(shared, device, config),
        other => {
            return Err(format!("the platform's output takes {other:?} samples, not written here"));
        }
    }?;
    stream.play().map_err(|error| error.to_string())?;
    Ok(stream)
}

/// A stream of samples of type `T`: the renderer's floats converted; or, while the engine fills it,
/// what it made, a little behind, or silence; or silence while the engine holds it.
fn stream<T: SizedSample + FromSample<f32>>(
    shared: &Arc<Shared>,
    device: &Device,
    config: &SupportedStreamConfig,
) -> Result<Stream, String> {
    let stream_config = config.config();
    let channels = stream_config.channels;
    let (filling, failing) = (shared.clone(), shared.clone());
    let mut floats: Vec<f32> = Vec::new();
    let mut primed = false;

    device
        .build_output_stream::<T, _, _>(
            stream_config,
            move |data: &mut [T], _| {
                floats.clear();
                floats.resize(data.len(), 0.0);
                if filling.stepped.load(Ordering::Acquire) {
                    if filling.heard.load(Ordering::Acquire)
                        && let Ok(mut playing) = filling.playing.try_lock()
                    {
                        let rate = filling.rate.load(Ordering::Acquire);
                        play_ahead(&mut playing, &mut primed, &mut floats, channels, rate);
                    }
                } else {
                    primed = false;
                    if let Ok(mut held) = filling.renderer.try_lock()
                        && let Some(renderer) = held.as_mut()
                    {
                        renderer.on_start_processing();
                        renderer.process(&mut floats, channels);
                    }
                }
                for (out, value) in data.iter_mut().zip(&floats) {
                    *out = T::from_sample(*value);
                }
            },
            move |_| failing.failed.store(true, Ordering::Release),
            None,
        )
        .map_err(|error| error.to_string())
}

/// Plays what the engine made from `queue` into `out`, `channels` a frame, at `rate`, as the module's
/// notes say: nothing until a twentieth of a second is queued (`primed` says whether it was), the
/// oldest let go of past a quarter of a second, and silence where it runs dry, waiting to be primed
/// again. One channel is both made into one; more than two have the rest silent.
pub(super) fn play_ahead(
    queue: &mut Consumer<[f32; 2]>,
    primed: &mut bool,
    out: &mut [f32],
    channels: u16,
    rate: u32,
) {
    let (start, most) = (rate as usize / 20, rate as usize / 4);
    let mut queued = queue.slots();
    if queued > most {
        for _ in start..queued {
            let _ = queue.pop();
        }
        queued = start;
    }
    if !*primed {
        if queued < start {
            return;
        }
        *primed = true;
    }

    for frame in out.chunks_exact_mut(usize::from(channels.max(1))) {
        let Ok([left, right]) = queue.pop() else {
            *primed = false;
            return;
        };
        match frame {
            [one] => *one = (left + right) / 2.0,
            [first, second, ..] => {
                *first = left;
                *second = right;
            }
            [] => {}
        }
    }
}
