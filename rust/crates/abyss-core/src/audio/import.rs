//! A sound clip imported: read whole, mixed to one channel if asked, its sample rate lowered if
//! asked, and written again as Ogg Vorbis, IMA ADPCM or 16-bit PCM, into the project's cache.
//!
//! # As Encoded, unless asked
//!
//! A clip nobody asked to compress is played and packed as its file encodes it, and never
//! comes here. One asked for Vorbis, ADPCM or PCM is imported by the editor in the background, as a
//! texture is, and the editor and a built game play the import in its place.
//!
//! # What each makes
//!
//! - **Vorbis**: Ogg Vorbis through `vorbis_rs`'s libvorbis, its quality from 1 to 100 spread over
//!   Vorbis's own range from -0.2 to 1. The smallest, and decoded as it plays.
//! - **ADPCM**: IMA ADPCM in a WAV, four bits a sample, a quarter of 16-bit PCM and cheap to
//!   decode; what short sounds played often are made of.
//! - **PCM**: 16-bit PCM in a WAV: the largest, and nothing to decode.
//!
//! A lower sample rate is made by `rubato`'s FFT resampler, which filters what the new rate cannot
//! hold rather than folding it back; a higher one is not made, there being nothing to gain. A clip
//! mixed to mono is its channels' mean. Kira plays one channel or two, so a clip of more is
//! refused.
//!
//! The same file and settings make the same bytes, so a cache can be compared and a pack built
//! again unchanged: the Ogg stream's serial is fixed, where `vorbis_rs` would draw a random one.
//!
//! # As long as it was
//!
//! IMA ADPCM is written in blocks, the last filled out past the clip's end, and Symphonia reads a
//! WAV a whole block at a time. So the WAV says how many frames it holds in its `fact` chunk, and a
//! clip read whole is cut to it ([`stated_frames`]), here and as the engine loads one, where a
//! streamed one stops at it already; a looping clip would otherwise loop with a gap.

use std::io::Cursor;
#[cfg(feature = "editor")]
use std::num::{NonZeroU8, NonZeroU32};
#[cfg(feature = "editor")]
use std::path::Path;

#[cfg(feature = "editor")]
use rubato::audioadapter_buffers::direct::SequentialSliceOfVecs;
#[cfg(feature = "editor")]
use rubato::{Fft, FixedSync, Resampler};
use symphonia::core::audio::conv::{FromSample, IntoSample};
use symphonia::core::audio::sample::Sample;
use symphonia::core::audio::{Audio, AudioBuffer, GenericAudioBufferRef};
use symphonia::core::codecs::CodecParameters;
use symphonia::core::formats::TrackType;
use symphonia::core::io::MediaSourceStream;
#[cfg(feature = "editor")]
use vorbis_rs::{VorbisBitrateManagementStrategy, VorbisEncoderBuilder};

use crate::error::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// The importer's version: an import made by another is made again.
pub const IMPORTER_VERSION: u32 = 1;

/// What the serial of every Ogg stream an import writes is: `Abys`, read as a number.
#[cfg(feature = "editor")]
const STREAM_SERIAL: i32 = 0x4162_7973;

/// How many frames a resampler or an encoder is handed at once.
#[cfg(feature = "editor")]
const CHUNK: usize = 4096;

/// How a clip is encoded as it is imported: what its import settings call its Compression Format.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
pub enum AudioCompression {
    /// As its file encodes it, which is not imported.
    #[default]
    AsEncoded = 0,
    /// Ogg Vorbis, at a quality.
    Vorbis = 1,
    /// IMA ADPCM, four bits a sample.
    Adpcm = 2,
    /// 16-bit PCM.
    Pcm = 3,
}

impl AudioCompression {
    /// The compression the ABI numbers `code`, if it numbers one.
    pub fn from_code(code: u32) -> Option<Self> {
        [Self::AsEncoded, Self::Vorbis, Self::Adpcm, Self::Pcm]
            .into_iter()
            .find(|&compression| compression as u32 == code)
    }

