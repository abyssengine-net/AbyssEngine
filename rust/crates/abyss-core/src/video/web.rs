//! A browser's own decoders, WebCodecs (W3C WebCodecs, `VideoDecoder` and `AudioDecoder`): the
//! engine reads the MP4 itself (`demux`) and hands its decoders one encoded sample at a time, as
//! they take them; the browser decodes on the GPU where it can.
//!
//! # A page's one thread
//!
//! A decoder answers later, between frames, as the page runs what it was given. So the feed asks
//! whether a picture or a run of sound is ready before it takes one (`feed`, "In a browser"), and
//! being asked is what hands the decoder more to decode: a few samples ahead of what it gave.
//!
//! # Pictures
//!
//! A picture is copied out of the browser's frame (`VideoFrame.copyTo`, which answers later too)
//! and closed at once, as a decoder on a GPU has only so many frames to give. It comes as NV12, or
//! as I420, I422 or I444, whose color planes are taken into NV12's, or, where the browser keeps it
//! where only it can read (Safari's and some of Chrome's frames have no format), copied out as RGBA
//! and turned into NV12 with the colors the picture is drawn with (`picture.rs`).
//!
//! # Sound
//!
//! Each sound track has a decoder of its own, made as the track is first heard. A browser without
//! `AudioDecoder` plays a video without its sound, and says so once; one whose decoder fails on a
//! track goes on without that track.

#[cfg(target_feature = "atomics")]
compile_error!("a page's objects are kept here, which only a page with one thread may share");

use std::cell::RefCell;
use std::collections::VecDeque;
use std::rc::Rc;

use js_sys::{Array, Float32Array, Object, Promise, Reflect, Uint8Array};
use wasm_bindgen::prelude::*;
use wasm_bindgen_futures::JsFuture;

use super::demux::{self, Demuxer};
use super::mp4::samples::TrackSamples;
use super::{Picture, Run, SoundTrack, VideoSource};

/// The most pictures decoded and not taken yet: enough for a decoder that reorders pictures to
/// keep going, few enough that a 4K video's copies stay small.
const MOST_PICTURES: usize = 6;

/// The most samples a decoder is given ahead of what it has decoded.
const MOST_WAITING: u32 = 4;

/// The most runs of sound decoded and not taken yet: about a fifth of a second of AAC.
const MOST_RUNS: usize = 8;

