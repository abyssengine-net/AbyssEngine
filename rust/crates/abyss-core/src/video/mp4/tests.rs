//! MP4s made here, box by box, as a recorder or an encoder writes them.

use std::io::Cursor;

use super::*;

fn boxed(kind: &[u8; 4], body: &[u8]) -> Vec<u8> {
    let mut out = (u32::try_from(body.len() + 8).unwrap()).to_be_bytes().to_vec();
    out.extend_from_slice(kind);
    out.extend_from_slice(body);
    out
}

/// A box with a 64-bit size, as one past 4 GB is written.
fn boxed_wide(kind: &[u8; 4], body: &[u8]) -> Vec<u8> {
    let mut out = 1u32.to_be_bytes().to_vec();
    out.extend_from_slice(kind);
    out.extend_from_slice(&(body.len() as u64 + 16).to_be_bytes());
    out.extend_from_slice(body);
    out
}

fn full(kind: &[u8; 4], version: u8, flags: u32, body: &[u8]) -> Vec<u8> {
    let mut out = vec![version];
    out.extend_from_slice(&flags.to_be_bytes()[1..]);
    out.extend_from_slice(body);
    boxed(kind, &out)
}

/// A track as a test describes it.
struct Made {
    id: u32,
    kind: &'static [u8; 4],
    codec: &'static [u8; 4],
    enabled: bool,
    group: u16,
    language: &'static str,
    name: Option<&'static str>,
    handler: &'static str,
    /// Version 1 headers, with 64-bit times.
    wide: bool,
}

impl Made {
    fn audio(id: u32, channels_name: &'static str) -> Self {
        Self {
            id,
            kind: b"soun",
            codec: b"mp4a",
            enabled: false,
            group: 1,
            language: "und",
            name: Some(channels_name),
            handler: channels_name,
            wide: false,
        }
    }
}

fn packed_language(three: &str) -> u16 {
    three.bytes().fold(0u16, |packed, letter| (packed << 5) | u16::from(letter - 0x60))
}

fn trak(made: &Made) -> Vec<u8> {
    let mut header = Vec::new();
    if made.wide {
        header.extend_from_slice(&[0; 16]);
        header.extend_from_slice(&made.id.to_be_bytes());
        header.extend_from_slice(&[0; 4]);
        header.extend_from_slice(&48_000u64.to_be_bytes());
    } else {
        header.extend_from_slice(&[0; 8]);
        header.extend_from_slice(&made.id.to_be_bytes());
        header.extend_from_slice(&[0; 4]);
        header.extend_from_slice(&48_000u32.to_be_bytes());
    }
    header.extend_from_slice(&[0; 8]);
    header.extend_from_slice(&0u16.to_be_bytes());
    header.extend_from_slice(&made.group.to_be_bytes());
    header.extend_from_slice(&0x0100u16.to_be_bytes());
    header.extend_from_slice(&[0; 2 + 36 + 8]);
    let tkhd = full(b"tkhd", u8::from(made.wide), u32::from(made.enabled) | 2, &header);

    // 48000 units a second, 96000 of them: two seconds.
    let mut media_header = Vec::new();
    if made.wide {
        media_header.extend_from_slice(&[0; 16]);
        media_header.extend_from_slice(&48_000u32.to_be_bytes());
        media_header.extend_from_slice(&96_000u64.to_be_bytes());
    } else {
        media_header.extend_from_slice(&[0; 8]);
        media_header.extend_from_slice(&48_000u32.to_be_bytes());
        media_header.extend_from_slice(&96_000u32.to_be_bytes());
    }
    media_header.extend_from_slice(&packed_language(made.language).to_be_bytes());
    media_header.extend_from_slice(&[0; 2]);
    let mdhd = full(b"mdhd", u8::from(made.wide), 0, &media_header);

    let mut handler = vec![0; 4];
    handler.extend_from_slice(made.kind);
    handler.extend_from_slice(&[0; 12]);
    handler.extend_from_slice(made.handler.as_bytes());
    handler.push(0);
    let hdlr = full(b"hdlr", 0, 0, &handler);

    let mut entry = vec![0; 8];
    if made.kind == b"vide" {
        entry.extend_from_slice(&[0; 16]);
        entry.extend_from_slice(&1280u16.to_be_bytes());
        entry.extend_from_slice(&720u16.to_be_bytes());
        entry.extend_from_slice(&[0; 50]);
    } else {
        entry.extend_from_slice(&[0; 8]);
        let channels: u16 = if made.handler == "Stereo" { 2 } else { 1 };
        entry.extend_from_slice(&channels.to_be_bytes());
        entry.extend_from_slice(&16u16.to_be_bytes());
        entry.extend_from_slice(&[0; 4]);
        entry.extend_from_slice(&(48_000u32 << 16).to_be_bytes());
    }
    let mut descriptions = 1u32.to_be_bytes().to_vec();
    descriptions.extend_from_slice(&boxed(made.codec, &entry));
    let stsd = full(b"stsd", 0, 0, &descriptions);
    let minf = boxed(b"minf", &boxed(b"stbl", &stsd));

    let mdia = boxed(b"mdia", &[mdhd, hdlr, minf].concat());
    let mut parts = vec![tkhd, mdia];
    if let Some(name) = made.name {
        parts.push(boxed(b"udta", &boxed(b"name", name.as_bytes())));
    }
    boxed(b"trak", &parts.concat())
}

