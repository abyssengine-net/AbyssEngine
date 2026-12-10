//! Where a track's samples are in an MP4 and when each is shown, read from its sample table
//! (`stbl`, ISO/IEC 14496-12 8.5-8.7), and what its decoder is set up with: for a decoder that is
//! handed one encoded sample at a time, as a browser's (WebCodecs) and GStreamer's are, where the
//! engine reads the file itself rather than the platform.
//!
//! # Times
//!
//! A sample's decoding time is the sum of the durations before it (`stts`); its composition time
//! that plus its offset (`ctts`), as pictures that others are made from come before them in the
//! file but are shown after. The track's edit list (`edts` > `elst`) then says where in the movie
//! its media starts: its first media edit's time is the movie's start, which leaves out what an AAC
//! encoder puts before the sound (its priming) and lines up pictures shown after a B-frame's
//! reordering at zero, and empty edits before it delay the whole track.
//!
//! # Fragmented files
//!
//! A file made to be streamed in pieces (`mvex`, `moof`) keeps its samples' tables beside each
//! piece rather than in its header, so its tracks have no samples here, and [`of`] says so
//! ([`Mp4Error::Fragmented`]).

use super::{Mp4Error, boxes, child, needed, u16_at, u32_at, u64_at, version};

#[cfg(test)]
mod tests;

/// One sample of a track: an encoded picture, or a run of encoded sound.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Sample {
    /// Where its bytes start in the file.
    pub offset: u64,
    /// How many bytes it is.
    pub size: u32,
    /// When it is shown or heard, in seconds from the movie's start; before zero for what the
    /// edit list leaves out.
    pub time: f64,
    /// How long it lasts, in seconds.
    pub duration: f64,
    /// Whether a decoder can start at it: a key picture, or any sound.
    pub sync: bool,
}

/// A track's samples, in the order they are decoded, and what its decoder is set up with.
#[derive(Clone, Debug, PartialEq)]
pub struct TrackSamples {
    /// Its codec, as its sample entry names it: `avc1`, `hvc1`, `mp4a`...
    pub codec: [u8; 4],
    /// What its decoder is configured with: an `avcC` or `hvcC` box's body for H.264 and H.265, an
    /// AAC track's AudioSpecificConfig; empty where the entry has none.
    pub config: Vec<u8>,
    /// An `mp4a` track's object type (`esds`'s objectTypeIndication): 0x40 for MPEG-4 audio.
    pub object_type: u8,
    /// Its samples, in decoding order.
    pub samples: Vec<Sample>,
}

impl TrackSamples {
    /// The sample a decoder starts at to show `time`: the last key sample shown at or before it,
    /// or the first, by its number in decoding order.
    pub fn start_for(&self, time: f64) -> usize {
        self.samples
            .iter()
            .enumerate()
            .filter(|(_, sample)| sample.sync && sample.time <= time + 1e-6)
            .map(|(index, _)| index)
            .next_back()
            .unwrap_or(0)
    }

    /// The codec a browser's decoder is configured with, as RFC 6381 writes it, where the track's
    /// is one this knows: `avc1.64001f`, `hvc1.1.6.L93.B0`, `mp4a.40.2`.
    pub fn codec_string(&self) -> Option<String> {
        let kind = std::str::from_utf8(&self.codec).ok()?;
        match &self.codec {
            b"avc1" | b"avc3" => {
                let profile = self.config.get(1..4)?;
                Some(format!("{kind}.{:02x}{:02x}{:02x}", profile[0], profile[1], profile[2]))
            }
            b"hvc1" | b"hev1" => hevc_string(kind, &self.config),
            b"mp4a" => {
                // The audio object type: the AudioSpecificConfig's first 5 bits, where 31 says
                // the next 6 bits add to 32 (ISO/IEC 14496-3 1.6.2.1).
                let first = *self.config.first()?;
                let object = match first >> 3 {
                    31 => 32 + ((u16::from(first & 7) << 3) | u16::from(*self.config.get(1)? >> 5)),
                    object => u16::from(object),
                };
                match self.object_type {
                    0x40 => Some(format!("mp4a.40.{object}")),
                    // MPEG-2 AAC's Main, LC and SSR profiles, as MPEG-4's types 1 to 3.
                    0x66..=0x68 => Some(format!("mp4a.40.{}", self.object_type - 0x65)),
                    0x69 | 0x6B => Some("mp3".to_string()),
                    _ => None,
                }
            }
            _ => None,
        }
    }
}