#[wasm_bindgen]
extern "C" {
    type VideoDecoder;
    #[wasm_bindgen(constructor, catch)]
    fn new(init: &Object) -> Result<VideoDecoder, JsValue>;
    #[wasm_bindgen(method, catch)]
    fn configure(this: &VideoDecoder, config: &Object) -> Result<(), JsValue>;
    #[wasm_bindgen(method, catch)]
    fn decode(this: &VideoDecoder, chunk: &EncodedVideoChunk) -> Result<(), JsValue>;
    #[wasm_bindgen(method, catch)]
    fn flush(this: &VideoDecoder) -> Result<Promise, JsValue>;
    #[wasm_bindgen(method, catch)]
    fn reset(this: &VideoDecoder) -> Result<(), JsValue>;
    #[wasm_bindgen(method, catch)]
    fn close(this: &VideoDecoder) -> Result<(), JsValue>;
    #[wasm_bindgen(method, getter, js_name = decodeQueueSize)]
    fn decode_queue_size(this: &VideoDecoder) -> u32;

    type EncodedVideoChunk;
    #[wasm_bindgen(constructor, catch)]
    fn new(init: &Object) -> Result<EncodedVideoChunk, JsValue>;

    type VideoFrame;
    #[wasm_bindgen(method, getter)]
    fn timestamp(this: &VideoFrame) -> f64;
    #[wasm_bindgen(method, getter)]
    fn format(this: &VideoFrame) -> Option<String>;
    #[wasm_bindgen(method, getter, js_name = visibleRect)]
    fn visible_rect(this: &VideoFrame) -> Option<Rect>;
    #[wasm_bindgen(method, catch, js_name = allocationSize)]
    fn allocation_size(this: &VideoFrame, options: &Object) -> Result<u32, JsValue>;
    #[wasm_bindgen(method, catch, js_name = copyTo)]
    fn copy_to(
        this: &VideoFrame,
        destination: &Uint8Array,
        options: &Object,
    ) -> Result<Promise, JsValue>;
    #[wasm_bindgen(method)]
    fn close(this: &VideoFrame);

    /// A `DOMRectReadOnly`.
    type Rect;
    #[wasm_bindgen(method, getter)]
    fn width(this: &Rect) -> f64;
    #[wasm_bindgen(method, getter)]
    fn height(this: &Rect) -> f64;

    type AudioDecoder;
    #[wasm_bindgen(constructor, catch)]
    fn new(init: &Object) -> Result<AudioDecoder, JsValue>;
    #[wasm_bindgen(method, catch)]
    fn configure(this: &AudioDecoder, config: &Object) -> Result<(), JsValue>;
    #[wasm_bindgen(method, catch)]
    fn decode(this: &AudioDecoder, chunk: &EncodedAudioChunk) -> Result<(), JsValue>;
    #[wasm_bindgen(method, catch)]
    fn flush(this: &AudioDecoder) -> Result<Promise, JsValue>;
    #[wasm_bindgen(method, catch)]
    fn reset(this: &AudioDecoder) -> Result<(), JsValue>;
    #[wasm_bindgen(method, catch)]
    fn close(this: &AudioDecoder) -> Result<(), JsValue>;
    #[wasm_bindgen(method, getter, js_name = decodeQueueSize)]
    fn decode_queue_size(this: &AudioDecoder) -> u32;

    type EncodedAudioChunk;
    #[wasm_bindgen(constructor, catch)]
    fn new(init: &Object) -> Result<EncodedAudioChunk, JsValue>;

    type AudioData;
    #[wasm_bindgen(method, getter)]
    fn timestamp(this: &AudioData) -> f64;
    #[wasm_bindgen(method, getter, js_name = numberOfFrames)]
    fn number_of_frames(this: &AudioData) -> u32;
    #[wasm_bindgen(method, getter, js_name = numberOfChannels)]
    fn number_of_channels(this: &AudioData) -> u32;
    #[wasm_bindgen(method, getter, js_name = sampleRate)]
    fn sample_rate(this: &AudioData) -> f64;
    #[wasm_bindgen(method, catch, js_name = copyTo)]
    fn copy_to(
        this: &AudioData,
        destination: &Float32Array,
        options: &Object,
    ) -> Result<(), JsValue>;
    #[wasm_bindgen(method)]
    fn close(this: &AudioData);
}

/// A plain object with `entries`, as WebCodecs takes its settings.
fn object(entries: &[(&str, JsValue)]) -> Object {
    let object = Object::new();
    for (key, value) in entries {
        let _ = Reflect::set(&object, &JsValue::from_str(key), value);
    }
    object
}

/// Whether the page has the global `name`.
fn has(name: &str) -> bool {
    Reflect::has(&js_sys::global(), &JsValue::from_str(name)).unwrap_or(false)
}

/// What an error the page threw or gave says.
fn said(error: JsValue) -> String {
    match error.dyn_ref::<js_sys::Error>() {
        Some(error) => String::from(error.message()),
        None => error.as_string().unwrap_or_else(|| format!("{error:?}")),
    }
}

/// Seconds as WebCodecs' microseconds.
fn micros(seconds: f64) -> JsValue {
    JsValue::from_f64((seconds * 1e6).round())
}

/// A picture on its way: empty until its copy is back.
type Slot = Rc<RefCell<Option<Result<Picture, String>>>>;

/// What a decoder's callbacks share with it.
struct Shared<T> {
    /// What it gave, in its order.
    given: VecDeque<T>,
    error: Option<String>,
    /// How many times it was started again; what was asked before the last is let go of.
    restarts: u32,
    /// Whether everything it was given has come out.
    flushed: bool,
}

impl<T> Default for Shared<T> {
    fn default() -> Self {
        Self { given: VecDeque::new(), error: None, restarts: 0, flushed: false }
    }
}

/// Where a decoder is in its track.
struct Progress {
    samples: TrackSamples,
    /// The next sample it is given.
    next: usize,
    /// Whether it has been asked to give out the last of what it was given.
    flushing: bool,
}

/// A track's decoder, of pictures or of sound.
trait Codec {
    fn configure(&self, config: &Object) -> Result<(), JsValue>;
    fn reset(&self) -> Result<(), JsValue>;
    fn flush(&self) -> Result<Promise, JsValue>;
    fn waiting(&self) -> u32;
    fn decode(&self, init: &Object) -> Result<(), JsValue>;
}

