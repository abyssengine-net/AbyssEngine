//! A video decoded by Media Foundation: a source reader (`mfreadwrite.h`) over the file, or over a
//! packed video's bytes where they are in the pack (`stream`), its picture decoded into NV12 and
//! each of its sound tracks into floats. Each stream is read on its own, so a track that is ahead
//! never holds the others up. Its objects are used on the thread it was opened on, as COM's are.
//!
//! Its picture is decoded on the GPU where it can be (`gpu`), and copied back into the processor's
//! memory as it is read, so it is drawn as one decoded on the processor is.

mod gpu;
mod stream;

use windows::Win32::Media::MediaFoundation::{
    IMF2DBuffer, IMFAttributes, IMFMediaBuffer, IMFMediaSource, IMFMediaType, IMFSample,
    IMFSourceReader, MF_BYTESTREAM_CONTENT_TYPE, MF_MT_AUDIO_AVG_BYTES_PER_SECOND,
    MF_MT_AUDIO_BITS_PER_SAMPLE, MF_MT_AUDIO_BLOCK_ALIGNMENT, MF_MT_AUDIO_NUM_CHANNELS,
    MF_MT_AUDIO_SAMPLES_PER_SECOND, MF_MT_DEFAULT_STRIDE, MF_MT_FRAME_SIZE, MF_MT_MAJOR_TYPE,
    MF_MT_MINIMUM_DISPLAY_APERTURE, MF_MT_SUBTYPE, MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS,
    MF_SOURCE_READER_ALL_STREAMS, MF_SOURCE_READER_D3D_MANAGER,
    MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING, MF_SOURCE_READER_MEDIASOURCE,
    MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED, MF_SOURCE_READERF_ENDOFSTREAM,
    MF_SOURCE_READERF_ERROR, MFAudioFormat_Float, MFMediaType_Audio, MFMediaType_Video,
    MFVideoArea, MFVideoFormat_NV12,
};
use windows::Win32::System::Com::StructuredStorage::{PROPVARIANT, PROPVARIANT_0, PROPVARIANT_0_0};
use windows::Win32::System::Variant::VT_I8;
use windows::core::{GUID, HSTRING, Interface, w};

use super::{Picture, Run, SoundTrack, VideoSource};
use crate::media_foundation::{Started, failed};

/// Media Foundation's unit of time: 100 nanoseconds.
const UNITS: f64 = 10_000_000.0;

/// The smallest picture decoded on the GPU, in pixels across and down. One smaller costs the
/// processor next to nothing to decode, and a GPU's decoder can lose the first pictures of a very
/// small one: an NVIDIA GeForce RTX 5080 (driver 32.0.16.2101) gave a 64 x 48 video's from its
/// ninth on, where 160 x 120 came whole.
const GPU_FROM: (u32, u32) = (320, 240);

/// A call that failed as `what` was done, said as Media Foundation's.
fn tried<T>(result: windows::core::Result<T>, what: &str) -> Result<T, String> {
    result.map_err(|error| failed(what, &error))
}

/// Where in a decoded picture's buffer what is shown is: its size, where it starts, and how the
/// decoder lays its rows out, which can be taller and wider than what is shown (H.264's are whole
/// blocks of 16).
#[derive(Clone, Copy, Debug)]
struct Layout {
    width: u32,
    height: u32,
    left: u32,
    top: u32,
    /// Rows of brightness in the buffer, before its color starts.
    rows: u32,
    /// Bytes a row, where the buffer does not say itself.
    stride: u32,
}

/// The picture's stream and how its pictures are laid out.
struct PictureStream {
    index: u32,
    layout: Layout,
}

/// A sound track's stream.
struct SoundStream {
    index: u32,
    track: SoundTrack,
}

/// A video file being decoded.
pub(crate) struct Decoder {
    reader: IMFSourceReader,
    picture: Option<PictureStream>,
    /// Each of the file's sound tracks, in the file's order: none for one Windows does not decode.
    sounds: Vec<Option<SoundStream>>,
    /// The GPU its picture is decoded on, where it is: kept, after the reader, which is let go of
    /// first, so the device outlives every decoder using it.
    #[cfg_attr(not(test), expect(dead_code, reason = "kept for as long as the reader"))]
    gpu: Option<gpu::Gpu>,
    /// Last, so the reader is let go of before Media Foundation stops.
    _started: Started,
}