/// An H.265 track's codec as ISO/IEC 14496-15 E.3 writes it, from its `hvcC`: its profile space and
/// profile, its compatibility flags in reverse, its tier and level, then its constraint bytes up
/// to the last that is not zero.
fn hevc_string(kind: &str, config: &[u8]) -> Option<String> {
    let profile = *config.get(1)?;
    let space = ["", "A", "B", "C"][usize::from(profile >> 6)];
    let flags = u32::from_be_bytes(config.get(2..6)?.try_into().ok()?).reverse_bits();
    let tier = if profile & 0x20 != 0 { 'H' } else { 'L' };
    let level = *config.get(12)?;
    let constraints = config.get(6..12)?;
    let kept = constraints.iter().rposition(|&byte| byte != 0).map_or(0, |last| last + 1);
    let mut text = format!("{kind}.{space}{}.{flags:x}.{tier}{level}", profile & 0x1F);
    for byte in &constraints[..kept] {
        text.push_str(&format!(".{byte:X}"));
    }
    Some(text)
}

/// The most samples a track is read with: a day of 60 pictures a second, so a table claiming more
/// is a broken file, not a movie.
const MOST_SAMPLES: u64 = 24 * 3600 * 60;

/// The samples of the track numbered `track` in the file's order, from the body of its movie
/// header ([`super::movie`]).
///
/// # Errors
///
/// [`Mp4Error::Malformed`] where there is no such track or its tables are malformed or disagree;
/// [`Mp4Error::Fragmented`] for a fragmented file.
pub fn of(movie: &[u8], track: usize) -> Result<TrackSamples, Mp4Error> {
    let trak = nth_track(movie, track)?;
    let movie_scale = movie_scale(movie)?;
    let media = needed(trak, b"mdia", "track's media")?.body;
    let media_header = needed(media, b"mdhd", "media header")?.body;
    let scale = if version(media_header, "media header")? == 1 {
        u32_at(media_header, 20)?
    } else {
        u32_at(media_header, 12)?
    };
    if scale == 0 {
        return Err(Mp4Error::Malformed("media header"));
    }
    let table =
        needed(needed(media, b"minf", "media information")?.body, b"stbl", "sample table")?.body;
    let (codec, config, object_type) = entry(table)?;

    let sizes = sizes(table)?;
    if sizes.is_empty() && child(movie, b"mvex")?.is_some() {
        return Err(Mp4Error::Fragmented);
    }
    let offsets = offsets(table, &sizes)?;
    let durations = runs(needed(table, b"stts", "decoding times")?.body)?;
    let offsets_in_time = match child(table, b"ctts")? {
        Some(found) => runs(found.body)?,
        None => Vec::new(),
    };
    let sync = match child(table, b"stss")? {
        Some(found) => Some(sync_numbers(found.body)?),
        None => None,
    };
    let (start, delay) = edit(trak, movie_scale)?;

    let mut samples = Vec::with_capacity(sizes.len());
    let mut durations = expand(&durations);
    let mut shifts = expand(&offsets_in_time);
    let mut decoded = 0i64;
    let mut next_sync = sync.as_ref().map(|numbers| numbers.iter().peekable());
    for (index, (&size, &offset)) in sizes.iter().zip(&offsets).enumerate() {
        let duration = durations.next().unwrap_or(0);
        // ctts version 0 says its offsets are unsigned, yet encoders write negative ones there as
        // version 1 does, so both are read as signed (as FFmpeg's mov.c reads them).
        let shift = i64::from(shifts.next().unwrap_or(0) as i32);
        let number = index as u32 + 1;
        let sync = match &mut next_sync {
            None => true,
            Some(numbers) => {
                while numbers.next_if(|&&listed| listed < number).is_some() {}
                numbers.peek().is_some_and(|&&listed| listed == number)
            }
        };
        let shown = decoded + shift - start;
        samples.push(Sample {
            offset,
            size,
            time: shown as f64 / f64::from(scale) + delay,
            duration: f64::from(duration) / f64::from(scale),
            sync,
        });
        decoded += i64::from(duration);
    }
    Ok(TrackSamples { codec, config, object_type, samples })
}

