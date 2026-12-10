//! A video decoded by AVFoundation on macOS and iOS: an asset of the file, or of a packed video's
//! bytes where they are in the pack (`Bytes`), its picture read by an asset reader as NV12 and each
//! of its sound tracks as floats (`AVAssetReader.h` and `AVAssetReaderOutput.h`, as
//! objc2-av-foundation 0.3.2 binds them in `src/generated/AVAssetReader.rs` and
//! `src/generated/AVAssetReaderOutput.rs`).
//!
//! # A reader for each stream
//!
//! One reader with an output for each track decodes them together, and holds every output up while
//! any is not read (`copyNextSampleBuffer`'s documentation: outputs are read in step), so a sound
//! track not heard, or one ahead, would stall the picture. Each stream has a reader of its own
//! instead, which also makes a seek simple: a reader cannot be moved, and each is made again from
//! there (`timeRange`).
//!
//! # What is known as it opens
//!
//! A track's size and its sound's channels and rate are read from what it decodes, its first
//! picture and its first run of sound, which are kept for the first reads: no property is read
//! before it is loaded, as AVFoundation's loading of an asset's properties asks (its synchronous
//! properties are deprecated), and what is told is exactly what comes.
//!
//! # A packed video's bytes
//!
//! A built game's video is kept as it is in its pack (`crate::pack::PackWindow`). Its asset's URL
//! is of a scheme of the engine's own, which no loader of AVFoundation's takes, so it asks the
//! asset's resource loader's delegate for the bytes: their type, length and that any range can be
//! read, then each range it wants, answered a piece at a time on the delegate's own queue.
//!
//! It asks for the rest of the file each time, and does not cancel what it does not need while the
//! queue is busy answering, so each request is given at most [`AT_ONCE`] and finished, and it asks
//! again for what it still wants. Measured on macOS 26.7: a 44 MB video decoded whole was handed
//! 62 MB so, its picture's reader and its sound's each reading what they need; answered whole, each
//! request to its end, 600 MB.

use std::io::{Read, Seek, SeekFrom};
use std::ptr::NonNull;
use std::sync::Mutex;
use std::sync::mpsc::sync_channel;
use std::time::Duration;

use block2::RcBlock;
use dispatch2::{DispatchQueue, DispatchRetained};
use objc2::rc::{Retained, autoreleasepool};
use objc2::runtime::{AnyObject, NSObject, NSObjectProtocol, ProtocolObject};
use objc2::{AnyThread, DefinedClass, define_class, msg_send};
use objc2_av_foundation::{
    AVAsset, AVAssetReader, AVAssetReaderStatus, AVAssetReaderTrackOutput, AVAssetResourceLoader,
    AVAssetResourceLoaderDelegate, AVAssetResourceLoadingDataRequest,
    AVAssetResourceLoadingRequest, AVAssetTrack, AVMediaType, AVMediaTypeAudio, AVMediaTypeVideo,
    AVURLAsset,
};
use objc2_avf_audio::{
    AVFormatIDKey, AVLinearPCMBitDepthKey, AVLinearPCMIsBigEndianKey, AVLinearPCMIsFloatKey,
    AVLinearPCMIsNonInterleaved,
};
use objc2_core_audio_types::kAudioFormatLinearPCM;
use objc2_core_foundation::CFString;
use objc2_core_media::{
    CMAudioFormatDescriptionGetStreamBasicDescription, CMSampleBuffer, CMTime, CMTimeFlags,
    CMTimeRange, kCMTimePositiveInfinity,
};
use objc2_core_video::{
    CVPixelBuffer, CVPixelBufferGetBaseAddressOfPlane, CVPixelBufferGetBytesPerRowOfPlane,
    CVPixelBufferGetHeight, CVPixelBufferGetHeightOfPlane, CVPixelBufferGetPixelFormatType,
    CVPixelBufferGetWidth, CVPixelBufferLockBaseAddress, CVPixelBufferLockFlags,
    CVPixelBufferUnlockBaseAddress, kCVPixelBufferPixelFormatTypeKey,
    kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange, kCVReturnSuccess,
};
use objc2_foundation::{
    NSArray, NSData, NSDictionary, NSError, NSLocalizedDescriptionKey, NSNumber, NSString, NSURL,
    ns_string,
};