impl Decoder {
    /// Opens the video at `source` to decode its picture, its first, and every sound track, given
    /// how many channels each of its sound tracks has in the file's order, as [`super::mp4`] reads
    /// them.
    ///
    /// Media Foundation's MPEG-4 source says nothing of which of the file's tracks a stream is: it
    /// numbers its streams from 1, and lists them in the reverse of the file's order (found so on
    /// Windows 10 22H2 and 11, a file of fourteen sound tracks among them). So its sound streams
    /// are paired with the file's tracks in reverse, where their channels agree so, in the file's
    /// order where only that agrees, and in reverse otherwise.
    ///
    /// # Errors
    ///
    /// What says why: a Windows without Media Foundation, a file it cannot read, or a picture it
    /// has no decoder for.
    pub(crate) fn open(source: &VideoSource, file_channels: &[u16]) -> Result<Self, String> {
        Self::open_on(source, file_channels, true)
    }

    /// [`open`](Self::open), its picture decoded on the GPU where `on_gpu` and the GPU can, and
    /// otherwise on the processor: where the GPU's device cannot be made, a reader is refused with
    /// it, or its picture is smaller than [`GPU_FROM`], the video is opened again without it.
    fn open_on(source: &VideoSource, file_channels: &[u16], on_gpu: bool) -> Result<Self, String> {
        if on_gpu {
            let started = Started::new()?;
            if let Some(gpu) = gpu::Gpu::new(started.functions)
                && let Ok(decoder) = Self::opened(source, file_channels, Some(gpu), started)
                && decoder
                    .picture_size()
                    .is_some_and(|(width, height)| width >= GPU_FROM.0 && height >= GPU_FROM.1)
            {
                return Ok(decoder);
            }
        }
        Self::opened(source, file_channels, None, Started::new()?)
    }

    fn opened(
        source: &VideoSource,
        file_channels: &[u16],
        gpu: Option<gpu::Gpu>,
        started: Started,
    ) -> Result<Self, String> {
        let mf = started.functions;
        let attributes = mf.attributes(3)?;
        // Whatever the decoder gives, turned into NV12 where it is not already, such as a picture
        // of ten bits a channel.
        // SAFETY: a key and a value on attributes alive for the call.
        let asked =
            unsafe { attributes.SetUINT32(&MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING, 1) };
        tried(asked, "ask to convert pictures")?;
        if let Some(gpu) = &gpu {
            // The decoders given the GPU's device, and the reader let choose the decoders a GPU's
            // maker installs, which it otherwise passes over (`mfreadwrite.h`).
            // SAFETY: keys and values on attributes alive for the calls; the reader holds a
            // reference of the manager.
            let given = unsafe {
                attributes.SetUnknown(&MF_SOURCE_READER_D3D_MANAGER, &gpu.manager).and_then(|()| {
                    attributes.SetUINT32(&MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, 1)
                })
            };
            tried(given, "decode on the GPU")?;
        }
        let reader = match source {
            VideoSource::File(path) => {
                mf.source_reader(&HSTRING::from(path.as_path()), &attributes)?
            }
            VideoSource::Packed(window) => {
                let bytes = mf.byte_stream(&stream::WindowStream::of(window))?;
                // An MP4 said so, as a file is by its name, so no other source is tried on it.
                if let Ok(said) = bytes.cast::<IMFAttributes>() {
                    // SAFETY: a key and a null-terminated value on attributes alive for the call.
                    let typed =
                        unsafe { said.SetString(&MF_BYTESTREAM_CONTENT_TYPE, w!("video/mp4")) };
                    tried(typed, "say the video is an MP4")?;
                }
                mf.stream_reader(&bytes, &attributes)?
            }
        };

        let count = stream_count(&reader)?;
        // SAFETY: every stream, to choose them one by one.
        let left =
            unsafe { reader.SetStreamSelection(MF_SOURCE_READER_ALL_STREAMS.0 as u32, false) };
        tried(left, "leave its streams")?;
        let mut picture = None;
        // Each sound stream in the reader's order, with its channels, and how it is read where
        // Windows decodes it.
        let mut found: Vec<(u16, Option<SoundStream>)> = Vec::new();
        for index in 0..count {
            // SAFETY: a stream the reader has.
            let Ok(native) = (unsafe { reader.GetNativeMediaType(index, 0) }) else {
                continue;
            };
            // SAFETY: a media type alive for the call.
            let major = unsafe { native.GetGUID(&MF_MT_MAJOR_TYPE) }.unwrap_or_default();
            if major == MFMediaType_Video && picture.is_none() {
                let wanted = mf.read_type()?;
                set_guids(
                    &wanted,
                    &[
                        (&MF_MT_MAJOR_TYPE, &MFMediaType_Video),
                        (&MF_MT_SUBTYPE, &MFVideoFormat_NV12),
                    ],
                )?;
                // SAFETY: a stream the reader has and a media type alive for the call.
                let decoded = unsafe { reader.SetCurrentMediaType(index, None, &wanted) };
                tried(decoded, "decode its picture as NV12")?;
                // SAFETY: a stream the reader has.
                let chosen = unsafe { reader.SetStreamSelection(index, true) };
                tried(chosen, "choose its picture")?;
                picture = Some(PictureStream { index, layout: layout_of(&reader, index)? });
            } else if major == MFMediaType_Audio {
                // SAFETY: a media type alive for the call.
                let channels =
                    unsafe { native.GetUINT32(&MF_MT_AUDIO_NUM_CHANNELS) }.unwrap_or(2).max(1);
                // SAFETY: as above.
                let rate =
                    unsafe { native.GetUINT32(&MF_MT_AUDIO_SAMPLES_PER_SECOND) }.unwrap_or(48_000);
                let wanted = mf.read_type()?;
                set_guids(
                    &wanted,
                    &[
                        (&MF_MT_MAJOR_TYPE, &MFMediaType_Audio),
                        (&MF_MT_SUBTYPE, &MFAudioFormat_Float),
                    ],
                )?;
                set_numbers(
                    &wanted,
                    &[
                        (&MF_MT_AUDIO_NUM_CHANNELS, channels),
                        (&MF_MT_AUDIO_SAMPLES_PER_SECOND, rate),
                        (&MF_MT_AUDIO_BITS_PER_SAMPLE, 32),
                        (&MF_MT_AUDIO_BLOCK_ALIGNMENT, channels * 4),
                        (&MF_MT_AUDIO_AVG_BYTES_PER_SECOND, channels * 4 * rate),
                    ],
                )?;
                let channels = u16::try_from(channels).unwrap_or(2);
                // SAFETY: as above. A track whose codec Windows does not decode is not heard,
                // rather than the video refused.
                if unsafe { reader.SetCurrentMediaType(index, None, &wanted) }.is_err() {
                    found.push((channels, None));
                    continue;
                }
                // SAFETY: a stream the reader has.
                let chosen = unsafe { reader.SetStreamSelection(index, true) };
                tried(chosen, "choose its sound")?;
                found.push((
                    channels,
                    Some(SoundStream { index, track: SoundTrack { channels, rate } }),
                ));
            }
        }

        let channels: Vec<u16> = found.iter().map(|(channels, _)| *channels).collect();
        if listed_in_reverse(&channels, file_channels) {
            found.reverse();
        }
        let sounds = found.into_iter().map(|(_, stream)| stream).collect();
        Ok(Self { reader, picture, sounds, gpu, _started: started })
    }