/// What the decoder of the track numbered `track` in the file's order is set up with, its samples
/// left unread: to know whether a decoder takes it before any is made.
///
/// # Errors
///
/// [`Mp4Error::Malformed`] where there is no such track or its sample entry is malformed.
pub fn described(movie: &[u8], track: usize) -> Result<TrackSamples, Mp4Error> {
    let media = needed(nth_track(movie, track)?, b"mdia", "track's media")?.body;
    let table =
        needed(needed(media, b"minf", "media information")?.body, b"stbl", "sample table")?.body;
    let (codec, config, object_type) = entry(table)?;
    Ok(TrackSamples { codec, config, object_type, samples: Vec::new() })
}

/// The body of the track numbered `track` in the file's order.
fn nth_track(movie: &[u8], track: usize) -> Result<&[u8], Mp4Error> {
    boxes(movie)?
        .into_iter()
        .filter(|found| &found.kind == b"trak")
        .nth(track)
        .map(|found| found.body)
        .ok_or(Mp4Error::Malformed("track list"))
}

/// The movie's time scale (`mvhd`), which an edit list's durations are in.
fn movie_scale(movie: &[u8]) -> Result<u32, Mp4Error> {
    let header = needed(movie, b"mvhd", "movie header")?.body;
    Ok(if version(header, "movie header")? == 1 {
        u32_at(header, 20)?
    } else {
        u32_at(header, 12)?
    })
}

/// The track's first sample entry (`stsd`): its codec, what its decoder is configured with, and an
/// `mp4a`'s object type.
fn entry(table: &[u8]) -> Result<([u8; 4], Vec<u8>, u8), Mp4Error> {
    let descriptions = needed(table, b"stsd", "sample descriptions")?.body;
    let Some(entry) = boxes(descriptions.get(8..).unwrap_or_default())?.into_iter().next() else {
        return Err(Mp4Error::Malformed("sample descriptions"));
    };
    let inner = |from: usize| entry.body.get(from..).unwrap_or_default();
    Ok(match &entry.kind {
        // A visual entry's boxes follow its 78 bytes of fields (14496-12 12.1.3).
        b"avc1" | b"avc3" => (entry.kind, config_box(inner(78), b"avcC")?, 0),
        b"hvc1" | b"hev1" => (entry.kind, config_box(inner(78), b"hvcC")?, 0),
        b"mp4a" => {
            // An audio entry's boxes follow its 28 bytes, 16 more in QuickTime's version 1 and 36
            // more in its version 2; QuickTime may wrap `esds` in a `wave` box.
            let skip = match u16_at(entry.body, 8)? {
                1 => 44,
                2 => 64,
                _ => 28,
            };
            let within = inner(skip);
            let esds = match child(within, b"esds")? {
                Some(found) => Some(found.body),
                None => match child(within, b"wave")? {
                    Some(wave) => child(wave.body, b"esds")?.map(|found| found.body),
                    None => None,
                },
            };
            match esds {
                Some(body) => {
                    let (object_type, config) = decoder_config(body.get(4..).unwrap_or_default())?;
                    (entry.kind, config, object_type)
                }
                None => (entry.kind, Vec::new(), 0),
            }
        }
        _ => (entry.kind, Vec::new(), 0),
    })
}

/// The body of the box of `kind` among a sample entry's boxes, which must have one.
fn config_box(boxes_after: &[u8], kind: &[u8; 4]) -> Result<Vec<u8>, Mp4Error> {
    Ok(needed(boxes_after, kind, "decoder configuration")?.body.to_vec())
}