impl Codec for VideoDecoder {
    fn configure(&self, config: &Object) -> Result<(), JsValue> {
        VideoDecoder::configure(self, config)
    }
    fn reset(&self) -> Result<(), JsValue> {
        VideoDecoder::reset(self)
    }
    fn flush(&self) -> Result<Promise, JsValue> {
        VideoDecoder::flush(self)
    }
    fn waiting(&self) -> u32 {
        self.decode_queue_size()
    }
    fn decode(&self, init: &Object) -> Result<(), JsValue> {
        VideoDecoder::decode(self, &EncodedVideoChunk::new(init)?)
    }
}

impl Codec for AudioDecoder {
    fn configure(&self, config: &Object) -> Result<(), JsValue> {
        AudioDecoder::configure(self, config)
    }
    fn reset(&self) -> Result<(), JsValue> {
        AudioDecoder::reset(self)
    }
    fn flush(&self) -> Result<Promise, JsValue> {
        AudioDecoder::flush(self)
    }
    fn waiting(&self) -> u32 {
        self.decode_queue_size()
    }
    fn decode(&self, init: &Object) -> Result<(), JsValue> {
        AudioDecoder::decode(self, &EncodedAudioChunk::new(init)?)
    }
}

/// A decoder of one track, its settings, where it is, and the callbacks it gives through.
struct Track<D: Codec, T> {
    decoder: D,
    config: Object,
    progress: Progress,
    shared: Rc<RefCell<Shared<T>>>,
    /// Kept for as long as the decoder may call them.
    _output: JsValue,
    _error: JsValue,
}

impl<D: Codec, T: 'static> Track<D, T> {
    /// Gives the decoder samples while it has few waiting and fewer than `most` are given out and
    /// not taken, then, at the track's end, asks it for the last of them.
    fn feed(&mut self, demuxer: &mut Demuxer, most: usize) -> Result<(), String> {
        let samples = &self.progress.samples.samples;
        while self.progress.next < samples.len()
            && self.shared.borrow().given.len() < most
            && self.decoder.waiting() < MOST_WAITING
        {
            let sample = samples[self.progress.next];
            let bytes = demuxer.read(&sample)?;
            let init = object(&[
                ("type", JsValue::from_str(if sample.sync { "key" } else { "delta" })),
                ("timestamp", micros(sample.time)),
                ("duration", micros(sample.duration)),
                ("data", Uint8Array::from(&bytes[..]).into()),
            ]);
            self.decoder.decode(&init).map_err(said)?;
            self.progress.next += 1;
        }
        if self.progress.next >= samples.len() && !self.progress.flushing {
            self.progress.flushing = true;
            let flushed = self.decoder.flush().map_err(said)?;
            let shared = self.shared.clone();
            let restarts = shared.borrow().restarts;
            wasm_bindgen_futures::spawn_local(async move {
                // A restart before it is done turns it down: what it would say is of before.
                if JsFuture::from(flushed).await.is_ok() {
                    let mut shared = shared.borrow_mut();
                    if shared.restarts == restarts {
                        shared.flushed = true;
                    }
                }
            });
        }
        Ok(())
    }

    /// Starts it again at the sample numbered `at`, letting go of all it was given.
    fn restart(&mut self, at: usize) -> Result<(), String> {
        self.decoder.reset().map_err(said)?;
        self.decoder.configure(&self.config).map_err(said)?;
        let mut shared = self.shared.borrow_mut();
        shared.restarts = shared.restarts.wrapping_add(1);
        shared.given.clear();
        shared.flushed = false;
        self.progress.next = at;
        self.progress.flushing = false;
        Ok(())
    }

    /// Whether all it was given has come out and been taken.
    fn ended(&self) -> bool {
        let shared = self.shared.borrow();
        self.progress.next >= self.progress.samples.samples.len()
            && shared.flushed
            && shared.given.is_empty()
    }
}

/// The picture track's decoder.
type Pictures = Track<VideoDecoder, Slot>;

/// A sound track's decoder.
type Sound = Track<AudioDecoder, Run>;

/// A video read by the engine and decoded by the browser.
pub(crate) struct Decoder {
    demuxer: Demuxer,
    pictures: Option<Pictures>,
    size: Option<(u32, u32)>,
    /// Each sound track as it is heard, none for one not decoded, and its decoder once made.
    tracks: Vec<Option<SoundTrack>>,
    sounds: Vec<Option<Sound>>,
    /// Where the last seek went: where a sound track's decoder made after it starts.
    at: f64,
}

