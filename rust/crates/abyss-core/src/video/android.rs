//! A video decoded by Android's own decoders (`AMediaCodec`, `media/NdkMediaCodec.h`), its samples
//! read by Android's extractor (`media/NdkMediaExtractor.h`) from a file, an offset and a length:
//! a file of its own, or a packed video where it is in its pack, the APK holding the pack kept as
//! it is. Each stream has an extractor, its own opening of the file, and a decoder, so a track
//! that is ahead never holds the others up, as on Windows; the extractor lists an MP4's tracks in
//! the file's order.
//!
//! A picture is decoded onto an image reader's surface (`media/NdkImageReader.h`) and copied out
//! of its planes as NV12, whatever layout the decoder chose, which differs between phones; on the
//! thread the decoder was opened on.
//!
//! Each sound track is decoded on a thread of its own, a few runs ahead. Android's sound decoders
//! run in a process of the system's, so each sample given and each run taken is a call into it,
//! about 2 ms a frame of AAC on a Galaxy A16 (Exynos 1330); a dozen tracks on one thread take
//! longer than they play, while on threads of their own those calls wait side by side. Sound
//! comes as floats where the decoder gives them, and as 16-bit samples made floats otherwise.

use std::collections::VecDeque;
use std::fs::File;
use std::os::fd::AsRawFd;
use std::path::PathBuf;
use std::ptr::NonNull;
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::{self, Receiver, RecvTimeoutError, Sender, SyncSender, TrySendError};
use std::thread::JoinHandle;
use std::time::{Duration, Instant};

use ndk::media::image_reader::{AcquireResult, Image, ImageFormat, ImageReader};
use ndk::media::media_codec::{
    DequeuedInputBufferResult, DequeuedOutputBufferInfoResult, MediaCodec, MediaCodecDirection,
};
use ndk::media::media_format::MediaFormat;
use ndk_sys::{
    AMediaExtractor, AMediaExtractor_advance, AMediaExtractor_delete,
    AMediaExtractor_getSampleTime, AMediaExtractor_getTrackCount, AMediaExtractor_getTrackFormat,
    AMediaExtractor_new, AMediaExtractor_readSampleData, AMediaExtractor_seekTo,
    AMediaExtractor_selectTrack, AMediaExtractor_setDataSourceFd, SeekMode,
};

use super::{Picture, Run, SoundTrack, VideoSource};

/// `MediaCodec.BUFFER_FLAG_END_OF_STREAM`, as `NdkMediaCodec.h` gives it.
const END_OF_STREAM: u32 = 4;

/// `AudioFormat.ENCODING_PCM_FLOAT`, asked of a sound decoder, and what it says where it gives it.
const PCM_FLOAT: i32 = 4;

/// How long a decoder is waited on for a buffer at a time, where it has none ready.
const WAIT: Duration = Duration::from_millis(2);

/// How many runs a sound track's thread decodes ahead of what is taken: AAC's 1024 frames a run,
/// about a sixth of a second at 48 kHz.
const RUNS_AHEAD: usize = 8;

/// How long a sound track's next run is waited for before its thread is taken to have stopped.
const SOUND_PATIENCE: Duration = Duration::from_secs(5);

/// How long a sound track's thread with nothing to do waits for a seek or a stop at a time.
const SOUND_IDLE: Duration = Duration::from_millis(10);

/// How long a picture rendered onto the image reader's surface is waited for before it is taken for
/// one the decoder dropped: the surface hands it over on a thread of its own.
const SURFACE_WAIT: Duration = Duration::from_millis(500);

/// How many pictures the image reader holds; one is taken out at a time.
const READER_IMAGES: i32 = 4;

/// How many pictures are rendered onto the reader ahead of the one taken out: all but the room it
/// needs to hand one over.
const RENDERED_AHEAD: usize = READER_IMAGES as usize - 1;

/// Where a video's bytes are, as Android's extractor reads them: the file, and where in it they
/// start and how many there are.
#[derive(Clone)]
struct Place {
    file: PathBuf,
    offset: i64,
    length: i64,
}

