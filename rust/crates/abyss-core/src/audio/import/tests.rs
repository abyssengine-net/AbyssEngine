use std::f32::consts::TAU;

use kira::sound::static_sound::StaticSoundData;

use super::*;

/// A clip of `seconds` at `rate`: a 440 Hz tone on its first channel and a 660 Hz one on its
/// second, at half the loudest a sample can be.
fn tone(seconds: f32, rate: u32, channels: usize) -> Decoded {
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
    let frames = (seconds * rate as f32) as usize;
    let channels = (0..channels)
        .map(|channel| {
            let pitch = 440.0 * (1.0 + channel as f32 * 0.5);
            (0..frames).map(|at| (at as f32 * pitch * TAU / rate as f32).sin() * 0.5).collect()
        })
        .collect();
    Decoded { sample_rate: rate, channels }
}

/// What a WAV of the clip, 16-bit PCM, is: a clip's file, as one is brought in.
fn file(clip: &Decoded) -> Vec<u8> {
    pcm(clip)
}

fn settings(compression: AudioCompression) -> AudioImportSettings {
    AudioImportSettings { compression: compression as u32, quality: 70, ..Default::default() }
}

/// How many times a channel crosses zero going up: its pitch, over its length.
fn rises(samples: &[f32]) -> usize {
    samples.windows(2).filter(|pair| pair[0] < 0.0 && pair[1] >= 0.0).count()
}

/// The largest difference between two channels' samples, over what both hold.
fn furthest(a: &[f32], b: &[f32]) -> f32 {
    a.iter().zip(b).map(|(a, b)| (a - b).abs()).fold(0.0, f32::max)
}

/// A file says what it holds - its frames, rate, channels and what it is encoded as - and its
/// waveform: for each channel in turn, each column the lowest and highest of its share; a clip of
/// fewer frames than columns has each frame across several.
#[test]
fn a_files_waveform_and_what_it_holds() {
    let clip = tone(1.0, 8_000, 2);
    let (shape, peaks) = super::peaks(&file(&clip), 100).unwrap();
    let pcm = AudioShape {
        frames: 8_000,
        sample_rate: 8_000,
        channels: 2,
        codec: AudioCodec::Pcm as u32,
        reserved: 0,
    };
    assert_eq!(shape, pcm);
    assert_eq!(peaks.len(), 2 * 100 * 2);
    for pair in peaks.chunks(2) {
        assert!(pair[0] < -0.45 && pair[1] > 0.45, "{pair:?}");
    }
    let share = &clip.channels[1][80..160];
    let low = share.iter().copied().fold(f32::MAX, f32::min);
    let high = share.iter().copied().fold(f32::MIN, f32::max);
    assert!(
        (peaks[202] - low).abs() < 1e-4 && (peaks[203] - high).abs() < 1e-4,
        "{:?} against {low} {high}",
        &peaks[202..204]
    );

    let (adpcm, _) = import_bytes(&file(&clip), &settings(AudioCompression::Adpcm))
        .map(|(_, bytes)| super::peaks(&bytes, 10).unwrap())
        .unwrap();
    assert_eq!((adpcm.codec, adpcm.frames), (AudioCodec::Adpcm as u32, 8_000));
    let (vorbis, _) = import_bytes(&file(&clip), &settings(AudioCompression::Vorbis))
        .map(|(_, bytes)| super::peaks(&bytes, 10).unwrap())
        .unwrap();
    assert_eq!(vorbis.codec, AudioCodec::Vorbis as u32);

    // A ramp: a column below zero its lowest where its share starts, one above its highest where it
    // ends.
    let ramp = Decoded {
        sample_rate: 8_000,
        channels: vec![(0..1_000).map(|at| at as f32 / 1_000.0 - 0.5).collect()],
    };
    let (_, steps) = super::peaks(&file(&ramp), 10).unwrap();
    assert!(
        (steps[6] - ramp.channels[0][300]).abs() < 1e-3,
        "{} against {}",
        steps[6],
        ramp.channels[0][300]
    );
    assert!(
        (steps[17] - ramp.channels[0][899]).abs() < 1e-3,
        "{} against {}",
        steps[17],
        ramp.channels[0][899]
    );

    let few = tone(0.001, 8_000, 1);
    let (shape, peaks) = super::peaks(&file(&few), 32).unwrap();
    assert_eq!((shape.frames, shape.channels, peaks.len()), (8, 1, 64));
    assert!(peaks.iter().all(|peak| (-0.5..=0.5).contains(peak)));
    assert!(peaks.iter().any(|&peak| peak > 0.1));
    assert!(super::peaks(b"no sound at all", 8).is_err());
}

