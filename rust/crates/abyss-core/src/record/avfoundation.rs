//! An MP4 written by AVFoundation's asset writer, which encodes the NV12 frames and 16-bit sound
//! it is given as H.264 and AAC with macOS's own encoders: an input per stream, its output
//! settings saying what is written, then `startWriting`, a session from time zero, each sample
//! appended once its input is ready for more, and `finishWritingWithCompletionHandler`, in the
//! order its documentation gives (`AVAssetWriter.h` and `AVAssetWriterInput.h`, as
//! objc2-av-foundation 0.3.2 binds them in `src/generated/AVAssetWriter.rs` and
//! `src/generated/AVAssetWriterInput.rs`).
//!
//! # Its inputs are told their samples come in real time
//!
//! An input not told so is held not ready while it is ahead of the other in time, so the writer
//! can interleave the two (`readyForMoreMediaData`'s documentation); and each encoder holds back a
//! different number of samples, so one thread appending both in arrival order waits on each in
//! turn forever. Told they come in real time, an input is not ready only while its encoder is
//! busy, which is all the thread waits for. The output is the same: frames encode to the same
//! bytes either way.
//!
//! # Its colors
//!
//! Unlike Windows', macOS's encoder writes the colors it is told into the file (the H.264
//! stream's own color description and the MP4's `colr` box: BT.709's three from 720 rows up, and
//! below that SMPTE 170M's primaries and matrix with BT.709's transfer), so a player need not
//! infer them from the size; they are told what [`VideoSpec::matrix`] picks, so a video is the
//! same on both.

use std::path::{Path, PathBuf};
use std::ptr::NonNull;
use std::sync::mpsc::sync_channel;
use std::time::{Duration, Instant};

use block2::RcBlock;
use objc2::rc::{Retained, autoreleasepool};
use objc2::runtime::AnyObject;
use objc2_av_foundation::{
    AVAssetWriter, AVAssetWriterInput, AVAssetWriterInputPixelBufferAdaptor, AVAssetWriterStatus,
    AVFileTypeMPEG4, AVMediaTypeAudio, AVMediaTypeVideo, AVVideoAverageBitRateKey, AVVideoCodecKey,
    AVVideoCodecTypeH264, AVVideoColorPrimaries_ITU_R_709_2, AVVideoColorPrimaries_SMPTE_C,
    AVVideoColorPrimariesKey, AVVideoColorPropertiesKey, AVVideoCompressionPropertiesKey,
    AVVideoExpectedSourceFrameRateKey, AVVideoHeightKey, AVVideoProfileLevelH264HighAutoLevel,
    AVVideoProfileLevelKey, AVVideoTransferFunction_ITU_R_709_2, AVVideoTransferFunctionKey,
    AVVideoWidthKey, AVVideoYCbCrMatrix_ITU_R_601_4, AVVideoYCbCrMatrix_ITU_R_709_2,
    AVVideoYCbCrMatrixKey,
};
use objc2_avf_audio::{AVEncoderBitRateKey, AVFormatIDKey, AVNumberOfChannelsKey, AVSampleRateKey};
use objc2_core_audio_types::{
    AudioStreamBasicDescription, kAudioFormatFlagIsPacked, kAudioFormatFlagIsSignedInteger,
    kAudioFormatLinearPCM, kAudioFormatMPEG4AAC,
};
use objc2_core_foundation::{CFRetained, CFString, Type};
use objc2_core_media::{
    CMAudioFormatDescriptionCreate, CMAudioSampleBufferCreateReadyWithPacketDescriptions,
    CMBlockBuffer, CMFormatDescription, CMSampleBuffer, CMTime, CMTimeFlags,
    kCMBlockBufferAssureMemoryNowFlag,
};
use objc2_core_video::{
    CVPixelBuffer, CVPixelBufferGetBaseAddressOfPlane, CVPixelBufferGetBytesPerRowOfPlane,
    CVPixelBufferGetHeightOfPlane, CVPixelBufferLockBaseAddress, CVPixelBufferLockFlags,
    CVPixelBufferPool, CVPixelBufferUnlockBaseAddress, kCVPixelBufferHeightKey,
    kCVPixelBufferPixelFormatTypeKey, kCVPixelBufferWidthKey,
    kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange, kCVReturnSuccess,
};
use objc2_foundation::{NSDictionary, NSNumber, NSString, NSURL};

