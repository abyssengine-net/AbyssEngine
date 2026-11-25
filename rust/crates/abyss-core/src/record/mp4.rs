//! An MP4 written by Media Foundation's sink writer, which encodes the NV12 pictures and sixteen-bit
//! sound it is given as H.264 and AAC with Windows' own encoders: each stream's output type, then
//! the type it is given, then `BeginWriting`, the samples and `Finalize`, the order its
//! documentation gives ("Tutorial: Using the Sink Writer to Encode Video", Microsoft Learn).

use std::path::{Path, PathBuf};

use windows::Win32::Media::MediaFoundation::{
    IMFAttributes, IMFMediaType, IMFSinkWriter, MF_LOW_LATENCY, MF_MT_ALL_SAMPLES_INDEPENDENT,
    MF_MT_AUDIO_AVG_BYTES_PER_SECOND, MF_MT_AUDIO_BITS_PER_SAMPLE, MF_MT_AUDIO_BLOCK_ALIGNMENT,
    MF_MT_AUDIO_NUM_CHANNELS, MF_MT_AUDIO_SAMPLES_PER_SECOND, MF_MT_AVG_BITRATE,
    MF_MT_DEFAULT_STRIDE, MF_MT_FRAME_RATE, MF_MT_FRAME_SIZE, MF_MT_INTERLACE_MODE,
    MF_MT_MAJOR_TYPE, MF_MT_MPEG2_PROFILE, MF_MT_PIXEL_ASPECT_RATIO, MF_MT_SUBTYPE,
    MF_MT_TRANSFER_FUNCTION, MF_MT_VIDEO_NOMINAL_RANGE, MF_MT_VIDEO_PRIMARIES, MF_MT_YUV_MATRIX,
    MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, MFAudioFormat_AAC, MFAudioFormat_PCM,
    MFMediaType_Audio, MFMediaType_Video, MFNominalRange_16_235, MFVideoFormat_H264,
    MFVideoFormat_NV12, MFVideoInterlace_Progressive, MFVideoPrimaries_BT709,
    MFVideoPrimaries_SMPTE170M, MFVideoTransFunc_709, MFVideoTransferMatrix_BT601,
    MFVideoTransferMatrix_BT709, eAVEncH264VProfile_High,
};
use windows::Win32::System::Com::{COINIT_MULTITHREADED, CoInitializeEx, CoUninitialize};
use windows::core::HSTRING;

use super::mf::{Functions, failed, functions};
use super::{Matrix, SoundSpec, VideoSpec, nv12};
use crate::error::{AbyssError, AbyssResult};

/// AAC's bytes a second: 192 kilobits, the most Windows' encoder takes for two channels.
const AAC_BYTES_PER_SECOND: u32 = 24_000;

/// A call that failed as `what` was done, said as Media Foundation's.
fn tried<T>(result: windows::core::Result<T>, what: &str) -> AbyssResult<T> {
    result.map_err(|error| failed(what, &error))
}

/// Media Foundation, and COM under it, started on the thread a video is written on, and stopped as
/// it goes.
pub(super) struct Started {
    pub(super) functions: &'static Functions,
    com: bool,
}

impl Started {
    pub(super) fn new() -> AbyssResult<Self> {
        let functions = functions()?;
        // SAFETY: COM on this thread, in the multithreaded apartment Media Foundation's objects are
        // used from: S_FALSE where it was already, and a refusal where the thread is in another,
        // which is left as it is and not uninitialized.
        let com = unsafe { CoInitializeEx(None, COINIT_MULTITHREADED) }.is_ok();
        if let Err(error) = functions.startup() {
            if com {
                // SAFETY: once for the initialization above.
                unsafe { CoUninitialize() };
            }
            return Err(error);
        }
        Ok(Self { functions, com })
    }
}

impl Drop for Started {
    fn drop(&mut self) {
        self.functions.shutdown();
        if self.com {
            // SAFETY: once for the initialization `new` made.
            unsafe { CoUninitialize() };
        }
    }
}

/// An MP4 being written: H.264 pictures given as RGBA, and AAC sound given as two channels of
/// floats, each given its time by how many came before it ([`VideoSpec::time_of`]). Made, written
/// and finished on one thread, as COM's objects are used from the thread they were made on.
pub struct VideoWriter {
    // Before `started`, so it is let go of before Media Foundation stops.
    writer: IMFSinkWriter,
    video: u32,
    sound: Option<(u32, SoundSpec)>,
    spec: VideoSpec,
    pictures: u64,
    frames: u64,
    converted: Vec<u8>,
    samples: Vec<u8>,
    path: PathBuf,
    started: Started,
}