use super::{Picture, Run, SoundTrack, VideoSource};
use crate::pack::PackWindow;

/// How long opening a video waits for AVFoundation to load its tracks: a file on disk, or a pack's
/// bytes the delegate hands it, takes far less.
const LOADING: Duration = Duration::from_secs(10);

/// How much of a packed video is copied to hand AVFoundation at a time.
const PIECE: usize = 256 * 1024;

/// The most of a packed video one request is given before it is finished (see the module's notes).
const AT_ONCE: u64 = 1024 * 1024;

/// The URL a packed video's asset is made of: of a scheme no loader of AVFoundation's takes, so it
/// asks the delegate for the bytes.
const PACKED: &str = "abyss-video://pack/video.mp4";

/// A stream's reader and its one output.
struct Reader {
    reader: Retained<AVAssetReader>,
    output: Retained<AVAssetReaderTrackOutput>,
}

/// The picture's track, its reader, its size, and its first picture until it is read.
struct PictureStream {
    track: Retained<AVAssetTrack>,
    reader: Reader,
    size: (u32, u32),
    first: Option<Picture>,
}

/// A sound track, its reader, what it decodes to, and its first run until it is read.
struct SoundStream {
    track: Retained<AVAssetTrack>,
    reader: Reader,
    sound: SoundTrack,
    first: Option<Run>,
}

/// A video being decoded. Used on the thread it was opened on.
pub(crate) struct Decoder {
    asset: Retained<AVURLAsset>,
    picture: Option<PictureStream>,
    /// Each of the file's sound tracks, in the file's order: none for one AVFoundation does not
    /// decode.
    sounds: Vec<Option<SoundStream>>,
    /// A packed video's delegate and its queue: the resource loader holds its delegate weakly.
    _bytes: Option<(Retained<Bytes>, DispatchRetained<DispatchQueue>)>,
}

impl Decoder {
    /// Opens the video at `source` to decode its picture, its first, and every sound track.
    ///
    /// AVFoundation lists every track of a kind, each with its number, so its sound tracks are put
    /// in the order of their numbers, the file's as the engine reads it (`super::mp4`), and the
    /// channels the file says each has are not needed to pair them, as they are on Windows.
    ///
    /// # Errors
    ///
    /// What says why: a file it cannot read, or a picture it has no decoder for.
    pub(crate) fn open(source: &VideoSource, _file_channels: &[u16]) -> Result<Self, String> {
        autoreleasepool(|_| {
            let (asset, bytes) = asset_of(source)?;
            // SAFETY: names AVFoundation declares, read once each is there.
            let (video, audio) = unsafe { (AVMediaTypeVideo, AVMediaTypeAudio) };
            let pictures = tracks(&asset, kind(video)?)?;
            let mut sounds = tracks(&asset, kind(audio)?)?;
            // SAFETY: a property of a loaded track.
            sounds.sort_by_key(|track| unsafe { track.trackID() });

            let picture = match pictures.into_iter().next() {
                Some(track) => Some(PictureStream::open(&asset, track, 0.0)?),
                None => None,
            };
            // A track AVFoundation will not decode is not heard, rather than the video refused.
            let sounds = sounds
                .into_iter()
                .map(|track| SoundStream::open(&asset, track, 0.0).ok())
                .collect();
            Ok(Self { asset, picture, sounds, _bytes: bytes })
        })
    }

    /// Each of its sound tracks, in the file's order: none for one AVFoundation does not decode.
    pub(crate) fn sound_tracks(&self) -> Vec<Option<SoundTrack>> {
        self.sounds.iter().map(|sound| sound.as_ref().map(|sound| sound.sound)).collect()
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
        if let Some(first) = stream.first.take() {
            return Ok(Some(first));
        }
        autoreleasepool(|_| match stream.reader.next()? {
            Some(sample) => picture_of(&sample).map(Some),
            None => Ok(None),
        })
    }

