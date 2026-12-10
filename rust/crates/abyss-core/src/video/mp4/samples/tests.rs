//! Sample tables made here box by box, as encoders write them, and one written by the platform's
//! own encoder.

use super::*;

fn boxed(kind: &[u8; 4], body: &[u8]) -> Vec<u8> {
    let mut out = (u32::try_from(body.len() + 8).unwrap()).to_be_bytes().to_vec();
    out.extend_from_slice(kind);
    out.extend_from_slice(body);
    out
}

fn full(kind: &[u8; 4], version: u8, body: &[u8]) -> Vec<u8> {
    let mut out = vec![version, 0, 0, 0];
    out.extend_from_slice(body);
    boxed(kind, &out)
}

fn words(values: &[u32]) -> Vec<u8> {
    values.iter().flat_map(|value| value.to_be_bytes()).collect()
}

/// A movie header with a time scale of 1000.
fn mvhd() -> Vec<u8> {
    let mut header = vec![0; 8];
    header.extend_from_slice(&1000u32.to_be_bytes());
    header.extend_from_slice(&0u32.to_be_bytes());
    header.extend_from_slice(&[0; 80]);
    full(b"mvhd", 0, &header)
}

/// A track of `scale` units a second whose sample table is `table`'s boxes, with `edits` before
/// its media where given.
fn trak(scale: u32, table: &[u8], edits: Option<Vec<u8>>) -> Vec<u8> {
    let mut media_header = vec![0; 8];
    media_header.extend_from_slice(&scale.to_be_bytes());
    media_header.extend_from_slice(&[0; 8]);
    let minf = boxed(b"minf", &boxed(b"stbl", table));
    let mdia = boxed(b"mdia", &[full(b"mdhd", 0, &media_header), minf].concat());
    boxed(b"trak", &[edits.unwrap_or_default(), mdia].concat())
}

fn stsd(entry: &[u8]) -> Vec<u8> {
    full(b"stsd", 0, &[1u32.to_be_bytes().to_vec(), entry.to_vec()].concat())
}

/// An `avc1` entry of High profile, level 3.1, with its `avcC`.
fn avc1() -> Vec<u8> {
    let mut fields = vec![0; 78];
    fields[24..26].copy_from_slice(&64u16.to_be_bytes());
    fields[26..28].copy_from_slice(&48u16.to_be_bytes());
    boxed(b"avc1", &[fields, boxed(b"avcC", &[1, 0x64, 0x00, 0x1F, 0xFF, 0xE1])].concat())
}

/// An `mp4a` entry, version 0, whose `esds` says AAC LC at 48 kHz in stereo.
fn mp4a() -> Vec<u8> {
    let mut fields = vec![0; 28];
    fields[16..18].copy_from_slice(&2u16.to_be_bytes());
    fields[24..28].copy_from_slice(&(48_000u32 << 16).to_be_bytes());
    let specific = [0x05, 0x02, 0x11, 0x90];
    let mut config = vec![0x04, 13 + specific.len() as u8, 0x40, 0x15, 0, 0, 0];
    config.extend_from_slice(&[0; 8]);
    config.extend_from_slice(&specific);
    // An ES_Descriptor whose length is written in four bytes, as some muxers write every one.
    let mut es = vec![0x03, 0x80, 0x80, 0x80, 3 + config.len() as u8, 0, 1, 0];
    es.extend_from_slice(&config);
    boxed(b"mp4a", &[fields, full(b"esds", 0, &es)].concat())
}

/// Five pictures of 10 units each at 30 units a second (3 fps), reordered as B-frames are: I P B B
/// P in the file, shown I B B P P (10, 40, 20, 30, 50), with picture 1 the only key one; two chunks of 3 and 2.
fn pictures() -> Vec<u8> {
    [
        stsd(&avc1()),
        full(b"stts", 0, &words(&[1, 5, 10])),
        full(b"ctts", 0, &words(&[4, 1, 10, 1, 30, 2, 0, 1, 10])),
        full(b"stss", 0, &words(&[1, 1])),
        full(b"stsc", 0, &words(&[1, 1, 3, 1])),
        full(b"stsz", 0, &words(&[0, 5, 100, 20, 30, 40, 50])),
        full(b"stco", 0, &words(&[2, 1000, 5000])),
    ]
    .concat()
}