/// An `esds`'s ES_Descriptor (ISO/IEC 14496-1 7.2.6.5): its DecoderConfigDescriptor's object type
/// and its DecoderSpecificInfo, AAC's AudioSpecificConfig.
fn decoder_config(bytes: &[u8]) -> Result<(u8, Vec<u8>), Mp4Error> {
    let malformed = Mp4Error::Malformed("elementary stream descriptor");
    let (tag, es, _) =
        descriptor(bytes).ok_or(Mp4Error::Malformed("elementary stream descriptor"))?;
    if tag != 0x03 {
        return Err(malformed);
    }
    // ES_ID, then flags: a dependence's ES_ID, a URL and an OCR stream's ES_ID follow where set.
    let flags = *es.get(2).ok_or(Mp4Error::Malformed("elementary stream descriptor"))?;
    let mut at = 3;
    if flags & 0x80 != 0 {
        at += 2;
    }
    if flags & 0x40 != 0 {
        at += 1 + usize::from(*es.get(at).unwrap_or(&0));
    }
    if flags & 0x20 != 0 {
        at += 2;
    }
    let mut rest = es.get(at..).unwrap_or_default();
    while let Some((tag, body, after)) = descriptor(rest) {
        if tag == 0x04 {
            // objectTypeIndication, the stream's type, its buffer size and two bit rates, then
            // its descriptors: DecoderSpecificInfo is tag 5.
            let object_type = *body.first().ok_or(Mp4Error::Malformed("decoder configuration"))?;
            let mut inner = body.get(13..).unwrap_or_default();
            while let Some((tag, specific, after)) = descriptor(inner) {
                if tag == 0x05 {
                    return Ok((object_type, specific.to_vec()));
                }
                inner = after;
            }
            return Ok((object_type, Vec::new()));
        }
        rest = after;
    }
    Err(malformed)
}

/// A descriptor's tag, its body and what follows it: its length in up to four bytes of seven bits,
/// each but the last with its top bit set.
fn descriptor(bytes: &[u8]) -> Option<(u8, &[u8], &[u8])> {
    let tag = *bytes.first()?;
    let mut length = 0usize;
    let mut at = 1;
    loop {
        let byte = *bytes.get(at)?;
        length = (length << 7) | usize::from(byte & 0x7F);
        at += 1;
        if byte & 0x80 == 0 || at == 5 {
            break;
        }
    }
    let body = bytes.get(at..at.checked_add(length)?)?;
    Some((tag, body, &bytes[at + length..]))
}

/// Each sample's size (`stsz`, or `stz2`'s compact sizes).
fn sizes(table: &[u8]) -> Result<Vec<u32>, Mp4Error> {
    if let Some(found) = child(table, b"stsz")? {
        // Version and flags, one size for every sample or 0, the count, then each size.
        let (every, count) = (u32_at(found.body, 4)?, u64::from(u32_at(found.body, 8)?));
        if count > MOST_SAMPLES {
            return Err(Mp4Error::Malformed("sample sizes"));
        }
        if every != 0 {
            return Ok(vec![every; count as usize]);
        }
        return (0..count as usize).map(|index| u32_at(found.body, 12 + index * 4)).collect();
    }
    let Some(found) = child(table, b"stz2")? else {
        return Ok(Vec::new());
    };
    // Version and flags, 3 reserved bytes, the field's size in bits, the count, then the sizes.
    let bits = *found.body.get(7).ok_or(Mp4Error::Malformed("sample sizes"))?;
    let count = u64::from(u32_at(found.body, 8)?);
    if count > MOST_SAMPLES {
        return Err(Mp4Error::Malformed("sample sizes"));
    }
    let table = found.body.get(12..).unwrap_or_default();
    (0..count as usize)
        .map(|index| {
            let malformed = Mp4Error::Malformed("sample sizes");
            Ok(match bits {
                4 => {
                    let byte = *table.get(index / 2).ok_or(malformed)?;
                    u32::from(if index % 2 == 0 { byte >> 4 } else { byte & 15 })
                }
                8 => u32::from(*table.get(index).ok_or(malformed)?),
                16 => u32::from(u16_at(table, index * 2)?),
                _ => return Err(malformed),
            })
        })
        .collect()
}