    /// The next run of the sound track at `track`, of those [`sound_tracks`](Self::sound_tracks)
    /// lists; none past its end.
    ///
    /// # Errors
    ///
    /// What says why, where the decoder failed.
    pub(crate) fn sound(&mut self, track: usize) -> Result<Option<Run>, String> {
        let Some(Some(stream)) = self.sounds.get_mut(track) else {
            return Ok(None);
        };
        if let Some(first) = stream.first.take() {
            return Ok(Some(first));
        }
        autoreleasepool(|_| stream.next_run())
    }

    /// Moves every stream to `seconds` from the start: each reader made again to read from there,
    /// its decoder starting at the key picture at or before it, which is not given.
    ///
    /// # Errors
    ///
    /// What says why, where a reader could not be made.
    pub(crate) fn seek(&mut self, seconds: f64) -> Result<(), String> {
        let seconds = seconds.max(0.0);
        autoreleasepool(|_| {
            if let Some(stream) = &mut self.picture {
                stream.reader.cancel();
                stream.reader =
                    Reader::open(&self.asset, &stream.track, &picture_settings(), seconds)?;
                stream.first = None;
            }
            for stream in self.sounds.iter_mut().flatten() {
                stream.reader.cancel();
                stream.reader =
                    Reader::open(&self.asset, &stream.track, &*sound_settings()?, seconds)?;
                stream.first = None;
            }
            Ok(())
        })
    }
}

impl Drop for Decoder {
    /// Stops every reader, so its decoding stops with the video.
    fn drop(&mut self) {
        if let Some(stream) = &self.picture {
            stream.reader.cancel();
        }
        for stream in self.sounds.iter().flatten() {
            stream.reader.cancel();
        }
    }
}

impl PictureStream {
    /// The picture of `track`, read from `seconds`, its size that of its first picture.
    fn open(asset: &AVAsset, track: Retained<AVAssetTrack>, seconds: f64) -> Result<Self, String> {
        let reader = Reader::open(asset, &track, &picture_settings(), seconds)?;
        let first = match reader.next()? {
            Some(sample) => Some(picture_of(&sample)?),
            None => None,
        };
        let size = first.as_ref().map_or((0, 0), |picture| (picture.width, picture.height));
        Ok(Self { track, reader, size, first })
    }
}

impl SoundStream {
    /// The sound of `track`, read from `seconds`; an error where AVFoundation will not decode it.
    fn open(asset: &AVAsset, track: Retained<AVAssetTrack>, seconds: f64) -> Result<Self, String> {
        let reader = Reader::open(asset, &track, &*sound_settings()?, seconds)?;
        let Some(sample) = reader.next()? else {
            return Err("its sound track holds no sound".into());
        };
        let sound = sound_of(&sample)?;
        let first = Some(run_of(&sample, sound.channels)?);
        Ok(Self { track, reader, sound, first })
    }

    /// Its next run of sound, a sample of none passed over.
    fn next_run(&mut self) -> Result<Option<Run>, String> {
        loop {
            let Some(sample) = self.reader.next()? else {
                return Ok(None);
            };
            let run = run_of(&sample, self.sound.channels)?;
            if !run.samples.is_empty() {
                return Ok(Some(run));
            }
        }
    }
}

impl Reader {
    /// A reader of `track` decoding to `settings`, from `seconds` where they are more than none.
    fn open(
        asset: &AVAsset,
        track: &AVAssetTrack,
        settings: &NSDictionary<NSString, AnyObject>,
        seconds: f64,
    ) -> Result<Self, String> {
        // SAFETY: an asset whose tracks are loaded; the time range set and the output added before
        // reading starts, as the reader's documentation asks; settings of the types it gives.
        unsafe {
            let reader = AVAssetReader::assetReaderWithAsset_error(asset)
                .map_err(|error| said("read the video", &error))?;
            if seconds > 0.0 {
                reader.setTimeRange(CMTimeRange {
                    start: time(seconds),
                    duration: kCMTimePositiveInfinity,
                });
            }
            let output = AVAssetReaderTrackOutput::assetReaderTrackOutputWithTrack_outputSettings(
                track,
                Some(settings),
            );
            // Its samples are read once and copied out, so AVFoundation need not copy them first.
            output.setAlwaysCopiesSampleData(false);
            if !reader.canAddOutput(&output) {
                return Err("AVFoundation will not decode the track as asked".into());
            }
            reader.addOutput(&output);
            if !reader.startReading() {
                return Err(failed(&reader, "begin decoding"));
            }
            Ok(Self { reader, output })
        }
    }