// SAFETY: the decoder keeps a page's objects, which may be used only on the thread that made them.
// A web build has one thread (the module refuses to compile with threads, above), so it is never
// on another.
unsafe impl Send for Decoder {}

impl Decoder {
    /// Opens the video at `source` with a decoder for its pictures; its sound tracks' are made as
    /// each is heard.
    ///
    /// # Errors
    ///
    /// What says why: a browser without WebCodecs, a file that cannot be read, or pictures the
    /// browser has no decoder for.
    pub(crate) fn open(source: &VideoSource, file_channels: &[u16]) -> Result<Self, String> {
        if !has("VideoDecoder") {
            return Err("this browser has no WebCodecs, which videos play through: play the game \
                 in a recent Chrome, Edge, Firefox or Safari, from a page served over HTTPS"
                .into());
        }
        let demuxer = Demuxer::open(source)?;
        let (pictures, size) = match demuxer.video {
            Some(track) => {
                let made = &demuxer.info.tracks[track];
                (Some(open_pictures(&demuxer, track, made.size)?), Some(made.size))
            }
            None => (None, None),
        };
        let sound = has("AudioDecoder");
        if !sound && !demuxer.sounds.is_empty() {
            bevy_log::warn!("This browser has no AudioDecoder, so videos play without sound");
        }
        let tracks = (0..demuxer.sounds.len())
            .map(|index| {
                let described = demuxer.described(demuxer.sounds[index])?;
                described.codec_string()?;
                demuxer.heard_as(index, file_channels).filter(|_| sound)
            })
            .collect::<Vec<_>>();
        let sounds = tracks.iter().map(|_| None).collect();
        Ok(Self { demuxer, pictures, size, tracks, sounds, at: 0.0 })
    }

    /// Each sound track in the file's order, as it is heard; none for one the browser does not
    /// decode.
    pub(crate) fn sound_tracks(&self) -> Vec<Option<SoundTrack>> {
        self.tracks.clone()
    }

    pub(crate) fn picture_size(&self) -> Option<(u32, u32)> {
        self.size
    }

    /// Whether [`Self::picture`] has an answer now - a picture, the end, or an error - giving the
    /// decoder more to decode where it has none.
    pub(crate) fn picture_ready(&mut self) -> bool {
        let Some(pictures) = &mut self.pictures else {
            return true;
        };
        let ready = |pictures: &Pictures| {
            let shared = pictures.shared.borrow();
            shared.error.is_some()
                || shared.given.front().is_some_and(|slot| slot.borrow().is_some())
                || pictures.ended()
        };
        if ready(pictures) {
            return true;
        }
        if let Err(why) = pictures.feed(&mut self.demuxer, MOST_PICTURES) {
            pictures.shared.borrow_mut().error.get_or_insert(why);
        }
        ready(pictures)
    }

    /// The next picture, once [`Self::picture_ready`]; none at the end.
    ///
    /// # Errors
    ///
    /// Where the browser could not decode it, saying why.
    pub(crate) fn picture(&mut self) -> Result<Option<Picture>, String> {
        let Some(pictures) = &mut self.pictures else {
            return Ok(None);
        };
        let mut shared = pictures.shared.borrow_mut();
        if let Some(why) = &shared.error {
            return Err(format!("the browser could not decode its pictures: {why}"));
        }
        let ready = shared.given.front().is_some_and(|slot| slot.borrow().is_some());
        if !ready {
            return Ok(None);
        }
        match shared.given.pop_front().and_then(|slot| slot.borrow_mut().take()) {
            Some(Ok(picture)) => Ok(Some(picture)),
            Some(Err(why)) => Err(why),
            None => Ok(None),
        }
    }

    /// Whether [`Self::sound`] has an answer now for the sound track numbered `track`, making its
    /// decoder as it is first asked and giving it more to decode where it has none.
    pub(crate) fn sound_ready(&mut self, track: usize) -> bool {
        let Some(heard) = self.tracks.get(track).copied().flatten() else {
            return true;
        };
        if self.sounds[track].is_none() {
            match open_sound(&self.demuxer, self.demuxer.sounds[track], heard, self.at) {
                Ok(sound) => self.sounds[track] = Some(sound),
                Err(why) => {
                    bevy_log::warn!("A video's sound track {track} plays silent: {why}");
                    self.tracks[track] = None;
                    return true;
                }
            }
        }
        let Some(sound) = &mut self.sounds[track] else {
            return true;
        };
        let ready = |sound: &Sound| {
            let shared = sound.shared.borrow();
            shared.error.is_some() || !shared.given.is_empty() || sound.ended()
        };
        if ready(sound) {
            return true;
        }
        if let Err(why) = sound.feed(&mut self.demuxer, MOST_RUNS) {
            sound.shared.borrow_mut().error.get_or_insert(why);
        }
        ready(sound)
    }