#[test]
fn pictures_are_found_in_their_chunks_and_shown_in_their_order() {
    let movie = [mvhd(), trak(30, &pictures(), None)].concat();
    let track = of(&movie, 0).unwrap();
    assert_eq!(&track.codec, b"avc1");
    assert_eq!(track.config, [1, 0x64, 0x00, 0x1F, 0xFF, 0xE1]);
    let offsets: Vec<u64> = track.samples.iter().map(|sample| sample.offset).collect();
    assert_eq!(offsets, [1000, 1100, 1120, 5000, 5040]);
    let sizes: Vec<u32> = track.samples.iter().map(|sample| sample.size).collect();
    assert_eq!(sizes, [100, 20, 30, 40, 50]);
    let shown: Vec<f64> = track.samples.iter().map(|sample| (sample.time * 30.0).round()).collect();
    assert_eq!(shown, [10.0, 40.0, 20.0, 30.0, 50.0]);
    let sync: Vec<bool> = track.samples.iter().map(|sample| sample.sync).collect();
    assert_eq!(sync, [true, false, false, false, false]);
    assert_eq!(track.codec_string().as_deref(), Some("avc1.64001f"));
}

#[test]
fn an_edit_list_starts_the_movie_where_its_media_edit_says() {
    // The first picture is shown at 10 units, which the edit list makes the movie's start, after
    // an empty edit of half a second in the movie's thousandths.
    let elst = full(b"elst", 0, &words(&[2, 500, u32::MAX, 0x0001_0000, 1000, 10, 0x0001_0000]));
    let edits = boxed(b"edts", &elst);
    let movie = [mvhd(), trak(30, &pictures(), Some(edits))].concat();
    let track = of(&movie, 0).unwrap();
    assert!((track.samples[0].time - 0.5).abs() < 1e-9);
    assert!((track.samples[3].time - (0.5 + 20.0 / 30.0)).abs() < 1e-9);
}

#[test]
fn a_decoder_starts_at_the_key_picture_before_the_time_asked() {
    let mut table = pictures();
    // Pictures 1 and 4 are key pictures.
    let stss = full(b"stss", 0, &words(&[1, 1]));
    let at = table.windows(stss.len()).position(|w| w == stss.as_slice()).unwrap();
    table.splice(at..at + stss.len(), full(b"stss", 0, &words(&[2, 1, 4])));
    let movie = [mvhd(), trak(30, &table, None)].concat();
    let track = of(&movie, 0).unwrap();
    assert_eq!(track.start_for(0.0), 0);
    // Picture 4 is shown at 30 units, one second.
    assert_eq!(track.start_for(0.99), 0);
    assert_eq!(track.start_for(1.0), 3);
    assert_eq!(track.start_for(100.0), 3);
}

#[test]
fn an_aac_track_s_configuration_comes_from_its_descriptor() {
    let table = [
        stsd(&mp4a()),
        full(b"stts", 0, &words(&[1, 3, 1024])),
        full(b"stsc", 0, &words(&[1, 1, 3, 1])),
        // Every sample the same size.
        full(b"stsz", 0, &words(&[200, 3])),
        full(b"co64", 0, &[1u32.to_be_bytes(), 0u32.to_be_bytes(), 64u32.to_be_bytes()].concat()),
    ]
    .concat();
    let edits = boxed(
        b"edts",
        &full(
            b"elst",
            1,
            &[
                1u32.to_be_bytes().to_vec(),
                2048u64.to_be_bytes().to_vec(),
                1024u64.to_be_bytes().to_vec(),
                0x0001_0000u32.to_be_bytes().to_vec(),
            ]
            .concat(),
        ),
    );
    let movie = [mvhd(), trak(48_000, &table, Some(edits))].concat();
    let track = of(&movie, 0).unwrap();
    assert_eq!((track.object_type, track.config.as_slice()), (0x40, &[0x11, 0x90][..]));
    assert_eq!(track.codec_string().as_deref(), Some("mp4a.40.2"));
    let offsets: Vec<u64> = track.samples.iter().map(|sample| sample.offset).collect();
    assert_eq!(offsets, [64, 264, 464]);
    // The encoder's priming, the first 1024 frames, comes before the movie's start.
    let times: Vec<f64> =
        track.samples.iter().map(|sample| (sample.time * 48_000.0).round()).collect();
    assert_eq!(times, [-1024.0, 0.0, 1024.0]);
    assert!(track.samples.iter().all(|sample| sample.sync));
}

