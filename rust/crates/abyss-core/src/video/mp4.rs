//! What an MP4 holds, read from its boxes (ISO/IEC 14496-12, the ISO base media file format, which
//! a QuickTime `.mov` shares): how long it lasts and its tracks - each picture and each sound, with
//! its codec, its language, its name and whether it plays by default. Read by the engine itself, so
//! a video's tracks are listed the same on every platform, before any decoder opens it.
//!
//! Only the movie's header is read: the boxes at the top of the file are walked by their sizes,
//! the media (`mdat`, most of the file) skipped, and `moov`, wherever it is - first in a file made
//! to stream, last in one a recorder wrote - read whole and taken apart. A box that is too short
//! for what it should hold makes the file [`Mp4Error::Malformed`], never a panic.

use std::io::{Read, Seek, SeekFrom};

/// What a track carries, by its handler (`hdlr`).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum TrackKind {
    /// Pictures (`vide`).
    Video,
    /// Sound (`soun`).
    Audio,
    /// Anything else: subtitles, chapters, timecodes, hints.
    Other,
}

/// One track of an MP4.
#[derive(Clone, Debug, PartialEq)]
pub struct Mp4Track {
    /// The file's own number for it (`tkhd`'s track ID), 1 and up.
    pub id: u32,
    /// What it carries.
    pub kind: TrackKind,
    /// Its codec, as its sample entry names it: `avc1` for H.264, `hvc1` or `hev1` for H.265,
    /// `mp4a` for AAC, `Opus`, `ac-3`...
    pub codec: [u8; 4],
    /// Whether it plays by default: a player plays the enabled track of each group.
    pub enabled: bool,
    /// The group of tracks it is an alternative of, such as one language among several; 0 for
    /// none. The file means one track of a group to play at a time.
    pub group: u16,
    /// Its language, as BCP 47 (`elng`) where the file says, else ISO 639-2 (`mdhd`): `en`, `eng`,
    /// `deu`; `und` for undetermined.
    pub language: String,
    /// Its name: its own (`udta`'s `name`) where it has one, else its handler's, often only the
    /// software's word for its kind ("SoundHandler"). Empty where it has neither.
    pub name: String,
    /// How long it lasts, in seconds.
    pub duration: f64,
    /// A picture's width and height, in pixels; 0 for a sound.
    pub size: (u32, u32),
    /// A sound's channels and samples a second; 0 for a picture.
    pub channels: u16,
    /// A sound's samples a second; 0 for a picture.
    pub sample_rate: u32,
}

/// What an MP4 holds.
#[derive(Clone, Debug, PartialEq)]
pub struct Mp4Info {
    /// How long the movie lasts, in seconds: its longest track, where its header says nothing.
    pub duration: f64,
    /// Its tracks, in the file's order.
    pub tracks: Vec<Mp4Track>,
}

/// Why an MP4 could not be read.
#[derive(Debug)]
pub enum Mp4Error {
    /// The file could not be read.
    Io(std::io::Error),
    /// It has no movie header (`moov`): not an MP4, or one cut off before its header was written.
    NoMovie,
    /// A box is shorter than it says, or than what it should hold: `what` names it.
    Malformed(&'static str),
    /// It is made to be streamed in pieces, each with its own samples' tables, which the engine
    /// does not read where it reads the samples itself (`samples`).
    Fragmented,
}

impl std::fmt::Display for Mp4Error {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            Self::Io(why) => write!(f, "it could not be read: {why}"),
            Self::NoMovie => write!(f, "it has no movie header, so it is no MP4 or was cut off"),
            Self::Malformed(what) => write!(f, "its {what} is malformed"),
            Self::Fragmented => write!(
                f,
                "it is a fragmented MP4, made to be streamed in pieces, which this platform does \
                 not play: save it again as one piece, such as with `ffmpeg -i in.mp4 -c copy \
                 out.mp4`"
            ),
        }
    }
}

impl std::error::Error for Mp4Error {}

impl From<std::io::Error> for Mp4Error {
    fn from(why: std::io::Error) -> Self {
        Self::Io(why)
    }
}