impl Place {
    fn of(source: &VideoSource) -> Result<Self, String> {
        match source {
            VideoSource::File(path) => {
                let length = std::fs::metadata(path)
                    .map_err(|why| format!("it could not be opened: {why}"))?
                    .len();
                Ok(Self {
                    file: path.clone(),
                    offset: 0,
                    length: i64::try_from(length).unwrap_or(i64::MAX),
                })
            }
            VideoSource::Packed(window) => {
                let (file, offset) = window.in_file();
                Ok(Self {
                    file,
                    offset: i64::try_from(offset).unwrap_or(i64::MAX),
                    length: i64::try_from(window.len()).unwrap_or(i64::MAX),
                })
            }
        }
    }
}

/// An extractor over the video's bytes, let go of as it is dropped, with the file it reads.
///
/// Each opens the file itself. Android's file source moves where its descriptor reads, then reads
/// (frameworks/av, `FileSource::readAt_l`: `lseek64`, then `read`), and a duplicate of one
/// descriptor shares where it reads; extractors on threads of their own over duplicates read each
/// other's bytes.
struct Extractor {
    extractor: NonNull<AMediaExtractor>,
    _file: File,
}

impl Extractor {
    fn over(place: &Place) -> Result<Self, String> {
        let file =
            File::open(&place.file).map_err(|why| format!("it could not be opened: {why}"))?;
        // SAFETY: as documented; the extractor made is this one's, deleted as it is dropped.
        let made = NonNull::new(unsafe { AMediaExtractor_new() })
            .ok_or("Android made no extractor to read the video with")?;
        let extractor = Self { extractor: made, _file: file };
        // SAFETY: a descriptor kept open for as long as the extractor is, which takes its own
        // duplicate of it (frameworks/av, `NuMediaExtractor::setDataSource`).
        let status = unsafe {
            AMediaExtractor_setDataSourceFd(
                extractor.extractor.as_ptr(),
                extractor._file.as_raw_fd(),
                place.offset,
                place.length,
            )
        };
        said(status.0, "read the video")?;
        Ok(extractor)
    }

    fn as_ptr(&self) -> *mut AMediaExtractor {
        self.extractor.as_ptr()
    }

    fn track_count(&self) -> usize {
        // SAFETY: an extractor alive for the call.
        unsafe { AMediaExtractor_getTrackCount(self.as_ptr()) as usize }
    }

    fn format(&self, track: usize) -> Option<MediaFormat> {
        // SAFETY: a track the extractor has; the format made is handed over, deleted as it is
        // dropped.
        let made = unsafe { AMediaExtractor_getTrackFormat(self.as_ptr(), track as _) };
        // SAFETY: as above.
        NonNull::new(made).map(|made| unsafe { MediaFormat::from_ptr(made) })
    }
}

impl Drop for Extractor {
    fn drop(&mut self) {
        // SAFETY: made by `over`, deleted once.
        unsafe { AMediaExtractor_delete(self.as_ptr()) };
    }
}

/// What a call to Android's media said, where it failed as `what` was done.
fn said(status: i32, what: &str) -> Result<(), String> {
    if status == 0 {
        Ok(())
    } else {
        Err(format!("Android could not {what}: media status {status}"))
    }
}

/// A stream: its extractor, choosing one track of the video, and its decoder.
struct Stream {
    extractor: Extractor,
    codec: MediaCodec,
    /// Whether the extractor has given every sample, and the decoder been told so.
    given: bool,
    /// Whether the decoder has given its last.
    over: bool,
}