    /// Whether its picture is decoded with the GPU's device.
    #[cfg(test)]
    fn on_gpu(&self) -> bool {
        self.gpu.is_some()
    }

    /// Each of its sound tracks, in the file's order: none for one Windows does not decode.
    pub(crate) fn sound_tracks(&self) -> Vec<Option<SoundTrack>> {
        self.sounds.iter().map(|sound| sound.as_ref().map(|sound| sound.track)).collect()
    }

    /// The size of its picture as shown; none where it has none.
    pub(crate) fn picture_size(&self) -> Option<(u32, u32)> {
        self.picture.as_ref().map(|stream| (stream.layout.width, stream.layout.height))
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
        loop {
            let Some((sample, time, changed)) = read(&self.reader, stream.index)? else {
                return Ok(None);
            };
            if changed {
                stream.layout = layout_of(&self.reader, stream.index)?;
            }
            let Some(sample) = sample else {
                continue;
            };
            return Ok(Some(picture_of(&sample, stream.layout, time)?));
        }
    }

    /// The next run of the sound track at `track`, of those [`sound_tracks`](Self::sound_tracks)
    /// lists; none past its end.
    ///
    /// # Errors
    ///
    /// What says why, where the decoder failed.
    pub(crate) fn sound(&mut self, track: usize) -> Result<Option<Run>, String> {
        let Some(Some(stream)) = self.sounds.get(track) else {
            return Ok(None);
        };
        loop {
            let Some((sample, time, _)) = read(&self.reader, stream.index)? else {
                return Ok(None);
            };
            let Some(sample) = sample else {
                continue;
            };
            let bytes = contiguous(&sample)?;
            let samples =
                bytes.as_chunks::<4>().0.iter().map(|four| f32::from_le_bytes(*four)).collect();
            return Ok(Some(Run { time, samples }));
        }
    }