/// The most a movie header is read into memory: a long video's sample tables are a few
/// megabytes, so a bigger one is a broken file, not a movie.
const MOST_MOVIE: u64 = 256 << 20;

/// Reads what an MP4 holds from `source`, from its start.
///
/// # Errors
///
/// [`Mp4Error`] where `source` cannot be read or holds no MP4.
pub fn read(source: &mut (impl Read + Seek)) -> Result<Mp4Info, Mp4Error> {
    movie_of(&movie(source)?)
}

/// The body of `source`'s movie header (`moov`), wherever it is in the file, for
/// [`samples::of`] to read a track's samples from.
///
/// # Errors
///
/// [`Mp4Error`] where `source` cannot be read or holds no MP4.
pub(crate) fn movie(source: &mut (impl Read + Seek)) -> Result<Vec<u8>, Mp4Error> {
    let end = source.seek(SeekFrom::End(0))?;
    let mut at = 0u64;
    while at + 8 <= end {
        source.seek(SeekFrom::Start(at))?;
        let mut head = [0u8; 16];
        let read = read_up_to(source, &mut head)?;
        if read < 8 {
            break;
        }
        let (length, header) = match u32::from_be_bytes([head[0], head[1], head[2], head[3]]) {
            0 => (end - at, 8),
            1 if read >= 16 => (u64::from_be_bytes(head[8..16].try_into().unwrap_or([0; 8])), 16),
            1 => return Err(Mp4Error::Malformed("box size")),
            short => (u64::from(short), 8),
        };
        if length < header || at + length > end {
            return Err(Mp4Error::Malformed("box size"));
        }
        if &head[4..8] == b"moov" {
            if length > MOST_MOVIE {
                return Err(Mp4Error::Malformed("movie header"));
            }
            let mut movie = vec![0u8; usize::try_from(length - header).unwrap_or(0)];
            source.seek(SeekFrom::Start(at + header))?;
            source.read_exact(&mut movie)?;
            return Ok(movie);
        }
        at += length;
    }
    Err(Mp4Error::NoMovie)
}

/// Fills as much of `buffer` as `source` has left: how much.
fn read_up_to(source: &mut impl Read, buffer: &mut [u8]) -> std::io::Result<usize> {
    let mut filled = 0;
    while filled < buffer.len() {
        match source.read(&mut buffer[filled..])? {
            0 => break,
            read => filled += read,
        }
    }
    Ok(filled)
}

/// A box: its four-letter type and what it holds, past its header.
#[derive(Clone, Copy)]
struct Atom<'a> {
    kind: [u8; 4],
    body: &'a [u8],
}

/// The boxes `bytes` holds one after another, as many as are whole.
fn boxes(bytes: &[u8]) -> Result<Vec<Atom<'_>>, Mp4Error> {
    let mut found = Vec::new();
    let mut at = 0usize;
    while at + 8 <= bytes.len() {
        let size = u32_at(bytes, at)?;
        let kind = [bytes[at + 4], bytes[at + 5], bytes[at + 6], bytes[at + 7]];
        let (length, header) = match size {
            0 => (bytes.len() - at, 8),
            1 => (usize::try_from(u64_at(bytes, at + 8)?).unwrap_or(usize::MAX), 16),
            short => (short as usize, 8),
        };
        let Some(after) =
            at.checked_add(length).filter(|&after| length >= header && after <= bytes.len())
        else {
            return Err(Mp4Error::Malformed("box size"));
        };
        found.push(Atom { kind, body: &bytes[at + header..after] });
        at = after;
    }
    Ok(found)
}

/// The first box of `kind` in `bytes`.
fn child<'a>(bytes: &'a [u8], kind: &[u8; 4]) -> Result<Option<Atom<'a>>, Mp4Error> {
    Ok(boxes(bytes)?.into_iter().find(|found| &found.kind == kind))
}

/// The first box of `kind` in `bytes`, which must have one.
fn needed<'a>(bytes: &'a [u8], kind: &[u8; 4], what: &'static str) -> Result<Atom<'a>, Mp4Error> {
    child(bytes, kind)?.ok_or(Mp4Error::Malformed(what))
}