#[test]
fn an_hevc_track_s_codec_is_written_as_browsers_take_it() {
    // Main profile, compatible with profiles 1 and 2, Main tier, level 3.1 (93), its progressive
    // and frame-only constraints set: Apple's example in ISO/IEC 14496-15 E.3.
    let config = [1, 0x01, 0x60, 0, 0, 0, 0xB0, 0, 0, 0, 0, 0, 93];
    let track = TrackSamples {
        codec: *b"hvc1",
        config: config.to_vec(),
        object_type: 0,
        samples: Vec::new(),
    };
    assert_eq!(track.codec_string().as_deref(), Some("hvc1.1.6.L93.B0"));
}

#[test]
fn a_fragmented_file_says_so() {
    let table = [
        stsd(&avc1()),
        full(b"stts", 0, &words(&[0])),
        full(b"stsc", 0, &words(&[0])),
        full(b"stsz", 0, &words(&[0, 0])),
        full(b"stco", 0, &words(&[0])),
    ]
    .concat();
    let movie = [mvhd(), trak(30, &table, None), boxed(b"mvex", &[])].concat();
    assert!(matches!(of(&movie, 0), Err(Mp4Error::Fragmented)));
    assert!(matches!(of(&movie, 1), Err(Mp4Error::Malformed(_))));
}

/// Bytes changed anywhere in a track's tables give odd samples or an error, never a panic.
#[test]
fn damaged_tables_never_panic() {
    let movie = [mvhd(), trak(30, &pictures(), None), trak(48_000, &stsd(&mp4a()), None)].concat();
    for at in 0..movie.len() {
        for value in [0u8, 1, 0x7F, 0x80, 0xFF] {
            let mut damaged = movie.clone();
            damaged[at] = value;
            let _ = of(&damaged, 0);
            let _ = of(&damaged, 1);
        }
    }
}

/// The platform's own encoder's file: its pictures one a thirtieth of a second apart from zero,
/// the first a key one, every sample inside the file, and its sound AAC.
#[cfg(all(any(windows, target_os = "macos"), feature = "editor"))]
#[test]
fn a_recorded_video_s_samples_are_read() {
    use crate::video::testing::{FPS, Scratch, write};

    let scratch = Scratch::new("samples");
    let path = scratch.0.join("recorded.mp4");
    write(&path);
    let bytes = std::fs::read(&path).unwrap();
    let movie = super::super::movie(&mut std::io::Cursor::new(&bytes)).unwrap();
    let info = super::super::movie_of(&movie).unwrap();
    for (index, made) in info.tracks.iter().enumerate() {
        let track = of(&movie, index).unwrap();
        assert!(!track.samples.is_empty());
        assert!(track.samples[0].sync);
        for sample in &track.samples {
            assert!(sample.offset + u64::from(sample.size) <= bytes.len() as u64);
        }
        if made.kind == super::super::TrackKind::Video {
            assert_eq!(track.samples.len(), FPS as usize * 2);
            let mut shown: Vec<f64> = track.samples.iter().map(|sample| sample.time).collect();
            shown.sort_by(f64::total_cmp);
            for (index, time) in shown.iter().enumerate() {
                assert!((time - index as f64 / f64::from(FPS)).abs() < 2e-3, "{index}: {time}");
            }
            assert!(track.codec_string().unwrap().starts_with("avc1."));
        } else {
            assert_eq!(track.codec_string().as_deref(), Some("mp4a.40.2"));
        }
    }
}