impl VideoWriter {
    /// Opens `path` to write a video of `spec`, with sound of `sound` where there is any: on the
    /// GPU's encoder where it has one that takes it, and Windows' own on the processor otherwise.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a spec or sound that cannot be made, a Windows without
    /// Media Foundation, a file that cannot be written, or an encoder that refuses them.
    pub fn create(path: &Path, spec: VideoSpec, sound: Option<SoundSpec>) -> AbyssResult<Self> {
        spec.check()?;
        if let Some(sound) = sound {
            sound.check()?;
        }

        let started = Started::new()?;
        let opened = Self::open(&started, path, spec, sound, true)
            .or_else(|_| Self::open(&started, path, spec, sound, false))?;
        let (writer, video, sound) = opened;

        Ok(Self {
            writer,
            video,
            sound,
            spec,
            pictures: 0,
            frames: 0,
            converted: Vec::new(),
            samples: Vec::new(),
            path: path.to_owned(),
            started,
        })
    }

    #[allow(clippy::type_complexity, reason = "the writer and its streams, once")]
    fn open(
        started: &Started,
        path: &Path,
        spec: VideoSpec,
        sound: Option<SoundSpec>,
        hardware: bool,
    ) -> AbyssResult<(IMFSinkWriter, u32, Option<(u32, SoundSpec)>)> {
        let mf = started.functions;
        let attributes = mf.attributes(2)?;
        tried(
            // SAFETY: a key and a value on attributes alive for the call.
            unsafe {
                attributes.SetUINT32(&MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, u32::from(hardware))
            },
            "ask for the GPU's encoder",
        )?;
        // Each picture written in its own order, none held back to be told from later ones: on the
        // processor, Windows' encoder otherwise put a video's first picture a picture late.
        // SAFETY: as above.
        tried(unsafe { attributes.SetUINT32(&MF_LOW_LATENCY, 1) }, "ask for no delay")?;

        let writer = mf.sink_writer(&HSTRING::from(path), &attributes)?;
        let video = add_video(mf, &writer, spec)?;
        let sound = match sound {
            Some(sound) => Some((add_sound(mf, &writer, sound)?, sound)),
            None => None,
        };
        // SAFETY: every stream given its types.
        tried(unsafe { writer.BeginWriting() }, "begin writing")?;
        Ok((writer, video, sound))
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
        let (time, duration) = self.spec.time_of(self.pictures);
        write(self.started.functions, &self.writer, self.video, &self.converted, time, duration)?;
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
        let Some((stream, spec)) = self.sound else {
            return Ok(());
        };
        if frames.is_empty() {
            return Ok(());
        }

        self.samples.clear();
        for frame in frames {
            for channel in frame {
                #[allow(clippy::cast_possible_truncation, reason = "held between -1 and 1")]
                let sample = (channel.clamp(-1.0, 1.0) * 32767.0).round() as i16;
                self.samples.extend_from_slice(&sample.to_le_bytes());
            }
        }

        let at = |frames: u64| (u128::from(frames) * 10_000_000 / u128::from(spec.rate)) as i64;
        let end = self.frames + frames.len() as u64;
        let (time, duration) = (at(self.frames), at(end) - at(self.frames));
        write(self.started.functions, &self.writer, stream, &self.samples, time, duration)?;
        self.frames = end;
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
        // SAFETY: after `BeginWriting`, once.
        tried(unsafe { self.writer.Finalize() }, "finish the file")
    }
}

/// Sets each of `values` on `media`.
fn set(
    media: &IMFMediaType,
    guids: &[(&windows::core::GUID, &windows::core::GUID)],
    numbers: &[(&windows::core::GUID, u32)],
    pairs: &[(&windows::core::GUID, u64)],
) -> AbyssResult<()> {
    for (key, value) in guids {
        // SAFETY: a key and a value, on a media type alive for the call.
        tried(unsafe { media.SetGUID(*key, *value) }, "describe a stream")?;
    }
    for (key, value) in numbers {
        // SAFETY: as above.
        tried(unsafe { media.SetUINT32(*key, *value) }, "describe a stream")?;
    }
    for (key, value) in pairs {
        // SAFETY: as above.
        tried(unsafe { media.SetUINT64(*key, *value) }, "describe a stream")?;
    }
    Ok(())
}

/// Two numbers as one of Media Foundation's attributes holds them, the first in the high half.
fn pair(high: u32, low: u32) -> u64 {
    (u64::from(high) << 32) | u64::from(low)
}