use super::{Matrix, SoundSpec, VideoSpec, nv12};
use crate::error::{AbyssError, AbyssResult};

/// AAC's bits a second: 192 kilobits, as on Windows.
const AAC_BITS_PER_SECOND: u32 = 192_000;

/// How long an input may stay busy before the video is given up: as long as the engine waits for
/// the thread writing it.
const STUCK: Duration = Duration::from_secs(10);

/// An MP4 being written: H.264 pictures given as RGBA, and AAC sound given as two channels of
/// floats, each given its time by how many came before it. Made, written and finished on one
/// thread, as on Windows.
pub struct VideoWriter {
    writer: Retained<AVAssetWriter>,
    video: Retained<AVAssetWriterInput>,
    adaptor: Retained<AVAssetWriterInputPixelBufferAdaptor>,
    /// Each sound track's input, in the file's order.
    sounds: Vec<Sound>,
    spec: VideoSpec,
    pictures: u64,
    converted: Vec<u8>,
    path: PathBuf,
}

/// The sound's input, what its samples are, and how many frames it has been given.
struct Sound {
    input: Retained<AVAssetWriterInput>,
    format: CFRetained<CMFormatDescription>,
    rate: u32,
    frames: u64,
    samples: Vec<i16>,
}

impl VideoWriter {
    /// Opens `path` to write a video of `spec`, with sound of `sound` where there is any, a file
    /// there already written over, as Windows' writer does.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a spec or sound that cannot be made, a file that cannot
    /// be written, or an encoder that refuses them.
    pub fn create(path: &Path, spec: VideoSpec, sound: Option<SoundSpec>) -> AbyssResult<Self> {
        Self::with_tracks(path, spec, sound.as_slice())
    }

    /// Opens `path` to write a video of `spec` with a sound track of each of `sounds`, as
    /// [`create`](Self::create) does with one: a video of several, such as one language each, to
    /// play back.
    ///
    /// # Errors
    ///
    /// As [`create`](Self::create).
    pub(crate) fn with_tracks(
        path: &Path,
        spec: VideoSpec,
        sounds: &[SoundSpec],
    ) -> AbyssResult<Self> {
        spec.check()?;
        for sound in sounds {
            sound.check()?;
        }
        let text = path.to_str().ok_or_else(|| {
            AbyssError::InvalidRecording(format!("{} is not a path macOS can name", path.display()))
        })?;
        // AVFoundation's writer will not write over a file.
        if path.is_file() {
            std::fs::remove_file(path).map_err(|error| {
                AbyssError::InvalidRecording(format!(
                    "{} could not be written over: {error}",
                    path.display()
                ))
            })?;
        }

        autoreleasepool(|_| {
            let url = NSURL::fileURLWithPath(&NSString::from_str(text));
            // SAFETY: a file URL, and a file type AVFoundation declares.
            let writer = unsafe {
                AVAssetWriter::assetWriterWithURL_fileType_error(&url, name(AVFileTypeMPEG4)?)
            }
            .map_err(|error| {
                AbyssError::InvalidRecording(format!(
                    "AVFoundation could not open the file to write it: {}",
                    error.localizedDescription()
                ))
            })?;

            let (video, adaptor) = add_video(&writer, spec)?;
            let sounds = sounds
                .iter()
                .map(|sound| add_sound(&writer, *sound))
                .collect::<AbyssResult<_>>()?;

            // SAFETY: every input added; once.
            if !unsafe { writer.startWriting() } {
                return Err(failed(&writer, "begin writing"));
            }
            // SAFETY: after `startWriting`, once.
            unsafe { writer.startSessionAtSourceTime(time(0, 1)) };

            Ok(Self {
                writer,
                video,
                adaptor,
                sounds,
                spec,
                pictures: 0,
                converted: Vec::new(),
                path: path.to_owned(),
            })
        })
    }

    /// How many pictures it has been given.
    pub fn pictures(&self) -> u64 {
        self.pictures
    }

    /// Its spec.
    pub fn spec(&self) -> VideoSpec {
        self.spec
    }

    /// Where it is written: where it was asked to be.
    pub fn path(&self) -> &Path {
        &self.path
    }