    /// The next run of the sound track numbered `track`, once [`Self::sound_ready`]; none at its
    /// end, or where the browser could not decode it, which is said once and heard as silence.
    pub(crate) fn sound(&mut self, track: usize) -> Result<Option<Run>, String> {
        let Some(sound) = self.sounds.get_mut(track).and_then(Option::as_mut) else {
            return Ok(None);
        };
        let failed = sound.shared.borrow_mut().error.take();
        if let Some(why) = failed {
            bevy_log::warn!("A video's sound track {track} stopped: {why}");
            self.tracks[track] = None;
            self.sounds[track] = None;
            return Ok(None);
        }
        Ok(sound.shared.borrow_mut().given.pop_front())
    }

    /// Goes to `seconds` from the start: the picture decoder to the key picture at or before it,
    /// each sound track's to just before it.
    ///
    /// # Errors
    ///
    /// Where a decoder cannot be started again, saying why.
    pub(crate) fn seek(&mut self, seconds: f64) -> Result<(), String> {
        self.at = seconds;
        if let Some(pictures) = &mut self.pictures {
            let at = pictures.progress.samples.start_for(seconds);
            pictures.restart(at)?;
        }
        for sound in self.sounds.iter_mut().flatten() {
            let at = demux::sound_start(&sound.progress.samples, seconds);
            sound.restart(at)?;
        }
        Ok(())
    }
}

impl Drop for Decoder {
    fn drop(&mut self) {
        if let Some(pictures) = &self.pictures {
            let _ = pictures.decoder.close();
        }
        for sound in self.sounds.iter().flatten() {
            let _ = sound.decoder.close();
        }
    }
}

/// A decoder for the picture track numbered `track`, `size` pixels.
fn open_pictures(demuxer: &Demuxer, track: usize, size: (u32, u32)) -> Result<Pictures, String> {
    let samples = demuxer.samples(track)?;
    let codec = samples.codec_string().ok_or_else(|| {
        format!(
            "its pictures are {}, which a browser does not decode: use H.264",
            String::from_utf8_lossy(&samples.codec)
        )
    })?;
    let mut config = vec![
        ("codec", JsValue::from_str(&codec)),
        ("codedWidth", JsValue::from(size.0)),
        ("codedHeight", JsValue::from(size.1)),
    ];
    if !samples.config.is_empty() {
        config.push(("description", Uint8Array::from(&samples.config[..]).into()));
    }
    let config = object(&config);

    let shared = Rc::new(RefCell::new(Shared::<Slot>::default()));
    let output = {
        let shared = shared.clone();
        Closure::<dyn FnMut(VideoFrame)>::new(move |frame: VideoFrame| {
            let slot: Slot = Rc::new(RefCell::new(None));
            shared.borrow_mut().given.push_back(slot.clone());
            wasm_bindgen_futures::spawn_local(async move {
                let copied = copy_picture(&frame).await;
                frame.close();
                *slot.borrow_mut() = Some(copied);
            });
        })
        .into_js_value()
    };
    let error = failed(&shared);
    let decoder =
        VideoDecoder::new(&object(&[("output", output.clone()), ("error", error.clone())]))
            .map_err(said)?;
    decoder
        .configure(&config)
        .map_err(|why| format!("the browser does not decode {codec}: {}", said(why)))?;
    Ok(Track {
        decoder,
        config,
        progress: Progress { samples, next: 0, flushing: false },
        shared,
        _output: output,
        _error: error,
    })
}