    /// The extension of the file an import of it is, without its dot.
    pub fn extension(self) -> &'static str {
        match self {
            Self::Vorbis => "ogg",
            _ => "wav",
        }
    }
}

/// What a clip's import settings say of how it is imported. `#[repr(C)]`, 16 bytes, mirrored in
/// C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct AudioImportSettings {
    /// How it is encoded: an [`AudioCompression`].
    pub compression: u32,
    /// Vorbis's quality, from 1 to 100; read for Vorbis alone.
    pub quality: u32,
    /// The sample rate it is lowered to, in hertz; zero, or one no lower than its own, keeps
    /// its own.
    pub sample_rate: u32,
    /// Not zero to mix it to one channel.
    pub force_to_mono: u32,
}

impl AudioImportSettings {
    /// How it is encoded.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for a compression the engine does not have.
    pub fn compression(&self) -> AbyssResult<AudioCompression> {
        AudioCompression::from_code(self.compression).ok_or_else(|| {
            AbyssError::InvalidAudio(format!("{} is no compression format", self.compression))
        })
    }
}

/// What an import made: how long it is, how much of it there is, and what it was made from.
/// `#[repr(C)]`, 32 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct ImportedAudio {
    /// How long the import is, in bytes.
    pub bytes: u64,
    /// How many frames it holds: a sample of each channel.
    pub frames: u64,
    /// Its sample rate, in hertz.
    pub sample_rate: u32,
    /// How many channels it has: one or two.
    pub channels: u32,
    /// The source's sample rate, in hertz.
    pub source_rate: u32,
    /// How many channels the source has.
    pub source_channels: u32,
}

/// What a clip's file is encoded as, as the inspector names it. `#[repr(u32)]`, mirrored in C#.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum AudioCodec {
    /// Something else Symphonia reads.
    #[default]
    Other = 0,
    /// PCM, of any width.
    Pcm = 1,
    /// ADPCM, IMA's or another.
    Adpcm = 2,
    /// Vorbis.
    Vorbis = 3,
    /// MP3.
    Mp3 = 4,
    /// FLAC.
    Flac = 5,
}

impl AudioCodec {
    /// The codec Symphonia names `id`.
    fn of(id: symphonia::core::codecs::audio::AudioCodecId) -> Self {
        use symphonia::core::codecs::audio::well_known::{
            CODEC_ID_ADPCM_G722, CODEC_ID_ADPCM_IMA_QT, CODEC_ID_FLAC, CODEC_ID_MP3,
            CODEC_ID_PCM_MULAW, CODEC_ID_PCM_S32LE, CODEC_ID_VORBIS,
        };
        match id {
            _ if (CODEC_ID_PCM_S32LE..=CODEC_ID_PCM_MULAW).contains(&id) => Self::Pcm,
            _ if (CODEC_ID_ADPCM_G722..=CODEC_ID_ADPCM_IMA_QT).contains(&id) => Self::Adpcm,
            _ if id == CODEC_ID_VORBIS => Self::Vorbis,
            _ if id == CODEC_ID_MP3 => Self::Mp3,
            _ if id == CODEC_ID_FLAC => Self::Flac,
            _ => Self::Other,
        }
    }
}

/// What a clip's file holds, as the inspector says it: how many frames, at what rate, of how many
/// channels, encoded how. `#[repr(C)]`, 24 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct AudioShape {
    /// How many frames it holds.
    pub frames: u64,
    /// Its sample rate, in hertz.
    pub sample_rate: u32,
    /// How many channels it has: one or two.
    pub channels: u32,
    /// What it is encoded as: an [`AudioCodec`].
    pub codec: u32,
    /// Nothing; written as zero.
    pub reserved: u32,
}