    /// Writes the next picture: `rgba`, the video's size from the top left, `stride` bytes a row.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for fewer bytes than the picture, or an encoder that
    /// refuses it.
    pub fn picture(&mut self, rgba: &[u8], stride: usize) -> AbyssResult<()> {
        let (width, height) = (self.spec.width as usize, self.spec.height as usize);
        if stride < width * 4 || rgba.len() < stride * (height - 1) + width * 4 {
            return Err(AbyssError::InvalidRecording(format!(
                "a picture of {width} by {height} was given {} bytes, {stride} a row",
                rgba.len()
            )));
        }

        let matrix = self.spec.matrix();
        nv12(rgba, stride, self.spec.width, self.spec.height, matrix, &mut self.converted);
        autoreleasepool(|_| {
            let buffer = self.pixel_buffer()?;
            fill(&buffer, &self.converted, width, height)?;
            wait(&self.writer, &self.video, "encode a picture")?;
            let at = time(self.pictures, self.spec.fps);
            // SAFETY: a pixel buffer of the adaptor's pool, filled, its input ready, at a time
            // after the last.
            if unsafe { self.adaptor.appendPixelBuffer_withPresentationTime(&buffer, at) } {
                Ok(())
            } else {
                Err(failed(&self.writer, "encode a picture"))
            }
        })?;
        self.pictures += 1;
        Ok(())
    }

    /// Writes the next run of sound: frames of two channels, each between -1 and 1. Nothing where
    /// the video has no sound.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for an encoder that refuses it.
    pub fn sound(&mut self, frames: &[[f32; 2]]) -> AbyssResult<()> {
        self.sound_of(0, frames)
    }

    /// Writes the next run of sound of the sound track at `track`, as [`sound`](Self::sound) does
    /// of the first. Nothing where the video has no such track.
    ///
    /// # Errors
    ///
    /// As [`sound`](Self::sound).
    pub(crate) fn sound_of(&mut self, track: usize, frames: &[[f32; 2]]) -> AbyssResult<()> {
        let Some(sound) = self.sounds.get_mut(track) else {
            return Ok(());
        };
        if frames.is_empty() {
            return Ok(());
        }

        sound.samples.clear();
        for frame in frames {
            for channel in frame {
                #[allow(clippy::cast_possible_truncation, reason = "held between -1 and 1")]
                let sample = (channel.clamp(-1.0, 1.0) * 32767.0).round() as i16;
                sound.samples.push(sample);
            }
        }
        autoreleasepool(|_| {
            let sample = sound.sample()?;
            wait(&self.writer, &sound.input, "encode the sound")?;
            // SAFETY: a sample of the input's format, its input ready, at a time after the last.
            if unsafe { sound.input.appendSampleBuffer(&sample) } {
                Ok(())
            } else {
                Err(failed(&self.writer, "encode the sound"))
            }
        })?;
        sound.frames += frames.len() as u64;
        Ok(())
    }

    /// Finishes the file, which is not a video until then.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a video given no pictures, or one the writer could not
    /// finish.
    pub fn finish(self) -> AbyssResult<()> {
        if self.pictures == 0 {
            return Err(AbyssError::InvalidRecording(
                "a video of no pictures is not written".into(),
            ));
        }
        autoreleasepool(|_| {
            // SAFETY: once each, after its last sample.
            unsafe {
                self.video.markAsFinished();
                for sound in &self.sounds {
                    sound.input.markAsFinished();
                }
            }
            let (done, finished) = sync_channel(1);
            let handler = RcBlock::new(move || {
                let _ = done.try_send(());
            });
            // SAFETY: every input finished, nothing appended meanwhile; the handler only sends on
            // a channel, from whichever thread it is called on.
            unsafe { self.writer.finishWritingWithCompletionHandler(&handler) };
            let _ = finished.recv();
            // SAFETY: a property read, the writing done.
            if unsafe { self.writer.status() } == AVAssetWriterStatus::Completed {
                Ok(())
            } else {
                Err(failed(&self.writer, "finish the file"))
            }
        })
    }

    /// A pixel buffer of the adaptor's pool: NV12, the video's size.
    fn pixel_buffer(&self) -> AbyssResult<CFRetained<CVPixelBuffer>> {
        // SAFETY: a property read, after `startWriting`, when the pool is there.
        let pool = unsafe { self.adaptor.pixelBufferPool() }
            .ok_or_else(|| failed(&self.writer, "make room for a picture"))?;
        let mut buffer: *mut CVPixelBuffer = core::ptr::null_mut();
        // SAFETY: an out pointer for the buffer made.
        let status = unsafe {
            CVPixelBufferPool::create_pixel_buffer(None, &pool, NonNull::from(&mut buffer))
        };
        made(status, buffer, "CoreVideo could not make room for a picture")
    }
}