    /// Its next sample; none past the end of what it reads.
    fn next(&self) -> Result<Option<Retained<CMSampleBuffer>>, String> {
        // SAFETY: an output of a reader that started reading, read on one thread.
        match unsafe { self.output.copyNextSampleBuffer() } {
            Some(sample) => Ok(Some(sample)),
            // SAFETY: a property read.
            None if unsafe { self.reader.status() } == AVAssetReaderStatus::Failed => {
                Err(failed(&self.reader, "decode"))
            }
            None => Ok(None),
        }
    }

    /// Stops it reading, where it still does.
    fn cancel(&self) {
        // SAFETY: a property read, and a cancel of a reader that is reading.
        unsafe {
            if self.reader.status() == AVAssetReaderStatus::Reading {
                self.reader.cancelReading();
            }
        }
    }
}

/// The asset of the video at `source`, and for a packed one, the delegate giving it its bytes and
/// the queue it answers on.
#[allow(clippy::type_complexity, reason = "an asset, and what must live as long as it does")]
fn asset_of(
    source: &VideoSource,
) -> Result<
    (Retained<AVURLAsset>, Option<(Retained<Bytes>, DispatchRetained<DispatchQueue>)>),
    String,
> {
    match source {
        VideoSource::File(path) => {
            let text = path
                .to_str()
                .ok_or_else(|| format!("{} is not a path this system can name", path.display()))?;
            let url = NSURL::fileURLWithPath(&NSString::from_str(text));
            // SAFETY: a file URL and no options.
            Ok((unsafe { AVURLAsset::URLAssetWithURL_options(&url, None) }, None))
        }
        VideoSource::Packed(window) => {
            let url = NSURL::URLWithString(&NSString::from_str(PACKED))
                .ok_or("the packed video's URL could not be made")?;
            // SAFETY: a URL and no options.
            let asset = unsafe { AVURLAsset::URLAssetWithURL_options(&url, None) };
            let bytes = Bytes::new(window.from_start());
            let queue = DispatchQueue::new("net.abyssengine.video", None);
            // SAFETY: a delegate kept alive with the asset, and a queue of its own, set before
            // anything is loaded.
            unsafe {
                asset
                    .resourceLoader()
                    .setDelegate_queue(Some(ProtocolObject::from_ref(&*bytes)), Some(&queue));
            }
            Ok((asset, Some((bytes, queue))))
        }
    }
}

/// The asset's tracks of `kind`, loaded; an error where the asset cannot be read.
fn tracks(asset: &AVAsset, kind: &AVMediaType) -> Result<Vec<Retained<AVAssetTrack>>, String> {
    let (send, loaded) = sync_channel(1);
    let handler = RcBlock::new(move |tracks: *mut NSArray<AVAssetTrack>, error: *mut NSError| {
        // SAFETY: the array or the error the call hands its handler, alive for the call. The
        // tracks are AVFoundation's immutable objects, which the opening thread waits for and
        // takes over once they are sent; the handler only sends.
        let result = match unsafe { (tracks.as_ref(), error.as_ref()) } {
            (Some(tracks), _) => Ok(tracks.to_vec()),
            (None, Some(error)) => Err(error.localizedDescription().to_string()),
            (None, None) => Ok(Vec::new()),
        };
        let _ = send.try_send(result);
    });
    // SAFETY: a media type AVFoundation declares; a handler that only sends on a channel, from
    // whichever thread it is called on.
    unsafe { asset.loadTracksWithMediaType_completionHandler(kind, &handler) };
    match loaded.recv_timeout(LOADING) {
        Ok(Ok(tracks)) => Ok(tracks),
        Ok(Err(why)) => Err(format!("AVFoundation could not read the video: {why}")),
        Err(_) => Err(format!(
            "AVFoundation did not read the video's tracks in {} seconds",
            LOADING.as_secs()
        )),
    }
}