fn moov(tracks: &[Made]) -> Vec<u8> {
    // mvhd version 0: times, a time scale of 1000, 61440 units: 61.44 seconds.
    let mut header = vec![0; 8];
    header.extend_from_slice(&1000u32.to_be_bytes());
    header.extend_from_slice(&61_440u32.to_be_bytes());
    header.extend_from_slice(&[0; 80]);
    let mut parts = vec![full(b"mvhd", 0, 0, &header)];
    parts.extend(tracks.iter().map(trak));
    boxed(b"moov", &parts.concat())
}

fn picture() -> Made {
    Made {
        id: 1,
        kind: b"vide",
        codec: b"avc1",
        enabled: true,
        group: 0,
        language: "und",
        name: None,
        handler: "VideoHandler",
        wide: false,
    }
}

/// A movie as a recorder writes it: the media first, its header last.
fn recorded(tracks: &[Made]) -> Vec<u8> {
    [
        boxed(b"ftyp", b"isom\0\0\x02\0isomiso2avc1mp41"),
        boxed(b"free", &[]),
        boxed(b"mdat", &[7; 4096]),
        moov(tracks),
    ]
    .concat()
}

#[test]
fn a_movie_s_tracks_are_read_with_its_header_last() {
    let mut stereo = Made::audio(2, "Stereo");
    stereo.enabled = true;
    let mut german = Made::audio(3, "Mono");
    german.language = "deu";
    let file = recorded(&[picture(), stereo, german]);

    let info = read(&mut Cursor::new(file)).unwrap();
    assert!((info.duration - 61.44).abs() < 1e-9);
    assert_eq!(info.tracks.len(), 3);
    let [video, first, second] = &info.tracks[..] else { unreachable!() };
    assert_eq!(
        (video.kind, &video.codec, video.size, video.enabled),
        (TrackKind::Video, b"avc1", (1280, 720), true)
    );
    assert_eq!(video.name, "VideoHandler");
    assert_eq!(
        (
            first.id,
            first.kind,
            &first.codec,
            first.channels,
            first.sample_rate,
            first.enabled,
            first.group
        ),
        (2, TrackKind::Audio, b"mp4a", 2, 48_000, true, 1)
    );
    assert_eq!((first.name.as_str(), first.language.as_str()), ("Stereo", "und"));
    assert_eq!((second.channels, second.enabled, second.language.as_str()), (1, false, "deu"));
    assert!((second.duration - 2.0).abs() < 1e-9);
}

#[test]
fn version_1_headers_and_64_bit_sizes_are_read() {
    let mut track = Made::audio(9, "Stereo");
    track.wide = true;
    let file = [boxed(b"ftyp", b"isom"), boxed_wide(b"mdat", &[0; 100]), moov(&[track])].concat();
    let info = read(&mut Cursor::new(file)).unwrap();
    assert_eq!(info.tracks[0].id, 9);
    assert_eq!(info.tracks[0].group, 1);
    assert!((info.tracks[0].duration - 2.0).abs() < 1e-9);
}