/// Each sample's offset in the file: its chunk's (`stco`, or `co64`'s 64-bit ones), and the
/// samples before it in the chunk, as `stsc` says how many each chunk holds.
fn offsets(table: &[u8], sizes: &[u32]) -> Result<Vec<u64>, Mp4Error> {
    let chunks: Vec<u64> = if let Some(found) = child(table, b"stco")? {
        let count = u32_at(found.body, 4)? as usize;
        (0..count)
            .map(|index| u32_at(found.body, 8 + index * 4).map(u64::from))
            .collect::<Result<_, _>>()?
    } else if let Some(found) = child(table, b"co64")? {
        let count = u32_at(found.body, 4)? as usize;
        (0..count).map(|index| u64_at(found.body, 8 + index * 8)).collect::<Result<_, _>>()?
    } else if sizes.is_empty() {
        Vec::new()
    } else {
        return Err(Mp4Error::Malformed("chunk offsets"));
    };
    // stsc: version and flags, the count, then for each run of chunks its first chunk's number
    // (from 1), how many samples each holds, and its sample entry.
    let runs_box = needed(table, b"stsc", "samples a chunk")?.body;
    let count = u32_at(runs_box, 4)? as usize;
    let runs = (0..count)
        .map(|index| Ok((u32_at(runs_box, 8 + index * 12)?, u32_at(runs_box, 12 + index * 12)?)))
        .collect::<Result<Vec<_>, Mp4Error>>()?;

    let mut offsets = Vec::with_capacity(sizes.len());
    let mut sizes_left = sizes.iter();
    for (run, &(first, each)) in runs.iter().enumerate() {
        let last =
            runs.get(run + 1).map_or(chunks.len() as u32, |&(next, _)| next.saturating_sub(1));
        for chunk in first..=last {
            let Some(&start) = chunks.get(chunk.saturating_sub(1) as usize) else {
                break;
            };
            let mut at = start;
            for _ in 0..each {
                let Some(&size) = sizes_left.next() else {
                    return Ok(offsets);
                };
                offsets.push(at);
                at += u64::from(size);
            }
        }
    }
    if offsets.len() < sizes.len() {
        return Err(Mp4Error::Malformed("samples a chunk"));
    }
    Ok(offsets)
}

/// A table of runs (`stts`, `ctts`): version and flags, the count, then each run's sample count and
/// value.
fn runs(body: &[u8]) -> Result<Vec<(u32, u32)>, Mp4Error> {
    let count = u32_at(body, 4)? as usize;
    (0..count)
        .map(|index| Ok((u32_at(body, 8 + index * 8)?, u32_at(body, 12 + index * 8)?)))
        .collect()
}

/// Each sample's value from a table of runs, one after another.
fn expand(runs: &[(u32, u32)]) -> impl Iterator<Item = u32> + '_ {
    runs.iter().flat_map(|&(count, value)| std::iter::repeat_n(value, count as usize))
}

/// The key samples' numbers (`stss`), from 1, in order.
fn sync_numbers(body: &[u8]) -> Result<Vec<u32>, Mp4Error> {
    let count = u32_at(body, 4)? as usize;
    (0..count).map(|index| u32_at(body, 8 + index * 4)).collect()
}

/// Where the track's media starts, in its own units, and how long it waits before it, in seconds:
/// its edit list's first media edit's time, and the empty edits before it (14496-12 8.6.6).
fn edit(trak: &[u8], movie_scale: u32) -> Result<(i64, f64), Mp4Error> {
    let Some(edits) = child(trak, b"edts")? else {
        return Ok((0, 0.0));
    };
    let Some(list) = child(edits.body, b"elst")? else {
        return Ok((0, 0.0));
    };
    let wide = version(list.body, "edit list")? == 1;
    let count = u32_at(list.body, 4)? as usize;
    let each = if wide { 20 } else { 12 };
    let mut empty = 0u64;
    for index in 0..count {
        let at = 8 + index * each;
        let (duration, media_time) = if wide {
            (u64_at(list.body, at)?, u64_at(list.body, at + 8)? as i64)
        } else {
            (u64::from(u32_at(list.body, at)?), i64::from(u32_at(list.body, at + 4)? as i32))
        };
        if media_time == -1 {
            empty += duration;
        } else {
            let delay = if movie_scale == 0 { 0.0 } else { empty as f64 / f64::from(movie_scale) };
            return Ok((media_time, delay));
        }
    }
    Ok((0, 0.0))
}