impl Drop for VideoWriter {
    /// A video left unfinished, refused or given no pictures, is not left half written.
    fn drop(&mut self) {
        // SAFETY: a property read, and the cancel of what is still being written.
        unsafe {
            if self.writer.status() == AVAssetWriterStatus::Writing {
                self.writer.cancelWriting();
            }
        }
    }
}

impl Sound {
    /// Its samples as one sample of sound, at the time of the frames before them.
    fn sample(&self) -> AbyssResult<CFRetained<CMSampleBuffer>> {
        let length = self.samples.len() * 2;
        let mut block: *mut CMBlockBuffer = core::ptr::null_mut();
        // SAFETY: a block of `length` bytes the call allocates now, and an out pointer for it.
        let status = unsafe {
            CMBlockBuffer::create_with_memory_block(
                None,
                core::ptr::null_mut(),
                length,
                None,
                core::ptr::null(),
                0,
                length,
                kCMBlockBufferAssureMemoryNowFlag,
                NonNull::from(&mut block),
            )
        };
        let block = made(status, block, "CoreMedia could not make room for the sound")?;
        // SAFETY: `length` bytes copied into a block as long.
        let status = unsafe {
            CMBlockBuffer::replace_data_bytes(
                NonNull::from(self.samples.as_slice()).cast(),
                &block,
                0,
                length,
            )
        };
        if status != 0 {
            return Err(AbyssError::InvalidRecording(format!(
                "CoreMedia could not copy the sound: error {status}"
            )));
        }

        let mut sample: *mut CMSampleBuffer = core::ptr::null_mut();
        #[allow(clippy::cast_possible_wrap, reason = "seconds of frames")]
        let frames = (self.samples.len() / 2) as isize;
        // SAFETY: a block of whole frames in the format described, and an out pointer for the
        // sample.
        let status = unsafe {
            CMAudioSampleBufferCreateReadyWithPacketDescriptions(
                None,
                &block,
                &self.format,
                frames,
                time(self.frames, self.rate),
                core::ptr::null(),
                NonNull::from(&mut sample),
            )
        };
        made(status, sample, "CoreMedia could not time the sound")
    }
}

/// Waits while `input`'s encoder is busy; an error where the writer has failed meanwhile, or where
/// it stays busy too long.
fn wait(writer: &AVAssetWriter, input: &AVAssetWriterInput, what: &str) -> AbyssResult<()> {
    let started = Instant::now();
    // SAFETY: property reads.
    while !unsafe { input.isReadyForMoreMediaData() } {
        // SAFETY: as above.
        if unsafe { writer.status() } == AVAssetWriterStatus::Failed {
            return Err(failed(writer, what));
        }
        if started.elapsed() > STUCK {
            return Err(AbyssError::InvalidRecording(format!(
                "AVFoundation could not {what}: its encoder was busy for {} seconds",
                STUCK.as_secs()
            )));
        }
        std::thread::sleep(Duration::from_millis(1));
    }
    Ok(())
}

/// What the writer says went wrong as `what` was done.
fn failed(writer: &AVAssetWriter, what: &str) -> AbyssError {
    // SAFETY: a property read.
    let why = unsafe { writer.error() }.map_or_else(
        || "it gave no reason".to_owned(),
        |error| error.localizedDescription().to_string(),
    );
    AbyssError::InvalidRecording(format!("AVFoundation could not {what}: {why}"))
}

/// An object a CoreVideo or CoreMedia function made, or `failed` and the error it gave.
fn made<T: Type>(status: i32, made: *mut T, failed: &str) -> AbyssResult<CFRetained<T>> {
    match NonNull::new(made) {
        // SAFETY: an object the call made and handed over, its one reference now this one's.
        Some(made) if status == 0 => Ok(unsafe { CFRetained::from_raw(made) }),
        _ => Err(AbyssError::InvalidRecording(format!("{failed}: error {status}"))),
    }
}

/// `value` over `scale` seconds.
fn time(value: u64, scale: u32) -> CMTime {
    #[allow(clippy::cast_possible_wrap, reason = "hours of frames, and a rate")]
    CMTime { value: value as i64, timescale: scale as i32, flags: CMTimeFlags::Valid, epoch: 0 }
}