#[test]
fn a_track_s_extended_language_wins() {
    let mut track = trak(&Made::audio(2, "Mono"));
    // elng, appended to mdia: the track's box and its media's both grow by it.
    let tag = full(b"elng", 0, 0, b"pt-BR\0");
    let media_at = track.windows(4).position(|w| w == b"mdia").unwrap() - 4;
    let grow = |bytes: &mut Vec<u8>, at: usize| {
        let size = u32::from_be_bytes(bytes[at..at + 4].try_into().unwrap()) + tag.len() as u32;
        bytes[at..at + 4].copy_from_slice(&size.to_be_bytes());
    };
    let media_end =
        media_at + u32::from_be_bytes(track[media_at..media_at + 4].try_into().unwrap()) as usize;
    track.splice(media_end..media_end, tag.iter().copied());
    grow(&mut track, media_at);
    grow(&mut track, 0);

    let mut header = vec![0; 8];
    header.extend_from_slice(&1000u32.to_be_bytes());
    header.extend_from_slice(&0u32.to_be_bytes());
    header.extend_from_slice(&[0; 80]);
    let file = boxed(b"moov", &[full(b"mvhd", 0, 0, &header), track].concat());
    let info = read(&mut Cursor::new(file)).unwrap();
    assert_eq!(info.tracks[0].language, "pt-BR");
    // A movie whose header says no duration lasts as long as its longest track.
    assert!((info.duration - 2.0).abs() < 1e-9);
}

#[test]
fn what_is_no_mp4_says_so() {
    assert!(matches!(
        read(&mut Cursor::new(b"not a movie at all".to_vec())),
        Err(Mp4Error::Malformed(_) | Mp4Error::NoMovie)
    ));
    assert!(matches!(read(&mut Cursor::new(Vec::new())), Err(Mp4Error::NoMovie)));
    let media_only = [boxed(b"ftyp", b"isom"), boxed(b"mdat", &[1; 64])].concat();
    assert!(matches!(read(&mut Cursor::new(media_only)), Err(Mp4Error::NoMovie)));
}

/// A file cut off anywhere - a download that stopped, a recorder that crashed - is refused, never
/// a panic, and one cut within its header is never read as whole.
#[test]
fn a_movie_cut_off_anywhere_is_refused() {
    let mut stereo = Made::audio(2, "Stereo");
    stereo.wide = true;
    let file = recorded(&[picture(), stereo, Made::audio(3, "Mono")]);
    let header_at = file.len() - moov(&[]).len();
    for length in 0..file.len() {
        let read = read(&mut Cursor::new(file[..length].to_vec()));
        assert!(read.is_err(), "cut at {length} of {} was read", file.len());
        if length > header_at {
            assert!(matches!(read, Err(Mp4Error::Malformed(_))), "cut at {length}");
        }
    }
}

/// Bytes changed inside the header give a track with odd values or an error, never a panic.
#[test]
fn a_damaged_header_never_panics() {
    let file = recorded(&[picture(), Made::audio(2, "Stereo")]);
    let header_at = file.len() - moov(&[picture(), Made::audio(2, "Stereo")]).len();
    for at in header_at..file.len() {
        for value in [0u8, 1, 0x7F, 0xFF] {
            let mut damaged = file.clone();
            damaged[at] = value;
            let _ = read(&mut Cursor::new(damaged));
        }
    }
}

#[test]
fn names_and_languages_are_read_as_written() {
    // A QuickTime counted string: its length first.
    assert_eq!(text(b"\x0bSoundHandle\0"), "SoundHandle");
    assert_eq!(text(b"Stereo"), "Stereo");
    assert_eq!(text(b""), "");
    assert_eq!(three_letters(packed_language("eng")), "eng");
    assert_eq!(three_letters(0), "und");
}

#[test]
fn quicktime_s_version_2_sound_keeps_its_rate_further_on() {
    let mut entry = vec![0; 8];
    entry.extend_from_slice(&2u16.to_be_bytes());
    entry.extend_from_slice(&[0; 6]);
    entry.extend_from_slice(&[0; 16]);
    entry.extend_from_slice(&44_100f64.to_bits().to_be_bytes());
    entry.extend_from_slice(&6u32.to_be_bytes());
    entry.extend_from_slice(&[0; 20]);
    let mut descriptions = 1u32.to_be_bytes().to_vec();
    descriptions.extend_from_slice(&boxed(b"lpcm", &entry));
    let media = boxed(b"minf", &boxed(b"stbl", &full(b"stsd", 0, 0, &descriptions)));
    let (codec, _, channels, rate) = sample_entry(&media, TrackKind::Audio).unwrap();
    assert_eq!((&codec, channels, rate), (b"lpcm", 6, 44_100));
}