fn u16_at(bytes: &[u8], at: usize) -> Result<u16, Mp4Error> {
    bytes
        .get(at..at + 2)
        .map(|b| u16::from_be_bytes([b[0], b[1]]))
        .ok_or(Mp4Error::Malformed("box"))
}

fn u32_at(bytes: &[u8], at: usize) -> Result<u32, Mp4Error> {
    bytes
        .get(at..at + 4)
        .map(|b| u32::from_be_bytes([b[0], b[1], b[2], b[3]]))
        .ok_or(Mp4Error::Malformed("box"))
}

fn u64_at(bytes: &[u8], at: usize) -> Result<u64, Mp4Error> {
    bytes
        .get(at..at + 8)
        .and_then(|b| b.try_into().ok())
        .map(u64::from_be_bytes)
        .ok_or(Mp4Error::Malformed("box"))
}

/// A full box's version: its body's first byte.
fn version(body: &[u8], what: &'static str) -> Result<u8, Mp4Error> {
    body.first().copied().ok_or(Mp4Error::Malformed(what))
}

/// A time scale and a duration in its units as seconds: none where the scale is 0, and none for
/// the all-ones duration that means "not known".
fn seconds(duration: u64, scale: u32, ones: u64) -> f64 {
    if scale == 0 || duration == ones { 0.0 } else { duration as f64 / f64::from(scale) }
}

/// The movie a `moov`'s body describes.
pub(crate) fn movie_of(moov: &[u8]) -> Result<Mp4Info, Mp4Error> {
    let header = needed(moov, b"mvhd", "movie header")?.body;
    // mvhd: version and flags, then times, the time scale and the duration, in 32 bits each in
    // version 0 and the times and duration in 64 in version 1.
    let duration = if version(header, "movie header")? == 1 {
        seconds(u64_at(header, 24)?, u32_at(header, 20)?, u64::MAX)
    } else {
        seconds(u64::from(u32_at(header, 16)?), u32_at(header, 12)?, u64::from(u32::MAX))
    };
    let tracks = boxes(moov)?
        .into_iter()
        .filter(|found| &found.kind == b"trak")
        .map(|trak| track_of(trak.body))
        .collect::<Result<Vec<_>, _>>()?;
    let longest = tracks.iter().map(|track| track.duration).fold(0.0, f64::max);
    Ok(Mp4Info { duration: if duration > 0.0 { duration } else { longest }, tracks })
}

/// The track a `trak`'s body describes.
fn track_of(trak: &[u8]) -> Result<Mp4Track, Mp4Error> {
    // tkhd: version and flags (enabled is bit 0), times, the track ID, a reserved word, the
    // duration, 8 reserved bytes, then the layer and the alternate group.
    let header = needed(trak, b"tkhd", "track header")?.body;
    let wide = version(header, "track header")? == 1;
    let flags = u32_at(header, 0)? & 0x00FF_FFFF;
    let id = u32_at(header, if wide { 20 } else { 12 })?;
    let group = u16_at(header, if wide { 46 } else { 34 })?;

    let media = needed(trak, b"mdia", "track's media")?.body;
    // mdhd: version and flags, times, the time scale, the duration, then the language as three
    // letters of 5 bits each, from 0x60.
    let media_header = needed(media, b"mdhd", "media header")?.body;
    let (duration, packed) = if version(media_header, "media header")? == 1 {
        (
            seconds(u64_at(media_header, 24)?, u32_at(media_header, 20)?, u64::MAX),
            u16_at(media_header, 32)?,
        )
    } else {
        (
            seconds(
                u64::from(u32_at(media_header, 16)?),
                u32_at(media_header, 12)?,
                u64::from(u32::MAX),
            ),
            u16_at(media_header, 20)?,
        )
    };
    let language = match child(media, b"elng")? {
        // elng: version and flags, then a BCP 47 tag ending in a zero.
        Some(extended) => text(extended.body.get(4..).unwrap_or_default()),
        None => three_letters(packed),
    };

    // hdlr: version and flags, a reserved word, the handler's type, 12 reserved bytes, its name.
    let handler = needed(media, b"hdlr", "handler")?.body;
    let kind = match handler.get(8..12) {
        Some(b"vide") => TrackKind::Video,
        Some(b"soun") => TrackKind::Audio,
        Some(_) => TrackKind::Other,
        None => return Err(Mp4Error::Malformed("handler")),
    };
    let own_name = match child(trak, b"udta")? {
        Some(user) => child(user.body, b"name")?.map(|named| text(named.body)).unwrap_or_default(),
        None => String::new(),
    };
    let name =
        if own_name.is_empty() { text(handler.get(24..).unwrap_or_default()) } else { own_name };

    let (codec, size, channels, sample_rate) = sample_entry(media, kind)?;
    Ok(Mp4Track {
        id,
        kind,
        codec,
        enabled: flags & 1 != 0,
        group,
        language,
        name,
        duration,
        size,
        channels,
        sample_rate,
    })
}