/// A file read whole is its rate and each channel's samples from -1 to 1.
#[test]
fn a_file_is_read_whole() {
    let clip = tone(0.5, 22_050, 2);
    let read = decode(&file(&clip)).unwrap();
    assert_eq!((read.sample_rate, read.channels.len(), read.frames()), (22_050, 2, clip.frames()));
    assert!(furthest(&read.channels[1], &clip.channels[1]) < 1.0 / 16_000.0);

    assert!(decode(b"no sound at all").unwrap_err().contains("it is no sound"));
}

/// PCM is the clip in 16 bits, what it held kept to the last bit a 16-bit sample holds.
#[test]
fn pcm_is_the_clip_in_sixteen_bits() {
    let clip = tone(0.5, 44_100, 2);
    let (made, bytes) = import_bytes(&file(&clip), &settings(AudioCompression::Pcm)).unwrap();
    assert_eq!(&bytes[..4], b"RIFF");
    assert_eq!(
        made,
        ImportedAudio {
            bytes: bytes.len() as u64,
            frames: clip.frames() as u64,
            sample_rate: 44_100,
            channels: 2,
            source_rate: 44_100,
            source_channels: 2,
        }
    );
    assert_eq!(bytes.len(), 44 + clip.frames() * 4);

    let read = decode(&bytes).unwrap();
    assert!(furthest(&read.channels[0], &clip.channels[0]) < 1.0 / 16_000.0);
    assert!(StaticSoundData::from_cursor(std::io::Cursor::new(bytes)).is_ok());
}

/// ADPCM is four bits a sample: a quarter of PCM and a little more for each block's opening,
/// its tone heard as it was, and as many frames read back as went in.
#[test]
fn adpcm_is_four_bits_a_sample() {
    let clip = tone(1.0, 22_050, 2);
    let (made, bytes) = import_bytes(&file(&clip), &settings(AudioCompression::Adpcm)).unwrap();
    let pcm_length = clip.frames() * 4;
    assert!(bytes.len() < pcm_length / 3, "{} against {pcm_length}", bytes.len());
    assert_eq!((made.frames, made.channels, made.sample_rate), (clip.frames() as u64, 2, 22_050));

    let read = decode(&bytes).unwrap();
    assert_eq!((read.sample_rate, read.channels.len()), (22_050, 2));
    assert_eq!(read.frames(), clip.frames());
    for (got, want) in read.channels.iter().zip(&clip.channels) {
        assert!(furthest(got, want) < 0.02, "off by {}", furthest(got, want));
        assert_eq!(rises(got), rises(want));
    }
    assert!(StaticSoundData::from_cursor(std::io::Cursor::new(bytes)).is_ok());
}

/// Vorbis is an Ogg stream: smaller still, smaller at a lower quality, as many frames read back
/// as went in, its tone heard as it was, and the same bytes each time.
#[test]
fn vorbis_is_an_ogg_stream_its_quality_says_how_big() {
    let clip = tone(1.0, 44_100, 2);
    let source = file(&clip);
    let (made, bytes) = import_bytes(&source, &settings(AudioCompression::Vorbis)).unwrap();
    assert_eq!(&bytes[..4], b"OggS");
    assert_eq!((made.frames, made.channels, made.sample_rate), (clip.frames() as u64, 2, 44_100));
    assert!(bytes.len() * 8 < source.len(), "{} against {}", bytes.len(), source.len());

    let read = decode(&bytes).unwrap();
    assert_eq!(read.frames(), clip.frames());
    assert!(rises(&read.channels[0]).abs_diff(rises(&clip.channels[0])) <= 1);
    assert!(rises(&read.channels[1]).abs_diff(rises(&clip.channels[1])) <= 1);

    let low = AudioImportSettings { quality: 1, ..settings(AudioCompression::Vorbis) };
    let high = AudioImportSettings { quality: 100, ..settings(AudioCompression::Vorbis) };
    let (_, smaller) = import_bytes(&source, &low).unwrap();
    let (_, larger) = import_bytes(&source, &high).unwrap();
    assert!(smaller.len() < bytes.len() && bytes.len() < larger.len());

    assert_eq!(import_bytes(&source, &settings(AudioCompression::Vorbis)).unwrap().1, bytes);
    assert!(StaticSoundData::from_cursor(std::io::Cursor::new(bytes)).is_ok());
}