/// The colors of a stream in `matrix`'s numbers in a limited range, as [`nv12`] makes them.
fn colors(matrix: Matrix) -> [(&'static windows::core::GUID, u32); 5] {
    let (yuv, primaries) = match matrix {
        Matrix::Bt709 => (MFVideoTransferMatrix_BT709.0, MFVideoPrimaries_BT709.0),
        Matrix::Bt601 => (MFVideoTransferMatrix_BT601.0, MFVideoPrimaries_SMPTE170M.0),
    };
    [
        (&MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive.0 as u32),
        (&MF_MT_YUV_MATRIX, yuv as u32),
        (&MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235.0 as u32),
        (&MF_MT_VIDEO_PRIMARIES, primaries as u32),
        (&MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709.0 as u32),
    ]
}

/// The video's stream: H.264 at High profile written, NV12 given.
fn add_video(mf: &Functions, writer: &IMFSinkWriter, spec: VideoSpec) -> AbyssResult<u32> {
    let shape = [
        (&MF_MT_FRAME_SIZE, pair(spec.width, spec.height)),
        (&MF_MT_FRAME_RATE, pair(spec.fps, 1)),
        (&MF_MT_PIXEL_ASPECT_RATIO, pair(1, 1)),
    ];

    let output = mf.media_type()?;
    let mut numbers = colors(spec.matrix()).to_vec();
    numbers.push((&MF_MT_AVG_BITRATE, spec.bitrate));
    numbers.push((&MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_High.0 as u32));
    set(
        &output,
        &[(&MF_MT_MAJOR_TYPE, &MFMediaType_Video), (&MF_MT_SUBTYPE, &MFVideoFormat_H264)],
        &numbers,
        &shape,
    )?;
    // SAFETY: a media type alive for the call.
    let stream = tried(unsafe { writer.AddStream(&output) }, "add the video's stream")?;

    let input = mf.media_type()?;
    let mut numbers = colors(spec.matrix()).to_vec();
    numbers.push((&MF_MT_DEFAULT_STRIDE, spec.width));
    set(
        &input,
        &[(&MF_MT_MAJOR_TYPE, &MFMediaType_Video), (&MF_MT_SUBTYPE, &MFVideoFormat_NV12)],
        &numbers,
        &shape,
    )?;
    tried(
        // SAFETY: as above; no encoding parameters.
        unsafe { writer.SetInputMediaType(stream, &input, None::<&IMFAttributes>) },
        "encode its pictures as H.264",
    )?;
    Ok(stream)
}

/// The sound's stream: AAC written, sixteen-bit samples of two channels given.
fn add_sound(mf: &Functions, writer: &IMFSinkWriter, sound: SoundSpec) -> AbyssResult<u32> {
    let output = mf.media_type()?;
    set(
        &output,
        &[(&MF_MT_MAJOR_TYPE, &MFMediaType_Audio), (&MF_MT_SUBTYPE, &MFAudioFormat_AAC)],
        &[
            (&MF_MT_AUDIO_BITS_PER_SAMPLE, 16),
            (&MF_MT_AUDIO_SAMPLES_PER_SECOND, sound.rate),
            (&MF_MT_AUDIO_NUM_CHANNELS, 2),
            (&MF_MT_AUDIO_AVG_BYTES_PER_SECOND, AAC_BYTES_PER_SECOND),
        ],
        &[],
    )?;
    // SAFETY: a media type alive for the call.
    let stream = tried(unsafe { writer.AddStream(&output) }, "add the sound's stream")?;

    let input = mf.media_type()?;
    set(
        &input,
        &[(&MF_MT_MAJOR_TYPE, &MFMediaType_Audio), (&MF_MT_SUBTYPE, &MFAudioFormat_PCM)],
        &[
            (&MF_MT_AUDIO_BITS_PER_SAMPLE, 16),
            (&MF_MT_AUDIO_SAMPLES_PER_SECOND, sound.rate),
            (&MF_MT_AUDIO_NUM_CHANNELS, 2),
            (&MF_MT_AUDIO_BLOCK_ALIGNMENT, 4),
            (&MF_MT_AUDIO_AVG_BYTES_PER_SECOND, sound.rate * 4),
            (&MF_MT_ALL_SAMPLES_INDEPENDENT, 1),
        ],
        &[],
    )?;
    tried(
        // SAFETY: as above; no encoding parameters.
        unsafe { writer.SetInputMediaType(stream, &input, None::<&IMFAttributes>) },
        "encode its sound as AAC",
    )?;
    Ok(stream)
}

/// Writes `bytes` to `stream` as one sample, shown at `time` for `duration`.
fn write(
    mf: &Functions,
    writer: &IMFSinkWriter,
    stream: u32,
    bytes: &[u8],
    time: i64,
    duration: i64,
) -> AbyssResult<()> {
    let length = u32::try_from(bytes.len()).map_err(|_| {
        AbyssError::InvalidRecording(format!("{} bytes are too many for a sample", bytes.len()))
    })?;
    let buffer = mf.memory_buffer(length)?;
    let mut at = core::ptr::null_mut();
    // SAFETY: a buffer of `length` bytes, locked for the copy and unlocked after.
    unsafe {
        tried(buffer.Lock(&raw mut at, None, None), "lock a buffer")?;
        core::ptr::copy_nonoverlapping(bytes.as_ptr(), at, bytes.len());
        tried(buffer.Unlock(), "unlock a buffer")?;
        tried(buffer.SetCurrentLength(length), "fill a buffer")?;
    }

    let sample = mf.sample()?;
    // SAFETY: a sample and a buffer alive for the calls, given to the writer, which keeps its own
    // references to what it still needs.
    unsafe {
        tried(sample.AddBuffer(&buffer), "fill a sample")?;
        tried(sample.SetSampleTime(time), "time a sample")?;
        tried(sample.SetSampleDuration(duration), "time a sample")?;
        tried(writer.WriteSample(stream, &sample), "encode a sample")
    }
}