impl Stream {
    /// The track at `track`, read by an extractor of its own and decoded as `asked` says - its
    /// format as the extractor gave it, floats asked of a sound's - onto `surface` where one is
    /// given.
    fn open(
        place: &Place,
        track: usize,
        asked: &mut MediaFormat,
        surface: Option<&ndk::native_window::NativeWindow>,
    ) -> Result<Self, String> {
        let extractor = Extractor::over(place)?;
        // SAFETY: a track the extractor has.
        let chosen = unsafe { AMediaExtractor_selectTrack(extractor.as_ptr(), track as _) };
        said(chosen.0, "choose a track")?;
        let mime = asked.str("mime").unwrap_or_default().to_owned();
        let codec = MediaCodec::from_decoder_type(&mime)
            .ok_or_else(|| format!("Android has no decoder for {mime}"))?;
        if mime.starts_with("audio/") {
            asked.set_i32("pcm-encoding", PCM_FLOAT);
        }
        codec
            .configure(asked, surface, MediaCodecDirection::Decoder)
            .map_err(|why| format!("Android could not set up its {mime} decoder: {why}"))?;
        codec
            .start()
            .map_err(|why| format!("Android could not start its {mime} decoder: {why}"))?;
        Ok(Self { extractor, codec, given: false, over: false })
    }

    /// Gives the decoder the next samples, as many as it has room for, and the end once there are
    /// none: so it decodes ahead while the other streams are asked, and what is asked of it next is
    /// mostly ready. A decoder given one sample at a time and waited on falls behind once there are
    /// a dozen tracks.
    fn give(&mut self) -> Result<(), String> {
        while !self.given {
            if !self.give_one()? {
                break;
            }
        }
        Ok(())
    }

    /// Gives the decoder the next sample, or the end, where it has room: whether it had.
    fn give_one(&mut self) -> Result<bool, String> {
        let input = match self.codec.dequeue_input_buffer(Duration::ZERO) {
            Ok(DequeuedInputBufferResult::Buffer(input)) => input,
            Ok(DequeuedInputBufferResult::TryAgainLater) => return Ok(false),
            Err(why) => return Err(format!("Android's decoder took no more: {why}")),
        };
        let mut input = input;
        let room = input.buffer_mut();
        let extractor = self.extractor.as_ptr();
        // SAFETY: a buffer of the decoder's, `room.len()` bytes long, alive for the call.
        let size = unsafe {
            AMediaExtractor_readSampleData(extractor, room.as_mut_ptr().cast(), room.len())
        };
        let queued = if size < 0 {
            self.given = true;
            self.codec.queue_input_buffer(input, 0, 0, 0, END_OF_STREAM)
        } else {
            // SAFETY: an extractor alive for the call, at the sample just read.
            let time = unsafe { AMediaExtractor_getSampleTime(extractor) }.max(0);
            let queued = self.codec.queue_input_buffer(input, 0, size as usize, time as u64, 0);
            // SAFETY: as above.
            unsafe { AMediaExtractor_advance(extractor) };
            queued
        };
        queued.map_err(|why| format!("Android's decoder was given no sample: {why}"))?;
        Ok(true)
    }

    /// Moves to the key sample at `micros` or before it, everything decoded before let go of.
    fn seek(&mut self, micros: i64) -> Result<(), String> {
        // SAFETY: an extractor alive for the call.
        let moved = unsafe {
            AMediaExtractor_seekTo(
                self.extractor.as_ptr(),
                micros,
                SeekMode::AMEDIAEXTRACTOR_SEEK_PREVIOUS_SYNC,
            )
        };
        said(moved.0, "seek")?;
        self.codec
            .flush()
            .map_err(|why| format!("Android's decoder could not start again: {why}"))?;
        self.given = false;
        self.over = false;
        Ok(())
    }
}

/// The picture's stream, the image reader it is decoded onto, and the times of the pictures
/// rendered there and not taken out yet.
struct PictureStream {
    stream: Stream,
    reader: ImageReader,
    rendered: VecDeque<f64>,
    size: (u32, u32),
}

/// What a sound track's thread hands over: each after the seek numbered so, which tells what is
/// from before the last seek apart.
enum Heard {
    /// Its decoder is set up, and decodes.
    Opened,
    Run(u32, Run),
    End(u32),
    /// Why it stopped.
    Failed(String),
}

/// A sound track decoded on a thread of its own.
struct SoundThread {
    track: SoundTrack,
    seeks: Sender<(u32, i64)>,
    heard: Receiver<Heard>,
    /// The seek what is taken is from.
    seek: u32,
    ended: bool,
    stop: Arc<AtomicBool>,
    thread: Option<JoinHandle<()>>,
}