/// A clip read whole: its sample rate, and each channel's samples from -1 to 1.
#[derive(Debug, Clone, PartialEq)]
pub struct Decoded {
    /// Its sample rate, in hertz.
    pub sample_rate: u32,
    /// Each channel's samples, all as long.
    pub channels: Vec<Vec<f32>>,
}

impl Decoded {
    /// How many frames it holds.
    pub fn frames(&self) -> usize {
        self.channels.first().map_or(0, Vec::len)
    }
}

/// Imports the clip at `source` as `settings` say, and writes it whole to `artifact`, making its
/// folder; any thread, no world.
///
/// # Errors
///
/// [`AbyssError::InvalidAudio`] for a source that cannot be read or is no sound Kira plays, for
/// As Encoded, and for an import that cannot be written.
#[cfg(feature = "editor")]
pub fn import(
    source: &Path,
    settings: &AudioImportSettings,
    artifact: &Path,
) -> AbyssResult<ImportedAudio> {
    let bytes = std::fs::read(source).map_err(|why| refused(source, &why.to_string()))?;
    let (made, encoded) = import_bytes(&bytes, settings).map_err(|why| refused(source, &why))?;
    crate::texture::write_whole(artifact, &encoded).map_err(|why| {
        AbyssError::InvalidAudio(format!(
            "`{}`'s import could not be written to `{}`: {why}",
            source.display(),
            artifact.display()
        ))
    })?;
    Ok(made)
}

/// What a clip's file imports as, as `settings` say, and what is said of it; see the module's
/// notes.
///
/// # Errors
///
/// Why it cannot be, in words: a file that is no sound Kira plays, or As Encoded, which is not
/// imported.
#[cfg(feature = "editor")]
pub fn import_bytes(
    bytes: &[u8],
    settings: &AudioImportSettings,
) -> Result<(ImportedAudio, Vec<u8>), String> {
    let compression = settings.compression().map_err(|why| why.to_string())?;
    if compression == AudioCompression::AsEncoded {
        return Err("a clip played as its file encodes it is not imported".to_owned());
    }

    let source = decode(bytes)?;
    let (source_rate, source_channels) = (source.sample_rate, source.channels.len());
    let mut clip = source;
    if settings.force_to_mono != 0 {
        clip = to_mono(clip);
    }
    if settings.sample_rate != 0 && settings.sample_rate < clip.sample_rate {
        clip = resample(&clip, settings.sample_rate)?;
    }

    let encoded = match compression {
        AudioCompression::Vorbis => vorbis(&clip, settings.quality)?,
        AudioCompression::Adpcm => adpcm(&clip),
        _ => pcm(&clip),
    };

    let made = ImportedAudio {
        bytes: encoded.len() as u64,
        frames: clip.frames() as u64,
        sample_rate: clip.sample_rate,
        channels: clip.channels.len() as u32,
        source_rate,
        source_channels: source_channels as u32,
    };
    Ok((made, encoded))
}

/// Reads a clip's file whole: a WAV, Ogg Vorbis, MP3 or FLAC of one channel or two.
///
/// # Errors
///
/// Why it cannot be, in words.
pub fn decode(bytes: &[u8]) -> Result<Decoded, String> {
    read(bytes).map(|(clip, _)| clip)
}

/// What a clip's file holds - its shape - and its waveform drawn `columns` wide: for each channel
/// in turn, the lowest and highest sample of each column's share of it, from -1 to 1, two numbers a
/// column, zero taken as both where a share is all one side of it. A clip of fewer frames than
/// columns has each frame across several.
///
/// # Errors
///
/// Why it cannot be read, in words.
#[cfg(feature = "editor")]
pub fn peaks(bytes: &[u8], columns: usize) -> Result<(AudioShape, Vec<f32>), String> {
    let (clip, codec) = read(bytes)?;
    let frames = clip.frames();
    let mut peaks = Vec::with_capacity(clip.channels.len() * columns * 2);
    for channel in &clip.channels {
        for column in 0..columns {
            let from = column * frames / columns.max(1);
            let to = ((column + 1) * frames / columns.max(1)).max(from + 1).min(frames);
            let share = channel.get(from..to).unwrap_or(&[]);
            let low = share.iter().copied().fold(0.0_f32, f32::min);
            let high = share.iter().copied().fold(0.0_f32, f32::max);
            peaks.push(low.max(-1.0));
            peaks.push(high.min(1.0));
        }
    }

    let shape = AudioShape {
        frames: frames as u64,
        sample_rate: clip.sample_rate,
        channels: clip.channels.len() as u32,
        codec: codec as u32,
        reserved: 0,
    };
    Ok((shape, peaks))
}