/// One of AVFoundation's media types, which each system it runs on has.
fn kind(name: Option<&'static AVMediaType>) -> Result<&'static AVMediaType, String> {
    name.ok_or_else(|| "this system's AVFoundation lacks a video's media types".to_owned())
}

/// What a picture is decoded to: NV12 in video range, what H.264 holds, two planes.
fn picture_settings() -> Retained<NSDictionary<NSString, AnyObject>> {
    // SAFETY: a name CoreVideo declares.
    let key = bridged(unsafe { kCVPixelBufferPixelFormatTypeKey });
    let format = NSNumber::new_u32(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
    NSDictionary::from_slices(&[key], &[&*format as &AnyObject])
}

/// What sound is decoded to: interleaved 32-bit floats, its channels and rate the track's own.
fn sound_settings() -> Result<Retained<NSDictionary<NSString, AnyObject>>, String> {
    let lacking = || "this system's AVFoundation lacks a sound's settings".to_owned();
    // SAFETY: names AVFAudio declares, read once each is there.
    let keys = unsafe {
        [
            AVFormatIDKey.ok_or_else(lacking)?,
            AVLinearPCMBitDepthKey.ok_or_else(lacking)?,
            AVLinearPCMIsFloatKey.ok_or_else(lacking)?,
            AVLinearPCMIsBigEndianKey.ok_or_else(lacking)?,
            AVLinearPCMIsNonInterleaved.ok_or_else(lacking)?,
        ]
    };
    let values = [
        NSNumber::new_u32(kAudioFormatLinearPCM),
        NSNumber::new_u32(32),
        NSNumber::new_bool(true),
        NSNumber::new_bool(false),
        NSNumber::new_bool(false),
    ];
    let values: Vec<&AnyObject> = values.iter().map(|value| &**value as &AnyObject).collect();
    Ok(NSDictionary::from_slices(&keys, &values))
}

/// One of CoreVideo's names, as the `NSString` it is.
fn bridged(name: &'static CFString) -> &'static NSString {
    // SAFETY: a CFString is an NSString, the two toll-free bridged ("Toll-Free Bridged Types",
    // Apple's Core Foundation Design Concepts).
    unsafe { &*core::ptr::from_ref(name).cast::<NSString>() }
}

/// What a sample of decoded sound is: its channels and rate.
fn sound_of(sample: &CMSampleBuffer) -> Result<SoundTrack, String> {
    // SAFETY: a sample's own description; the stream description it points into lives as long.
    let described = unsafe {
        let format = sample.format_description().ok_or("a sound with no description")?;
        let described = CMAudioFormatDescriptionGetStreamBasicDescription(&format);
        described.as_ref().copied().ok_or("a sound with no stream description")?
    };
    let channels = u16::try_from(described.mChannelsPerFrame).unwrap_or(0);
    if channels == 0 || described.mSampleRate <= 0.0 {
        return Err("a sound of no channels".into());
    }
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss, reason = "a sound's rate")]
    let rate = described.mSampleRate.round() as u32;
    Ok(SoundTrack { channels, rate })
}

/// A sample of decoded sound as a run: its time, and its floats as they are.
fn run_of(sample: &CMSampleBuffer, channels: u16) -> Result<Run, String> {
    // SAFETY: a sample of decoded sound; its time and its bytes, copied out whole.
    unsafe {
        let time = seconds(sample.presentation_time_stamp());
        let Some(block) = sample.data_buffer() else {
            return Ok(Run { time, samples: Vec::new() });
        };
        let length = block.data_length();
        let mut samples = vec![0f32; length / 4];
        let status = block.copy_data_bytes(
            0,
            samples.len() * 4,
            NonNull::from(samples.as_mut_slice()).cast(),
        );
        if status != 0 {
            return Err(format!("CoreMedia could not copy the sound: error {status}"));
        }
        samples.truncate(samples.len() / usize::from(channels) * usize::from(channels));
        Ok(Run { time, samples })
    }
}

/// A sample of a decoded picture as NV12 with no padding: each plane's rows copied out of the
/// pixel buffer's, which CoreVideo makes longer.
fn picture_of(sample: &CMSampleBuffer) -> Result<Picture, String> {
    // SAFETY: a sample of a decoded picture, its pixel buffer locked to be read and unlocked after;
    // each row copied is within its plane, as the plane's own sizes say.
    unsafe {
        let time = seconds(sample.presentation_time_stamp());
        let image = sample.image_buffer().ok_or("a picture with no image")?;
        let buffer: &CVPixelBuffer = &image;
        if CVPixelBufferGetPixelFormatType(buffer)
            != kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange
        {
            return Err("AVFoundation decoded a picture into another format than asked".into());
        }
        if CVPixelBufferLockBaseAddress(buffer, CVPixelBufferLockFlags::ReadOnly)
            != kCVReturnSuccess
        {
            return Err("CoreVideo could not open a picture to read it".into());
        }
        let (width, height) = (CVPixelBufferGetWidth(buffer), CVPixelBufferGetHeight(buffer));
        let (chroma_width, chroma_height) = (width.div_ceil(2) * 2, height.div_ceil(2));
        let mut planes = [Vec::new(), Vec::new()];
        let mut fits = true;
        for (plane, (bytes, rows)) in
            [(width, height), (chroma_width, chroma_height)].into_iter().enumerate()
        {
            let at = CVPixelBufferGetBaseAddressOfPlane(buffer, plane).cast::<u8>().cast_const();
            let row = CVPixelBufferGetBytesPerRowOfPlane(buffer, plane);
            if at.is_null() || row < bytes || CVPixelBufferGetHeightOfPlane(buffer, plane) < rows {
                fits = false;
                break;
            }
            let copied = &mut planes[plane];
            copied.reserve_exact(bytes * rows);
            for line in 0..rows {
                copied.extend_from_slice(core::slice::from_raw_parts(at.add(line * row), bytes));
            }
        }
        CVPixelBufferUnlockBaseAddress(buffer, CVPixelBufferLockFlags::ReadOnly);
        if !fits {
            return Err("CoreVideo gave a picture smaller than it says".into());
        }
        let [luma, chroma] = planes;
        Ok(Picture {
            time,
            width: u32::try_from(width).unwrap_or(0),
            height: u32::try_from(height).unwrap_or(0),
            luma,
            chroma,
        })
    }
}

/// A time in seconds, as CoreMedia's.
fn time(seconds: f64) -> CMTime {
    /// Steps of a time given: a microsecond, finer than a picture or a sound's run.
    const SCALE: i32 = 1_000_000;
    #[allow(clippy::cast_possible_truncation, reason = "hours of microseconds")]
    let value = (seconds * f64::from(SCALE)).round() as i64;
    CMTime { value, timescale: SCALE, flags: CMTimeFlags::Valid, epoch: 0 }
}

/// A CoreMedia time in seconds; none for one that is not valid.
fn seconds(time: CMTime) -> f64 {
    if time.flags.0 & CMTimeFlags::Valid.0 != 0 && time.timescale > 0 {
        time.value as f64 / f64::from(time.timescale)
    } else {
        0.0
    }
}

/// What the reader says went wrong as `what` was done.
fn failed(reader: &AVAssetReader, what: &str) -> String {
    // SAFETY: a property read.
    let why = unsafe { reader.error() }.map_or_else(
        || "it gave no reason".to_owned(),
        |error| error.localizedDescription().to_string(),
    );
    format!("AVFoundation could not {what}: {why}")
}

/// An error AVFoundation gave as `what` was done, said.
fn said(what: &str, error: &NSError) -> String {
    format!("AVFoundation could not {what}: {}", error.localizedDescription())
}

define_class!(
    /// The delegate of a packed video's asset's resource loader: it hands AVFoundation the video's
    /// bytes from where they are in the pack, on the queue it was given (see the module's notes).
    // SAFETY: NSObject has no requirements of a subclass, and this one implements no Drop.
    #[unsafe(super(NSObject))]
    #[name = "AbyssVideoBytes"]
    #[ivars = Mutex<PackWindow>]
    struct Bytes;

    unsafe impl NSObjectProtocol for Bytes {}

    // SAFETY: the method has the protocol's signature.
    unsafe impl AVAssetResourceLoaderDelegate for Bytes {
        /// Answers a request for the video's bytes at once, on the loader's queue.
        #[unsafe(method(resourceLoader:shouldWaitForLoadingOfRequestedResource:))]
        fn should_wait(
            &self,
            _loader: &AVAssetResourceLoader,
            request: &AVAssetResourceLoadingRequest,
        ) -> bool {
            autoreleasepool(|_| self.answer(request));
            true
        }
    }
);

impl Bytes {
    /// A delegate handing over the bytes of `window`.
    fn new(window: PackWindow) -> Retained<Self> {
        let this = Self::alloc().set_ivars(Mutex::new(window));
        // SAFETY: NSObject's initializer, on an object just allocated.
        unsafe { msg_send![super(this), init] }
    }

    /// Says what the video is and hands over the bytes asked for, a piece at a time, then finishes
    /// the request; or finishes it with why it could not.
    fn answer(&self, request: &AVAssetResourceLoadingRequest) {
        let Ok(mut window) = self.ivars().lock() else {
            // SAFETY: a request not yet finished, finished once.
            unsafe { request.finishLoadingWithError(Some(&error("the video's bytes are lost"))) };
            return;
        };
        let length = window.len();
        // SAFETY: the request's own parts, filled and answered on the loader's queue, which calls
        // this; finished once.
        unsafe {
            if let Some(content) = request.contentInformationRequest() {
                content.setContentType(Some(ns_string!("public.mpeg-4")));
                content.setContentLength(i64::try_from(length).unwrap_or(i64::MAX));
                content.setByteRangeAccessSupported(true);
            }
            if let Some(data) = request.dataRequest() {
                match hand_over(&mut window, request, &data, length) {
                    Ok(true) => {}
                    // Cancelled meanwhile: AVFoundation finished with it.
                    Ok(false) => return,
                    Err(why) => {
                        request.finishLoadingWithError(Some(&error(&why)));
                        return;
                    }
                }
            }
            request.finishLoading();
        }
    }
}

/// Hands `data` the bytes it asks for of `window`, `length` long, a piece at a time and no more
/// than [`AT_ONCE`]; false where the request was cancelled meanwhile.
///
/// # Safety
///
/// `data` is `request`'s, answered on its loader's queue.
unsafe fn hand_over(
    window: &mut PackWindow,
    request: &AVAssetResourceLoadingRequest,
    data: &AVAssetResourceLoadingDataRequest,
    length: u64,
) -> Result<bool, String> {
    // SAFETY: the data request's own properties, and its answers, as the caller says.
    unsafe {
        let from = u64::try_from(data.requestedOffset()).unwrap_or(0).min(length);
        let end = if data.requestsAllDataToEndOfResource() {
            length
        } else {
            from.saturating_add(u64::try_from(data.requestedLength()).unwrap_or(0)).min(length)
        }
        .min(from.saturating_add(AT_ONCE));
        window.seek(SeekFrom::Start(from)).map_err(|why| why.to_string())?;
        let mut piece = vec![0u8; PIECE];
        let mut at = from;
        while at < end {
            if request.isCancelled() {
                return Ok(false);
            }
            let wanted = usize::try_from(end - at).unwrap_or(PIECE).min(PIECE);
            let read = window.read(&mut piece[..wanted]).map_err(|why| why.to_string())?;
            if read == 0 {
                return Err("the video's bytes ended early".into());
            }
            data.respondWithData(&NSData::with_bytes(&piece[..read]));
            at += read as u64;
        }
        Ok(true)
    }
}

/// An error to finish a loading request with, saying `why`.
fn error(why: &str) -> Retained<NSError> {
    let described = NSString::from_str(why);
    // SAFETY: Foundation's key for an error's description, with a string as its value.
    let info = unsafe {
        NSDictionary::from_slices(&[NSLocalizedDescriptionKey], &[&*described as &AnyObject])
    };
    // SAFETY: a domain of the engine's own, a code, and information of the types it takes.
    unsafe {
        NSError::errorWithDomain_code_userInfo(ns_string!("net.abyssengine.video"), 1, Some(&info))
    }
}

#[cfg(all(test, feature = "editor", target_os = "macos"))]
mod tests;