    /// Moves every stream to `seconds` from the start, or before it: the MPEG-4 source starts
    /// every stream at the picture's key picture there, which the pictures after it are made
    /// from, so the next picture and the next run of sound can be from well before `seconds` - a
    /// file with one key picture starts again from its start.
    ///
    /// # Errors
    ///
    /// What says why, where the reader would not seek.
    pub(crate) fn seek(&mut self, seconds: f64) -> Result<(), String> {
        let units = (seconds.max(0.0) * UNITS) as i64;
        let position = PROPVARIANT {
            Anonymous: PROPVARIANT_0 {
                Anonymous: core::mem::ManuallyDrop::new(PROPVARIANT_0_0 {
                    vt: VT_I8,
                    wReserved1: 0,
                    wReserved2: 0,
                    wReserved3: 0,
                    Anonymous: windows::Win32::System::Com::StructuredStorage::PROPVARIANT_0_0_0 {
                        hVal: units,
                    },
                }),
            },
        };
        // SAFETY: GUID_NULL, the 100-nanosecond units a position is given in, and a PROPVARIANT of
        // an integer, which holds nothing to be let go of.
        tried(unsafe { self.reader.SetCurrentPosition(&GUID::zeroed(), &position) }, "seek")
    }
}

/// Whether the reader's sound streams, with `found` channels in its order, are the file's sound
/// tracks, with `file` channels, in reverse: so unless only the file's own order agrees.
fn listed_in_reverse(found: &[u16], file: &[u16]) -> bool {
    found.iter().rev().eq(file.iter()) || found != file
}

/// How many streams the reader has.
fn stream_count(reader: &IMFSourceReader) -> Result<u32, String> {
    let mut source = core::ptr::null_mut();
    tried(
        // SAFETY: the source the reader reads, asked for as the interface it is.
        unsafe {
            reader.GetServiceForStream(
                MF_SOURCE_READER_MEDIASOURCE.0 as u32,
                &GUID::zeroed(),
                &IMFMediaSource::IID,
                &raw mut source,
            )
        },
        "find what it reads",
    )?;
    // SAFETY: the object the call made and handed over.
    let source = unsafe { IMFMediaSource::from_raw(source) };
    // SAFETY: a call on an object alive for it.
    let descriptor = tried(unsafe { source.CreatePresentationDescriptor() }, "describe it")?;
    // SAFETY: as above.
    tried(unsafe { descriptor.GetStreamDescriptorCount() }, "count its streams")
}

fn set_guids(media: &IMFMediaType, values: &[(&GUID, &GUID)]) -> Result<(), String> {
    for (key, value) in values {
        // SAFETY: a key and a value, on a media type alive for the call.
        tried(unsafe { media.SetGUID(*key, *value) }, "describe a stream")?;
    }
    Ok(())
}

fn set_numbers(media: &IMFMediaType, values: &[(&GUID, u32)]) -> Result<(), String> {
    for (key, value) in values {
        // SAFETY: as above.
        tried(unsafe { media.SetUINT32(*key, *value) }, "describe a stream")?;
    }
    Ok(())
}

/// How the pictures of the stream at `index` are laid out, as it decodes them now.
fn layout_of(reader: &IMFSourceReader, index: u32) -> Result<Layout, String> {
    // SAFETY: a stream the reader has, its type set.
    let current = tried(unsafe { reader.GetCurrentMediaType(index) }, "describe its picture")?;
    // SAFETY: calls on a media type alive for them.
    let size = tried(unsafe { current.GetUINT64(&MF_MT_FRAME_SIZE) }, "size its picture")?;
    let (coded_width, coded_height) = ((size >> 32) as u32, size as u32);
    // SAFETY: as above.
    let stride = unsafe { current.GetUINT32(&MF_MT_DEFAULT_STRIDE) }
        .map_or(coded_width, |stride| (stride as i32).unsigned_abs());
    // What is shown, where the decoder says it is less than the whole: a 1080-row H.264 picture
    // is decoded as 1088.
    let mut area = MFVideoArea::default();
    // SAFETY: a blob of an MFVideoArea's size, as the attribute holds.
    let shown = unsafe {
        let bytes =
            core::slice::from_raw_parts_mut((&raw mut area).cast::<u8>(), size_of::<MFVideoArea>());
        current.GetBlob(&MF_MT_MINIMUM_DISPLAY_APERTURE, bytes, None)
    };
    let (left, top, width, height) = if shown.is_ok() && area.Area.cx > 0 && area.Area.cy > 0 {
        (
            u32::try_from(area.OffsetX.value).unwrap_or(0),
            u32::try_from(area.OffsetY.value).unwrap_or(0),
            area.Area.cx.unsigned_abs(),
            area.Area.cy.unsigned_abs(),
        )
    } else {
        (0, 0, coded_width, coded_height)
    };
    Ok(Layout {
        width: width.min(coded_width.saturating_sub(left)),
        height: height.min(coded_height.saturating_sub(top)),
        left,
        top,
        rows: coded_height,
        stride: stride.max(coded_width),
    })
}