/// A clip's file read whole, and what it was encoded as.
fn read(bytes: &[u8]) -> Result<(Decoded, AudioCodec), String> {
    let stream = MediaSourceStream::new(Box::new(Cursor::new(bytes.to_vec())), Default::default());
    let mut reader = symphonia::default::get_probe()
        .probe(&Default::default(), stream, Default::default(), Default::default())
        .map_err(|why| format!("it is no sound: {why}"))?;
    let track = reader.default_track(TrackType::Audio).ok_or("it holds no sound")?;
    let track_id = track.id;
    let Some(CodecParameters::Audio(parameters)) = track.codec_params.as_ref() else {
        return Err("it holds no sound".to_owned());
    };
    let sample_rate = parameters.sample_rate.ok_or("it does not say its sample rate")?;
    let codec = AudioCodec::of(parameters.codec);
    let mut decoder = symphonia::default::get_codecs()
        .make_audio_decoder(parameters, &Default::default())
        .map_err(|why| format!("its sound cannot be read: {why}"))?;

    let mut channels: Vec<Vec<f32>> = Vec::new();
    while let Some(packet) = reader.next_packet().map_err(|why| why.to_string())? {
        if packet.track_id != track_id {
            continue;
        }

        let buffer =
            decoder.decode(&packet).map_err(|why| format!("its sound cannot be read: {why}"))?;
        let planes = planes(&buffer);
        if channels.is_empty() {
            if !(1..=2).contains(&planes) {
                return Err(format!("it has {planes} channels, and a clip has one or two"));
            }
            channels = vec![Vec::new(); planes];
        }
        append(&buffer, &mut channels);
    }

    if channels.is_empty() {
        return Err("it holds no sound".to_owned());
    }
    if let Some(stated) = stated_frames(bytes) {
        for channel in &mut channels {
            channel.truncate(stated);
        }
    }
    Ok((Decoded { sample_rate, channels }, codec))
}

/// How many frames a WAV says it holds, in its `fact` chunk, where it says; see the module's
/// notes. None for a file that is no WAV, or one that does not say.
pub fn stated_frames(bytes: &[u8]) -> Option<usize> {
    if bytes.len() < 12 || &bytes[..4] != b"RIFF" || &bytes[8..12] != b"WAVE" {
        return None;
    }

    let mut at = 12;
    while at + 8 <= bytes.len() {
        let name = &bytes[at..at + 4];
        let length = u32::from_le_bytes(bytes[at + 4..at + 8].try_into().ok()?) as usize;
        if name == b"fact" && length >= 4 && at + 12 <= bytes.len() {
            return Some(u32::from_le_bytes(bytes[at + 8..at + 12].try_into().ok()?) as usize);
        }
        // A chunk of an odd length is followed by a byte of padding.
        at = at.checked_add(8 + length + (length & 1))?;
    }
    None
}