impl SoundThread {
    /// Starts decoding the track at `track` of the video at `place` on a thread of its own: one
    /// whose decoder Android will not set up refuses, saying why.
    fn start(place: Place, track: usize, sound: SoundTrack) -> Result<Self, String> {
        let (seeks, asked) = mpsc::channel();
        let (heard_by, heard) = mpsc::sync_channel(RUNS_AHEAD);
        let stop = Arc::new(AtomicBool::new(false));
        let stopping = stop.clone();
        let thread = std::thread::Builder::new()
            .name("abyss video sound".into())
            .spawn(move || hear(place, track, &asked, &heard_by, &stopping))
            .map_err(|why| format!("no thread to decode a sound track on: {why}"))?;
        let started =
            Self { track: sound, seeks, heard, seek: 0, ended: false, stop, thread: Some(thread) };
        match started.heard.recv_timeout(SOUND_PATIENCE) {
            Ok(Heard::Opened) => Ok(started),
            Ok(Heard::Failed(why)) => Err(why),
            Ok(_) | Err(_) => Err("a sound track's decoder never started".into()),
        }
    }

    /// Its next run; none past its end.
    fn next(&mut self) -> Result<Option<Run>, String> {
        if self.ended {
            return Ok(None);
        }
        loop {
            match self.heard.recv_timeout(SOUND_PATIENCE) {
                Ok(Heard::Run(seek, run)) if seek == self.seek => return Ok(Some(run)),
                Ok(Heard::End(seek)) if seek == self.seek => {
                    self.ended = true;
                    return Ok(None);
                }
                // From before the last seek.
                Ok(Heard::Run(..) | Heard::End(_) | Heard::Opened) => {}
                Ok(Heard::Failed(why)) => return Err(why),
                Err(RecvTimeoutError::Timeout) => {
                    return Err("Android's sound decoder stopped giving sound".into());
                }
                Err(RecvTimeoutError::Disconnected) => {
                    return Err("Android's sound decoder stopped".into());
                }
            }
        }
    }

    /// Starts again from the key sample at `micros` or before it, what was decoded before let go
    /// of; the seek numbered `seek`.
    fn seek(&mut self, seek: u32, micros: i64) {
        self.seek = seek;
        self.ended = false;
        let _ = self.seeks.send((seek, micros));
    }
}

impl Drop for SoundThread {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
        if let Some(thread) = self.thread.take() {
            let _ = thread.join();
        }
    }
}

/// Decodes the track at `track` of the video at `place`, handing each run over as there is room,
/// seeking where asked, until it is stopped or let go of. Its extractor and decoder are made and
/// used on this thread alone.
fn hear(
    place: Place,
    track: usize,
    asked: &Receiver<(u32, i64)>,
    heard: &SyncSender<Heard>,
    stop: &AtomicBool,
) {
    let opened = Extractor::over(&place).and_then(|listing| {
        let mut format = listing.format(track).ok_or("Android gave no sound track's format")?;
        Stream::open(&place, track, &mut format, None)
    });
    let mut stream = match opened {
        Ok(stream) => stream,
        Err(why) => {
            let _ = heard.send(Heard::Failed(why));
            return;
        }
    };
    if heard.send(Heard::Opened).is_err() {
        return;
    }
    let mut floats = true;
    let mut seek = 0;
    let mut waiting: VecDeque<Heard> = VecDeque::new();
    while !stop.load(Ordering::Relaxed) {
        loop {
            match asked.try_recv() {
                Ok((number, micros)) => {
                    seek = number;
                    waiting.clear();
                    if let Err(why) = stream.seek(micros) {
                        let _ = heard.send(Heard::Failed(why));
                        return;
                    }
                }
                Err(mpsc::TryRecvError::Empty) => break,
                Err(mpsc::TryRecvError::Disconnected) => return,
            }
        }

        // What is decoded goes once there is room; nothing more is decoded until it has.
        if let Some(next) = waiting.pop_front() {
            match heard.try_send(next) {
                Ok(()) => {}
                Err(TrySendError::Full(next)) => {
                    waiting.push_front(next);
                    std::thread::sleep(WAIT);
                }
                Err(TrySendError::Disconnected(_)) => return,
            }
            continue;
        }
        if stream.over {
            match asked.recv_timeout(SOUND_IDLE) {
                Ok((number, micros)) => {
                    seek = number;
                    if let Err(why) = stream.seek(micros) {
                        let _ = heard.send(Heard::Failed(why));
                        return;
                    }
                }
                Err(RecvTimeoutError::Timeout) => {}
                Err(RecvTimeoutError::Disconnected) => return,
            }
            continue;
        }

        if let Err(why) = stream.give() {
            let _ = heard.send(Heard::Failed(why));
            return;
        }
        match decoded(&mut stream, &mut floats) {
            Ok(Some((run, last))) => {
                if let Some(run) = run {
                    waiting.push_back(Heard::Run(seek, run));
                }
                if last {
                    waiting.push_back(Heard::End(seek));
                }
            }
            Ok(None) => {}
            Err(why) => {
                let _ = heard.send(Heard::Failed(why));
                return;
            }
        }
    }
}