/// The next sample of the stream at `index`, its time in seconds, and whether its type changed
/// with it; none past the stream's end. A sample may be none where the stream only said its time
/// moved on.
fn read(
    reader: &IMFSourceReader,
    index: u32,
) -> Result<Option<(Option<IMFSample>, f64, bool)>, String> {
    let mut flags = 0u32;
    let mut time = 0i64;
    let mut sample = None;
    tried(
        // SAFETY: a stream the reader has, read synchronously into out pointers alive for the call.
        unsafe {
            reader.ReadSample(
                index,
                0,
                None,
                Some(&raw mut flags),
                Some(&raw mut time),
                Some(&raw mut sample),
            )
        },
        "decode",
    )?;
    let flags = flags as i32;
    if flags & MF_SOURCE_READERF_ERROR.0 != 0 {
        return Err("Media Foundation could not decode: the stream failed".into());
    }
    if flags & MF_SOURCE_READERF_ENDOFSTREAM.0 != 0 && sample.is_none() {
        return Ok(None);
    }
    Ok(Some((
        sample,
        time as f64 / UNITS,
        flags & MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED.0 != 0,
    )))
}

/// A sample's bytes, in one piece.
fn contiguous(sample: &IMFSample) -> Result<Vec<u8>, String> {
    // SAFETY: calls on a sample alive for them; the buffer locked for the copy and unlocked after.
    unsafe {
        let buffer: IMFMediaBuffer = tried(sample.ConvertToContiguousBuffer(), "read a sample")?;
        let mut at = core::ptr::null_mut();
        let mut length = 0u32;
        tried(buffer.Lock(&raw mut at, None, Some(&raw mut length)), "lock a buffer")?;
        let bytes = core::slice::from_raw_parts(at, length as usize).to_vec();
        tried(buffer.Unlock(), "unlock a buffer")?;
        Ok(bytes)
    }
}

/// A decoded picture's shown part, copied out of its buffer with no padding.
fn picture_of(sample: &IMFSample, layout: Layout, time: f64) -> Result<Picture, String> {
    // SAFETY: as in `contiguous`; a two-dimensional buffer says its own row pitch, which can be
    // wider than the type says, and a plain one is laid out as the type says. A picture on the GPU
    // is copied into the processor's memory as it is locked, laid out as its texture is.
    unsafe {
        let buffer: IMFMediaBuffer = tried(sample.ConvertToContiguousBuffer(), "read a picture")?;
        let rows = gpu::texture_rows(&buffer).unwrap_or(layout.rows) as usize;
        let mut at = core::ptr::null_mut();
        let (pitch, locked2d) = match buffer.cast::<IMF2DBuffer>() {
            Ok(flat) => {
                let mut pitch = 0i32;
                tried(flat.Lock2D(&raw mut at, &raw mut pitch), "lock a picture")?;
                (pitch.unsigned_abs() as usize, Some(flat))
            }
            Err(_) => {
                tried(buffer.Lock(&raw mut at, None, None), "lock a picture")?;
                (layout.stride as usize, None)
            }
        };
        let (width, height) = (layout.width as usize, layout.height as usize);
        let (left, top) = (layout.left as usize, layout.top as usize);
        let chroma_width = width.div_ceil(2) * 2;
        let mut luma = Vec::with_capacity(width * height);
        for row in 0..height {
            let start = at.add((top + row) * pitch + left);
            luma.extend_from_slice(core::slice::from_raw_parts(start, width));
        }
        let planes = at.add(rows * pitch);
        let mut chroma = Vec::with_capacity(chroma_width * height.div_ceil(2));
        for row in 0..height.div_ceil(2) {
            let start = planes.add((top / 2 + row) * pitch + left / 2 * 2);
            chroma.extend_from_slice(core::slice::from_raw_parts(start, chroma_width));
        }
        match locked2d {
            Some(flat) => tried(flat.Unlock2D(), "unlock a picture")?,
            None => tried(buffer.Unlock(), "unlock a picture")?,
        }
        Ok(Picture { time, width: layout.width, height: layout.height, luma, chroma })
    }
}

#[cfg(all(test, feature = "editor"))]
mod tests;