/// A decoder for the file's sound track numbered `track`, heard as `heard` from `at` seconds.
fn open_sound(
    demuxer: &Demuxer,
    track: usize,
    heard: SoundTrack,
    at: f64,
) -> Result<Sound, String> {
    let samples = demuxer.samples(track)?;
    let codec = samples.codec_string().ok_or("a browser does not decode its sound")?;
    let mut config = vec![
        ("codec", JsValue::from_str(&codec)),
        ("sampleRate", JsValue::from(heard.rate)),
        ("numberOfChannels", JsValue::from(heard.channels)),
    ];
    if !samples.config.is_empty() {
        config.push(("description", Uint8Array::from(&samples.config[..]).into()));
    }
    let config = object(&config);

    let shared = Rc::new(RefCell::new(Shared::<Run>::default()));
    let output = {
        let shared = shared.clone();
        Closure::<dyn FnMut(AudioData)>::new(move |data: AudioData| {
            let copied = copy_sound(&data, heard);
            data.close();
            let mut shared = shared.borrow_mut();
            match copied {
                Ok(Some(run)) => shared.given.push_back(run),
                Ok(None) => {}
                Err(why) => {
                    shared.error.get_or_insert(why);
                }
            }
        })
        .into_js_value()
    };
    let error = failed(&shared);
    let decoder =
        AudioDecoder::new(&object(&[("output", output.clone()), ("error", error.clone())]))
            .map_err(said)?;
    decoder
        .configure(&config)
        .map_err(|why| format!("the browser does not decode {codec}: {}", said(why)))?;
    let start = demux::sound_start(&samples, at);
    Ok(Track {
        decoder,
        config,
        progress: Progress { samples, next: start, flushing: false },
        shared,
        _output: output,
        _error: error,
    })
}

/// The callback a decoder says it failed through, which keeps what it said.
fn failed<T: 'static>(shared: &Rc<RefCell<Shared<T>>>) -> JsValue {
    let shared = shared.clone();
    Closure::<dyn FnMut(JsValue)>::new(move |error: JsValue| {
        shared.borrow_mut().error.get_or_insert(said(error));
    })
    .into_js_value()
}

/// The formats a picture is copied out in as the browser keeps it.
const PLANAR: [&str; 6] = ["NV12", "I420", "I420A", "I422", "I444", "NV12A"];

/// A browser's picture as NV12.
async fn copy_picture(frame: &VideoFrame) -> Result<Picture, String> {
    let time = frame.timestamp() / 1e6;
    let rect = frame.visible_rect().ok_or("the browser gave a picture with no size")?;
    let (width, height) = (rect.width() as u32, rect.height() as u32);
    let kept = frame.format().filter(|format| PLANAR.contains(&format.as_str()));
    let options = match kept {
        Some(_) => Object::new(),
        None => object(&[("format", JsValue::from_str("RGBA"))]),
    };
    let size = frame.allocation_size(&options).map_err(said)?;
    let bytes = Uint8Array::new_with_length(size);
    let layout = JsFuture::from(frame.copy_to(&bytes, &options).map_err(said)?)
        .await
        .map_err(|why| format!("its picture could not be copied: {}", said(why)))?;
    let planes: Vec<(usize, usize)> = Array::from(&layout)
        .iter()
        .map(|plane| {
            let field = |name: &str| {
                Reflect::get(&plane, &JsValue::from_str(name))
                    .ok()
                    .and_then(|value| value.as_f64())
                    .unwrap_or(0.0) as usize
            };
            (field("offset"), field("stride"))
        })
        .collect();
    let format = kept.unwrap_or_else(|| "RGBA".to_string());
    demux::nv12(&format, &bytes.to_vec(), &planes, width, height, time)
}

/// A browser's run of sound as the track is heard: interleaved, at its channels and rate, from the
/// movie's start; none where all of it comes before.
fn copy_sound(data: &AudioData, heard: SoundTrack) -> Result<Option<Run>, String> {
    let frames = data.number_of_frames();
    let channels = data.number_of_channels() as usize;
    let rate = data.sample_rate().round() as u32;
    let mut samples = vec![0.0f32; frames as usize * channels];
    let plane = Float32Array::new_with_length(frames);
    let mut copied = vec![0.0f32; frames as usize];
    for channel in 0..channels {
        let options = object(&[
            ("planeIndex", JsValue::from(channel as u32)),
            ("format", JsValue::from_str("f32-planar")),
        ]);
        data.copy_to(&plane, &options).map_err(said)?;
        plane.copy_to(&mut copied);
        for (frame, &value) in copied.iter().enumerate() {
            samples[frame * channels + channel] = value;
        }
    }
    let run =
        Run { time: data.timestamp() / 1e6, samples: demux::fit(samples, channels, rate, heard) };
    Ok(demux::from_zero(run, usize::from(heard.channels), heard.rate))
}