/// Mixed to mono, a clip is its channels' mean, one channel; a clip of one already is as it was.
#[test]
fn mono_is_the_channels_mean() {
    let clip = tone(0.25, 8_000, 2);
    let mono = to_mono(clip.clone());
    assert_eq!(mono.channels.len(), 1);
    let mean: Vec<f32> =
        (0..clip.frames()).map(|at| (clip.channels[0][at] + clip.channels[1][at]) / 2.0).collect();
    assert!(furthest(&mono.channels[0], &mean) < 1e-6);
    assert_eq!(to_mono(mono.clone()), mono);

    let pcm = AudioImportSettings { force_to_mono: 1, ..settings(AudioCompression::Pcm) };
    let (made, _) = import_bytes(&file(&clip), &pcm).unwrap();
    assert_eq!((made.channels, made.source_channels), (1, 2));
}

/// A lower sample rate has as many frames as it is lower, its tone the same pitch; a rate no lower
/// than the clip's own keeps it.
#[test]
fn a_lower_sample_rate_keeps_the_pitch() {
    let clip = tone(1.0, 44_100, 2);
    let half = resample(&clip, 22_050).unwrap();
    assert_eq!((half.sample_rate, half.channels.len()), (22_050, 2));
    assert!(half.frames().abs_diff(22_050) <= 2, "{} frames", half.frames());
    for (got, want) in half.channels.iter().zip(&clip.channels) {
        assert!(rises(got).abs_diff(rises(want)) <= 1, "{} against {}", rises(got), rises(want));
    }

    let lowered = AudioImportSettings { sample_rate: 22_050, ..settings(AudioCompression::Pcm) };
    let (made, _) = import_bytes(&file(&clip), &lowered).unwrap();
    assert_eq!((made.sample_rate, made.source_rate), (22_050, 44_100));

    let higher = AudioImportSettings { sample_rate: 48_000, ..settings(AudioCompression::Pcm) };
    let (kept, _) = import_bytes(&file(&clip), &higher).unwrap();
    assert_eq!((kept.sample_rate, kept.frames), (44_100, clip.frames() as u64));
}

/// What is not imported is refused, saying why: As Encoded, a compression there is not, a clip of
/// three channels, and a file that is no sound.
#[test]
fn what_cannot_be_imported_is_refused() {
    let source = file(&tone(0.25, 8_000, 1));
    assert!(
        import_bytes(&source, &settings(AudioCompression::AsEncoded))
            .unwrap_err()
            .contains("not imported")
    );
    let unknown = AudioImportSettings { compression: 9, ..Default::default() };
    assert!(import_bytes(&source, &unknown).unwrap_err().contains("9 is no compression format"));
    let three = file(&tone(0.25, 8_000, 3));
    assert!(
        import_bytes(&three, &settings(AudioCompression::Pcm)).unwrap_err().contains("3 channels")
    );
    assert!(import_bytes(b"RIFF", &settings(AudioCompression::Pcm)).is_err());
}

/// An import is written whole where it is asked to be, its folder made, and it says how long it is;
/// one whose source cannot be read says which.
#[test]
fn an_import_is_written_where_asked() {
    let root = std::env::temp_dir().join("abyss-audio-import-written");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).unwrap();
    let source = root.join("step.wav");
    std::fs::write(&source, file(&tone(0.25, 8_000, 1))).unwrap();
    let artifact = root.join("cache").join("audio").join("ab").join("step.ogg");

    let made = import(&source, &settings(AudioCompression::Vorbis), &artifact).unwrap();
    assert_eq!(made.bytes, std::fs::metadata(&artifact).unwrap().len());
    assert!(!artifact.with_extension("ogg.partial").exists());

    let missing =
        import(&root.join("gone.wav"), &settings(AudioCompression::Pcm), &artifact).unwrap_err();
    assert!(missing.to_string().contains("gone.wav"), "{missing}");

    assert_eq!(AudioCompression::Vorbis.extension(), "ogg");
    assert_eq!(AudioCompression::Adpcm.extension(), "wav");
    assert_eq!(AudioCompression::from_code(3), Some(AudioCompression::Pcm));
    assert_eq!(AudioCompression::from_code(4), None);
}