/// How many channels a decoded buffer holds.
fn planes(buffer: &GenericAudioBufferRef) -> usize {
    match buffer {
        GenericAudioBufferRef::U8(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::U16(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::U24(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::U32(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::S8(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::S16(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::S24(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::S32(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::F32(buffer) => buffer.num_planes(),
        GenericAudioBufferRef::F64(buffer) => buffer.num_planes(),
    }
}

/// Adds a decoded buffer's samples to each channel's, as numbers from -1 to 1.
fn append(buffer: &GenericAudioBufferRef, channels: &mut [Vec<f32>]) {
    match buffer {
        GenericAudioBufferRef::U8(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::U16(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::U24(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::U32(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::S8(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::S16(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::S24(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::S32(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::F32(buffer) => append_planes(buffer, channels),
        GenericAudioBufferRef::F64(buffer) => append_planes(buffer, channels),
    }
}

fn append_planes<S: Sample>(buffer: &AudioBuffer<S>, channels: &mut [Vec<f32>])
where
    f32: FromSample<S>,
{
    for (at, samples) in channels.iter_mut().enumerate() {
        if let Some(plane) = buffer.plane(at) {
            samples.extend(plane.iter().map(|sample| -> f32 { (*sample).into_sample() }));
        }
    }
}

/// The clip as one channel: its channels' mean.
#[cfg(feature = "editor")]
pub fn to_mono(clip: Decoded) -> Decoded {
    if clip.channels.len() < 2 {
        return clip;
    }

    let count = clip.channels.len() as f32;
    let mono = (0..clip.frames())
        .map(|frame| clip.channels.iter().map(|channel| channel[frame]).sum::<f32>() / count)
        .collect();
    Decoded { sample_rate: clip.sample_rate, channels: vec![mono] }
}

/// The clip at another sample rate, by `rubato`'s FFT resampler.
///
/// # Errors
///
/// Why it cannot be, in words.
#[cfg(feature = "editor")]
pub fn resample(clip: &Decoded, sample_rate: u32) -> Result<Decoded, String> {
    let (frames, count) = (clip.frames(), clip.channels.len());
    if frames == 0 || sample_rate == clip.sample_rate {
        return Ok(Decoded { sample_rate, channels: clip.channels.clone() });
    }

    let mut resampler = Fft::<f32>::new(
        clip.sample_rate as usize,
        sample_rate as usize,
        CHUNK,
        count,
        FixedSync::Both,
    )
    .map_err(|why| format!("its sample rate cannot be changed: {why}"))?;
    let input = SequentialSliceOfVecs::new(&clip.channels, count, frames)
        .map_err(|why| format!("its sample rate cannot be changed: {why}"))?;
    let output = resampler
        .process_all(&input, frames, None)
        .map_err(|why| format!("its sample rate cannot be changed: {why}"))?;

    let interleaved = output.take_data();
    let channels = (0..count)
        .map(|channel| interleaved.iter().skip(channel).step_by(count).copied().collect())
        .collect();
    Ok(Decoded { sample_rate, channels })
}

/// The clip as Ogg Vorbis, its quality from 1 to 100 spread over Vorbis's from -0.2 to 1.
#[cfg(feature = "editor")]
fn vorbis(clip: &Decoded, quality: u32) -> Result<Vec<u8>, String> {
    let rate = NonZeroU32::new(clip.sample_rate).ok_or("its sample rate is zero")?;
    let channels = NonZeroU8::new(clip.channels.len() as u8).ok_or("it has no channels")?;
    let target_quality = (quality.clamp(1, 100) - 1) as f32 / 99.0 * 1.2 - 0.2;

    let mut encoder =
        VorbisEncoderBuilder::new_with_serial(rate, channels, Vec::new(), STREAM_SERIAL)
            .bitrate_management_strategy(VorbisBitrateManagementStrategy::QualityVbr {
                target_quality,
            })
            .build()
            .map_err(|why| format!("it cannot be encoded as Vorbis: {why}"))?;

    let mut at = 0;
    while at < clip.frames() {
        let end = (at + CHUNK).min(clip.frames());
        let block: Vec<&[f32]> = clip.channels.iter().map(|channel| &channel[at..end]).collect();
        encoder
            .encode_audio_block(&block)
            .map_err(|why| format!("it cannot be encoded as Vorbis: {why}"))?;
        at = end;
    }

    encoder.finish().map_err(|why| format!("it cannot be encoded as Vorbis: {why}"))
}

/// A sample from -1 to 1 as 16 bits.
#[cfg(feature = "editor")]
fn sixteen(sample: f32) -> i16 {
    (sample.clamp(-1.0, 1.0) * f32::from(i16::MAX)).round() as i16
}

/// The clip as 16-bit PCM in a WAV.
#[cfg(feature = "editor")]
fn pcm(clip: &Decoded) -> Vec<u8> {
    let count = clip.channels.len() as u16;
    let data = clip.frames() * usize::from(count) * 2;
    let mut wav = riff(36 + data);
    format_chunk(
        &mut wav,
        1,
        count,
        clip.sample_rate,
        clip.sample_rate * u32::from(count) * 2,
        count * 2,
        16,
        &[],
    );
    chunk(&mut wav, b"data", data);
    for frame in 0..clip.frames() {
        for channel in &clip.channels {
            wav.extend_from_slice(&sixteen(channel[frame]).to_le_bytes());
        }
    }
    wav
}

/// IMA ADPCM's step sizes, by its step index.
#[cfg(feature = "editor")]
const STEPS: [i32; 89] = [
    7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66,
    73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449,
    494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272,
    2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493,
    10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
];

/// How IMA ADPCM's step index moves after each code, by the code's magnitude.
#[cfg(feature = "editor")]
const INDEX_MOVES: [i32; 8] = [-1, -1, -1, -1, 2, 4, 6, 8];

/// One channel's IMA ADPCM state: what it predicts the next sample is, and its step index.
#[derive(Clone, Copy)]
#[cfg(feature = "editor")]
struct Adpcm {
    predicted: i32,
    index: i32,
}

#[cfg(feature = "editor")]
impl Adpcm {
    /// The four-bit code for `sample`, the state moved on as a decoder moves it.
    ///
    /// A decoder adds back `(2 x magnitude + 1) x step / 8` for a code, as Symphonia's does
    /// ([`back`]); so the magnitude taken is the one whose amount is nearest the difference, and the
    /// prediction moves by exactly what the decoder's will, never drifting from it within a block.
    fn code(&mut self, sample: i16) -> u8 {
        let step = STEPS[self.index as usize];
        let difference = i32::from(sample) - self.predicted;
        let sign: u8 = if difference < 0 { 8 } else { 0 };
        let magnitude = (0..8_u8)
            .min_by_key(|&magnitude| (difference.abs() - back(magnitude, step)).abs())
            .unwrap_or(0);

        let moved = back(magnitude, step);
        self.predicted = if sign == 0 { self.predicted + moved } else { self.predicted - moved }
            .clamp(i32::from(i16::MIN), i32::from(i16::MAX));
        self.index = (self.index + INDEX_MOVES[usize::from(magnitude)]).clamp(0, 88);
        sign | magnitude
    }
}

/// What a decoder adds to or takes from its prediction for a code's `magnitude` at `step`.
#[cfg(feature = "editor")]
fn back(magnitude: u8, step: i32) -> i32 {
    ((2 * i32::from(magnitude) + 1) * step) >> 3
}

/// The clip as IMA ADPCM in a WAV: blocks of 256 bytes a channel for every 11,025 a second of its
/// rate, each opening with every channel's first sample whole and its step index.
#[cfg(feature = "editor")]
fn adpcm(clip: &Decoded) -> Vec<u8> {
    let count = clip.channels.len();
    let block_align = 256 * count * (clip.sample_rate as usize / 11_025).max(1);
    // After its first sample, each channel's part of a block is eight samples to four bytes.
    let per_block = (block_align / count - 4) * 2 + 1;
    let blocks = clip.frames().div_ceil(per_block).max(1);
    let data = blocks * block_align;

    let mut wav = riff(4 + 28 + 12 + 8 + data);
    let samples_per_block = (per_block as u16).to_le_bytes();
    let average = (clip.sample_rate as usize * block_align / per_block) as u32;
    format_chunk(
        &mut wav,
        0x11,
        count as u16,
        clip.sample_rate,
        average,
        block_align as u16,
        4,
        &samples_per_block,
    );
    // How many frames there are, the last block's padding left out.
    chunk(&mut wav, b"fact", 4);
    wav.extend_from_slice(&(clip.frames() as u32).to_le_bytes());
    chunk(&mut wav, b"data", data);

    // A frame past the end is the last one again, so the padding is quiet.
    let sample = |channel: usize, frame: usize| -> i16 {
        let samples = &clip.channels[channel];
        samples.get(frame).or(samples.last()).map_or(0, |&value| sixteen(value))
    };

    // Each channel starts at the step nearest its first move, rather than the smallest, which a loud
    // clip would take several samples to catch up from.
    let mut states: Vec<Adpcm> = (0..count)
        .map(|channel| {
            let first = (i32::from(sample(channel, 1)) - i32::from(sample(channel, 0))).abs();
            let index = STEPS.iter().position(|&step| step >= first).unwrap_or(88) as i32;
            Adpcm { predicted: 0, index }
        })
        .collect();
    for block in 0..blocks {
        let first = block * per_block;
        for (channel, state) in states.iter_mut().enumerate() {
            let opening = sample(channel, first);
            state.predicted = i32::from(opening);
            wav.extend_from_slice(&opening.to_le_bytes());
            wav.push(state.index as u8);
            wav.push(0);
        }

        // Then eight samples of each channel in turn, two to a byte, the earlier in the low half.
        for group in 0..(per_block - 1) / 8 {
            for (channel, state) in states.iter_mut().enumerate() {
                for pair in 0..4 {
                    let at = first + 1 + group * 8 + pair * 2;
                    let low = state.code(sample(channel, at));
                    let high = state.code(sample(channel, at + 1));
                    wav.push(low | (high << 4));
                }
            }
        }
    }
    wav
}

/// A WAV's opening, saying how long what follows its first eight bytes is.
#[cfg(feature = "editor")]
fn riff(length: usize) -> Vec<u8> {
    let mut wav = Vec::with_capacity(length + 8);
    wav.extend_from_slice(b"RIFF");
    wav.extend_from_slice(&(length as u32).to_le_bytes());
    wav.extend_from_slice(b"WAVE");
    wav
}

/// A chunk's name and how long it is.
#[cfg(feature = "editor")]
fn chunk(wav: &mut Vec<u8>, name: &[u8; 4], length: usize) {
    wav.extend_from_slice(name);
    wav.extend_from_slice(&(length as u32).to_le_bytes());
}

/// A WAV's `fmt ` chunk, with what follows it for a format that says more.
#[allow(clippy::too_many_arguments)]
#[cfg(feature = "editor")]
fn format_chunk(
    wav: &mut Vec<u8>,
    tag: u16,
    channels: u16,
    rate: u32,
    average: u32,
    block_align: u16,
    bits: u16,
    extra: &[u8],
) {
    let length = 16 + if extra.is_empty() { 0 } else { 2 + extra.len() };
    chunk(wav, b"fmt ", length);
    wav.extend_from_slice(&tag.to_le_bytes());
    wav.extend_from_slice(&channels.to_le_bytes());
    wav.extend_from_slice(&rate.to_le_bytes());
    wav.extend_from_slice(&average.to_le_bytes());
    wav.extend_from_slice(&block_align.to_le_bytes());
    wav.extend_from_slice(&bits.to_le_bytes());
    if !extra.is_empty() {
        wav.extend_from_slice(&(extra.len() as u16).to_le_bytes());
        wav.extend_from_slice(extra);
    }
}

#[cfg(feature = "editor")]
fn refused(source: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidAudio(format!("`{}` could not be imported: {why}", source.display()))
}