/// The next run the sound decoder gives, if it has one soon, and whether it was its last; its
/// samples floats where `floats`, as its format said last.
fn decoded(stream: &mut Stream, floats: &mut bool) -> Result<Option<(Option<Run>, bool)>, String> {
    let codec = &stream.codec;
    match codec.dequeue_output_buffer(WAIT) {
        Ok(DequeuedOutputBufferInfoResult::Buffer(output)) => {
            let info = *output.info();
            let start = info.offset().max(0) as usize;
            let end = start + info.size().max(0) as usize;
            let bytes = output.buffer().get(start..end).unwrap_or_default();
            let samples: Vec<f32> = if *floats {
                bytes.as_chunks::<4>().0.iter().map(|four| f32::from_le_bytes(*four)).collect()
            } else {
                bytes
                    .as_chunks::<2>()
                    .0
                    .iter()
                    .map(|two| f32::from(i16::from_le_bytes(*two)) / 32_768.0)
                    .collect()
            };
            let time = info.presentation_time_us() as f64 / 1e6;
            let last = info.flags() & END_OF_STREAM != 0;
            codec
                .release_output_buffer(output, false)
                .map_err(|why| format!("Android's decoder kept a run of sound: {why}"))?;
            if last {
                stream.over = true;
            }
            let run = (!samples.is_empty()).then_some(Run { time, samples });
            Ok(Some((run, last)))
        }
        Ok(DequeuedOutputBufferInfoResult::OutputFormatChanged) => {
            // Floats where the decoder took the ask, 16-bit samples where it did not.
            *floats = codec.output_format().i32("pcm-encoding") == Some(PCM_FLOAT);
            Ok(None)
        }
        Ok(_) => Ok(None),
        Err(why) => Err(format!("Android's decoder gave no sound: {why}")),
    }
}

/// A video file being decoded.
pub(crate) struct Decoder {
    picture: Option<PictureStream>,
    /// Each of the file's sound tracks, in the file's order: none for one Android does not decode.
    sounds: Vec<Option<SoundThread>>,
    /// How many seeks there have been, which numbers each.
    seeks: u32,
}