/// What a sample entry says: its codec, a picture's width and height, and a sound's channels and
/// frames a second.
type Entry = ([u8; 4], (u32, u32), u16, u32);

/// A track's first sample entry (`minf` > `stbl` > `stsd`): its codec, and a picture's size or a
/// sound's channels and rate. A track with no sample table, such as a chapter list that refers
/// to another, has no codec.
fn sample_entry(media: &[u8], kind: TrackKind) -> Result<Entry, Mp4Error> {
    let none = ([0; 4], (0, 0), 0, 0);
    let Some(information) = child(media, b"minf")? else {
        return Ok(none);
    };
    let Some(table) = child(information.body, b"stbl")? else {
        return Ok(none);
    };
    let Some(descriptions) = child(table.body, b"stsd")? else {
        return Ok(none);
    };
    // stsd: version and flags, the number of entries, then the entries, each a box.
    let Some(entry) = boxes(descriptions.body.get(8..).unwrap_or_default())?.into_iter().next()
    else {
        return Ok(none);
    };
    // Every sample entry starts with 6 reserved bytes and a data reference index.
    Ok(match kind {
        // A visual entry: then 16 bytes predefined and reserved, the width and the height.
        TrackKind::Video => (
            entry.kind,
            (u32::from(u16_at(entry.body, 24)?), u32::from(u16_at(entry.body, 26)?)),
            0,
            0,
        ),
        // An audio entry: then a version (QuickTime's; 0 in ISO's), 6 bytes, the channels, the
        // sample size, 4 bytes, and the rate in 16.16. QuickTime's version 2 keeps the real
        // values further on, as a 64-bit float and a 32-bit count.
        TrackKind::Audio if u16_at(entry.body, 8)? == 2 => {
            let rate = f64::from_bits(u64_at(entry.body, 32)?);
            let rate = if rate.is_finite() && rate > 0.0 && rate < f64::from(u32::MAX) {
                rate as u32
            } else {
                0
            };
            let channels = u16::try_from(u32_at(entry.body, 40)?).unwrap_or(0);
            (entry.kind, (0, 0), channels, rate)
        }
        TrackKind::Audio => {
            (entry.kind, (0, 0), u16_at(entry.body, 16)?, u32_at(entry.body, 24)? >> 16)
        }
        TrackKind::Other => (entry.kind, (0, 0), 0, 0),
    })
}

/// A string in a box: UTF-8 up to its first zero, with a QuickTime counted string's leading length
/// byte and any other control characters taken off its start.
fn text(bytes: &[u8]) -> String {
    let ended = bytes.iter().position(|&b| b == 0).map_or(bytes, |zero| &bytes[..zero]);
    let started = ended
        .iter()
        .position(|&b| b >= 0x20)
        .map_or(&ended[ended.len()..], |first| &ended[first..]);
    String::from_utf8_lossy(started).trim().to_string()
}

/// `mdhd`'s language: three letters of 5 bits each, from 0x60; `und` where they are no letters.
fn three_letters(packed: u16) -> String {
    let letters =
        [(packed >> 10) & 31, (packed >> 5) & 31, packed & 31].map(|five| (five as u8) + 0x60);
    if letters.iter().all(u8::is_ascii_lowercase) {
        String::from_utf8_lossy(&letters).into_owned()
    } else {
        "und".to_string()
    }
}

pub mod samples;

#[cfg(test)]
mod tests;