/// One of AVFoundation's names, which each macOS it runs on has.
pub(super) fn name(name: Option<&'static NSString>) -> AbyssResult<&'static NSString> {
    name.ok_or_else(|| {
        AbyssError::InvalidRecording("this macOS's AVFoundation lacks a video's settings".into())
    })
}

/// One of CoreVideo's names, as the `NSString` it is.
pub(super) fn bridged(name: &'static CFString) -> &'static NSString {
    // SAFETY: a CFString is an NSString, the two toll-free bridged ("Toll-Free Bridged Types",
    // Apple's Core Foundation Design Concepts).
    unsafe { &*core::ptr::from_ref(name).cast::<NSString>() }
}

/// A dictionary of settings.
pub(super) fn settings(
    entries: &[(&NSString, &AnyObject)],
) -> Retained<NSDictionary<NSString, AnyObject>> {
    let keys: Vec<&NSString> = entries.iter().map(|(key, _)| *key).collect();
    let values: Vec<&AnyObject> = entries.iter().map(|(_, value)| *value).collect();
    NSDictionary::from_slices(&keys, &values)
}

/// The video's input, H.264 at High profile in the colors of `spec.matrix()`, and what it is given
/// NV12 through.
fn add_video(
    writer: &AVAssetWriter,
    spec: VideoSpec,
) -> AbyssResult<(Retained<AVAssetWriterInput>, Retained<AVAssetWriterInputPixelBufferAdaptor>)> {
    // SAFETY: names AVFoundation declares, read once each is there.
    let output = unsafe {
        let (primaries, matrix) = match spec.matrix() {
            Matrix::Bt709 => (AVVideoColorPrimaries_ITU_R_709_2, AVVideoYCbCrMatrix_ITU_R_709_2),
            Matrix::Bt601 => (AVVideoColorPrimaries_SMPTE_C, AVVideoYCbCrMatrix_ITU_R_601_4),
        };
        let colors = settings(&[
            (name(AVVideoColorPrimariesKey)?, name(primaries)?),
            (name(AVVideoTransferFunctionKey)?, name(AVVideoTransferFunction_ITU_R_709_2)?),
            (name(AVVideoYCbCrMatrixKey)?, name(matrix)?),
        ]);
        let compression = settings(&[
            (name(AVVideoAverageBitRateKey)?, &NSNumber::new_u32(spec.bitrate)),
            (name(AVVideoProfileLevelKey)?, name(AVVideoProfileLevelH264HighAutoLevel)?),
            (name(AVVideoExpectedSourceFrameRateKey)?, &NSNumber::new_u32(spec.fps)),
        ]);
        settings(&[
            (name(AVVideoCodecKey)?, name(AVVideoCodecTypeH264)?),
            (name(AVVideoWidthKey)?, &NSNumber::new_u32(spec.width)),
            (name(AVVideoHeightKey)?, &NSNumber::new_u32(spec.height)),
            (name(AVVideoColorPropertiesKey)?, &colors),
            (name(AVVideoCompressionPropertiesKey)?, &compression),
        ])
    };
    // SAFETY: names CoreVideo declares.
    let given = unsafe {
        settings(&[
            (
                bridged(kCVPixelBufferPixelFormatTypeKey),
                &NSNumber::new_u32(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange),
            ),
            (bridged(kCVPixelBufferWidthKey), &NSNumber::new_u32(spec.width)),
            (bridged(kCVPixelBufferHeightKey), &NSNumber::new_u32(spec.height)),
        ])
    };

    // SAFETY: a media type AVFoundation declares, settings of the types its documentation gives
    // each, and an input not yet added.
    let (input, adaptor) = unsafe {
        let input = AVAssetWriterInput::assetWriterInputWithMediaType_outputSettings(
            name(AVMediaTypeVideo)?,
            Some(&output),
        );
        input.setExpectsMediaDataInRealTime(true);
        let adaptor = AVAssetWriterInputPixelBufferAdaptor::assetWriterInputPixelBufferAdaptorWithAssetWriterInput_sourcePixelBufferAttributes(&input, Some(&given));
        (input, adaptor)
    };
    add(writer, &input, "encode its pictures as H.264")?;
    Ok((input, adaptor))
}

/// The sound's input: AAC written, sixteen-bit samples of two channels given.
fn add_sound(writer: &AVAssetWriter, sound: SoundSpec) -> AbyssResult<Sound> {
    // SAFETY: names AVFAudio declares, read once each is there.
    let output = unsafe {
        settings(&[
            (name(AVFormatIDKey)?, &NSNumber::new_u32(kAudioFormatMPEG4AAC)),
            (name(AVSampleRateKey)?, &NSNumber::new_f64(f64::from(sound.rate))),
            (name(AVNumberOfChannelsKey)?, &NSNumber::new_u32(2)),
            (name(AVEncoderBitRateKey)?, &NSNumber::new_u32(AAC_BITS_PER_SECOND)),
        ])
    };

    let given = AudioStreamBasicDescription {
        mSampleRate: f64::from(sound.rate),
        mFormatID: kAudioFormatLinearPCM,
        mFormatFlags: kAudioFormatFlagIsSignedInteger | kAudioFormatFlagIsPacked,
        mBytesPerPacket: 4,
        mFramesPerPacket: 1,
        mBytesPerFrame: 4,
        mChannelsPerFrame: 2,
        mBitsPerChannel: 16,
        mReserved: 0,
    };
    let mut format: *const CMFormatDescription = core::ptr::null();
    // SAFETY: a description alive for the call, no layout, cookie or extensions, and an out
    // pointer for the format made.
    let status = unsafe {
        CMAudioFormatDescriptionCreate(
            None,
            NonNull::from(&given),
            0,
            core::ptr::null(),
            0,
            core::ptr::null(),
            None,
            NonNull::from(&mut format),
        )
    };
    let format = made(status, format.cast_mut(), "CoreMedia could not describe the sound")?;

    // SAFETY: as for the video's.
    let input = unsafe {
        let input =
            AVAssetWriterInput::assetWriterInputWithMediaType_outputSettings_sourceFormatHint(
                name(AVMediaTypeAudio)?,
                Some(&output),
                Some(&format),
            );
        input.setExpectsMediaDataInRealTime(true);
        input
    };
    add(writer, &input, "encode its sound as AAC")?;
    Ok(Sound { input, format, rate: sound.rate, frames: 0, samples: Vec::new() })
}

/// Adds `input` to the writer, where it will take it.
fn add(writer: &AVAssetWriter, input: &AVAssetWriterInput, what: &str) -> AbyssResult<()> {
    // SAFETY: an input made with settings of the types their documentation gives, before writing.
    unsafe {
        if !writer.canAddInput(input) {
            return Err(AbyssError::InvalidRecording(format!(
                "AVFoundation could not {what}: its writer will not take the settings"
            )));
        }
        writer.addInput(input);
    }
    Ok(())
}

/// Copies an NV12 picture, `width` by `height`, into `buffer` plane by plane and row by row, each
/// row as long as the buffer's are: CoreVideo's are often longer.
fn fill(buffer: &CVPixelBuffer, nv12: &[u8], width: usize, height: usize) -> AbyssResult<()> {
    // SAFETY: a buffer of the adaptor's, locked for writing and unlocked after.
    let status = unsafe { CVPixelBufferLockBaseAddress(buffer, CVPixelBufferLockFlags(0)) };
    if status != kCVReturnSuccess {
        return Err(AbyssError::InvalidRecording(format!(
            "CoreVideo could not open a picture to fill it: error {status}"
        )));
    }
    let (luma, chroma) = nv12.split_at(width * height);
    let mut fits = true;
    for (plane, bytes, rows) in [(0, luma, height), (1, chroma, height / 2)] {
        let at = CVPixelBufferGetBaseAddressOfPlane(buffer, plane).cast::<u8>();
        let row = CVPixelBufferGetBytesPerRowOfPlane(buffer, plane);
        if at.is_null() || row < width || CVPixelBufferGetHeightOfPlane(buffer, plane) < rows {
            fits = false;
            break;
        }
        for (index, line) in bytes.chunks_exact(width).take(rows).enumerate() {
            // SAFETY: a row of `width` bytes into a locked plane of at least `rows` rows each
            // `row` bytes long, `row` at least `width`.
            unsafe { core::ptr::copy_nonoverlapping(line.as_ptr(), at.add(index * row), width) };
        }
    }
    // SAFETY: once, as it was locked.
    unsafe { CVPixelBufferUnlockBaseAddress(buffer, CVPixelBufferLockFlags(0)) };
    if fits {
        Ok(())
    } else {
        Err(AbyssError::InvalidRecording("CoreVideo gave a picture smaller than the video".into()))
    }
}