impl Decoder {
    /// Opens the video at `source` to decode its picture, its first, and every sound track, given
    /// how many channels each of its sound tracks has in the file's order, as [`super::mp4`] reads
    /// them: Android's extractor lists them in that order, so each is the file's track at its
    /// place, where their channels agree.
    ///
    /// # Errors
    ///
    /// What says why: a file Android cannot read, or a picture it has no decoder for.
    pub(crate) fn open(source: &VideoSource, file_channels: &[u16]) -> Result<Self, String> {
        let place = Place::of(source)?;
        let listing = Extractor::over(&place)?;
        let mut picture = None;
        let mut found = Vec::new();
        for track in 0..listing.track_count() {
            let Some(mut format) = listing.format(track) else {
                continue;
            };
            let mime = format.str("mime").unwrap_or_default().to_owned();
            if mime.starts_with("video/") && picture.is_none() {
                let width = format.i32("width").unwrap_or(0);
                let height = format.i32("height").unwrap_or(0);
                let reader = ImageReader::new(
                    width.max(1),
                    height.max(1),
                    ImageFormat::YUV_420_888,
                    READER_IMAGES,
                )
                .map_err(|why| format!("Android could not make an image reader: {why}"))?;
                let surface = reader
                    .window()
                    .map_err(|why| format!("Android gave its image reader no surface: {why}"))?;
                let stream = Stream::open(&place, track, &mut format, Some(&surface))?;
                picture = Some(PictureStream {
                    stream,
                    reader,
                    rendered: VecDeque::new(),
                    size: (width.max(0) as u32, height.max(0) as u32),
                });
            } else if mime.starts_with("audio/") {
                let channels = format.i32("channel-count").unwrap_or(2).max(1) as u16;
                let rate = format.i32("sample-rate").unwrap_or(48_000).max(1) as u32;
                // A track Android cannot decode is left out, the rest heard.
                let sound =
                    SoundThread::start(place.clone(), track, SoundTrack { channels, rate }).ok();
                found.push((channels, sound));
            }
        }
        if picture.is_none() {
            return Err("Android found no picture in the video".into());
        }

        // Each of the file's tracks, the extractor's at its place where their channels agree.
        let sounds = file_channels
            .iter()
            .enumerate()
            .map(|(at, &channels)| match found.get_mut(at) {
                Some((said, sound)) if *said == channels => sound.take(),
                _ => None,
            })
            .collect();
        Ok(Self { picture, sounds, seeks: 0 })
    }

    /// Each of its sound tracks, in the file's order: none for one Android does not decode.
    pub(crate) fn sound_tracks(&self) -> Vec<Option<SoundTrack>> {
        self.sounds.iter().map(|sound| sound.as_ref().map(|sound| sound.track)).collect()
    }

    /// The size of its picture as shown; none where it has none.
    pub(crate) fn picture_size(&self) -> Option<(u32, u32)> {
        self.picture.as_ref().map(|stream| stream.size)
    }

    /// Its next picture; none past its last, or where it has no picture.
    ///
    /// # Errors
    ///
    /// What says why, where the decoder failed.
    pub(crate) fn picture(&mut self) -> Result<Option<Picture>, String> {
        let Some(stream) = &mut self.picture else {
            return Ok(None);
        };
        let mut waiting: Option<Instant> = None;
        loop {
            if let Some(image) = taken(&stream.reader)? {
                let time = stream.rendered.pop_front().unwrap_or(0.0);
                return picture_of(&image, time).map(Some);
            }
            if stream.stream.over && stream.rendered.is_empty() {
                return Ok(None);
            }
            stream.stream.give()?;

            // The next decoded picture rendered onto the reader while it has room, so pictures are
            // on their way while the last is taken out; the decoder waited on only where none is.
            let mut rendered = false;
            if !stream.stream.over && stream.rendered.len() < RENDERED_AHEAD {
                let codec = &stream.stream.codec;
                let wait = if stream.rendered.is_empty() { WAIT } else { Duration::ZERO };
                match codec.dequeue_output_buffer(wait) {
                    Ok(DequeuedOutputBufferInfoResult::Buffer(output)) => {
                        let info = *output.info();
                        let shown = info.size() > 0;
                        codec
                            .release_output_buffer(output, shown)
                            .map_err(|why| format!("Android's decoder kept a picture: {why}"))?;
                        if shown {
                            stream.rendered.push_back(info.presentation_time_us() as f64 / 1e6);
                            rendered = true;
                        }
                        if info.flags() & END_OF_STREAM != 0 {
                            stream.stream.over = true;
                        }
                    }
                    Ok(_) => {}
                    Err(why) => return Err(format!("Android's decoder gave no picture: {why}")),
                }
            }

            // On its way to the reader, which hands it over on a thread of its own; one that never
            // comes the decoder dropped.
            if !rendered && !stream.rendered.is_empty() {
                let since = *waiting.get_or_insert_with(Instant::now);
                if since.elapsed() > SURFACE_WAIT {
                    stream.rendered.pop_front();
                    waiting = None;
                } else {
                    std::thread::sleep(Duration::from_micros(500));
                }
            }
        }
    }

    /// The next run of the sound track at `track`, of those [`sound_tracks`](Self::sound_tracks)
    /// lists; none past its end.
    ///
    /// # Errors
    ///
    /// What says why, where the decoder failed.
    pub(crate) fn sound(&mut self, track: usize) -> Result<Option<Run>, String> {
        match self.sounds.get_mut(track) {
            Some(Some(sound)) => sound.next(),
            _ => Ok(None),
        }
    }

    /// Moves every stream to `seconds` from the start, or before it: each to the key sample at or
    /// before it, so the next picture and the next run of sound can be from well before
    /// `seconds`.
    ///
    /// # Errors
    ///
    /// What says why, where a stream would not seek.
    pub(crate) fn seek(&mut self, seconds: f64) -> Result<(), String> {
        let micros = (seconds.max(0.0) * 1e6) as i64;
        if let Some(picture) = &mut self.picture {
            picture.stream.seek(micros)?;
            picture.rendered.clear();
            // What was on its way to the reader before is from before the seek.
            while taken(&picture.reader)?.is_some() {}
        }
        self.seeks = self.seeks.wrapping_add(1);
        for sound in self.sounds.iter_mut().flatten() {
            sound.seek(self.seeks, micros);
        }
        Ok(())
    }
}

/// The next picture the image reader holds, if any.
fn taken(reader: &ImageReader) -> Result<Option<Image>, String> {
    match reader.acquire_next_image() {
        Ok(AcquireResult::Image(image)) => Ok(Some(image)),
        Ok(_) => Ok(None),
        Err(why) => Err(format!("Android's image reader gave no picture: {why}")),
    }
}

/// A picture's shown part as NV12 with no padding, from the reader's three planes of YUV 4:2:0,
/// laid out as the decoder chose: rows of any stride, and color bytes side by side or apart.
fn picture_of(image: &Image, time: f64) -> Result<Picture, String> {
    let unread =
        |why: ndk::media_error::MediaError| format!("Android's picture could not be read: {why}");
    let crop = image.crop_rect().map_err(unread)?;
    let (left, top) = (crop.left.max(0) as usize, crop.top.max(0) as usize);
    let width = (crop.right - crop.left).max(0) as usize;
    let height = (crop.bottom - crop.top).max(0) as usize;

    let luma_plane = image.plane_data(0).map_err(unread)?;
    let luma_stride = image.plane_row_stride(0).map_err(unread)?.max(0) as usize;
    let mut luma = Vec::with_capacity(width * height);
    for row in 0..height {
        let at = (top + row) * luma_stride + left;
        let line =
            luma_plane.get(at..at + width).ok_or("Android's picture is shorter than it says")?;
        luma.extend_from_slice(line);
    }

    let (u, v) = (image.plane_data(1).map_err(unread)?, image.plane_data(2).map_err(unread)?);
    let row_stride = image.plane_row_stride(1).map_err(unread)?.max(0) as usize;
    let pixel_stride = image.plane_pixel_stride(1).map_err(unread)?.max(1) as usize;
    let (columns, rows) = (width.div_ceil(2), height.div_ceil(2));
    let mut chroma = Vec::with_capacity(columns * rows * 2);
    for row in 0..rows {
        let line = (top / 2 + row) * row_stride + (left / 2) * pixel_stride;
        for column in 0..columns {
            let at = line + column * pixel_stride;
            let (Some(&cb), Some(&cr)) = (u.get(at), v.get(at)) else {
                return Err("Android's picture is shorter than it says".into());
            };
            chroma.push(cb);
            chroma.push(cr);
        }
    }

    Ok(Picture { time, width: width as u32, height: height as u32, luma, chroma })
}
