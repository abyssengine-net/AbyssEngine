use super::*;

const STEREO_48K: SoundTrack = SoundTrack { channels: 2, rate: 48_000 };

#[test]
fn a_run_heard_as_it_is_decoded_is_kept() {
    let samples = vec![0.1, -0.1, 0.2, -0.2];
    assert_eq!(fit(samples.clone(), 2, 48_000, STEREO_48K), samples);
}

#[test]
fn channels_are_mixed_down_copied_up_or_cut() {
    assert_eq!(fit(vec![0.2, 0.4], 2, 48_000, SoundTrack { channels: 1, rate: 48_000 }), [0.3]);
    assert_eq!(fit(vec![0.5, 0.25], 1, 48_000, STEREO_48K), [0.5, 0.5, 0.25, 0.25]);
    let six = SoundTrack { channels: 6, rate: 48_000 };
    assert_eq!(fit(vec![0.1, 0.2], 2, 48_000, six), [0.1, 0.2, 0.0, 0.0, 0.0, 0.0]);
    assert_eq!(fit(vec![1.0, 2.0, 3.0, 4.0, 5.0, 6.0], 6, 48_000, STEREO_48K), [1.0, 2.0]);
}

/// HE-AAC's sound comes at twice the rate of the file's core: halved, it lasts as long.
#[test]
fn another_rate_is_drawn_between_its_frames() {
    let mono = SoundTrack { channels: 1, rate: 24_000 };
    let ramp: Vec<f32> = (0..8).map(|frame| frame as f32).collect();
    assert_eq!(fit(ramp, 1, 48_000, mono), [0.0, 2.0, 4.0, 6.0]);
    let doubled = fit(vec![0.0, 1.0], 1, 24_000, SoundTrack { channels: 1, rate: 48_000 });
    assert_eq!(doubled, [0.0, 0.5, 1.0, 1.0]);
}

#[test]
fn what_comes_before_the_movie_s_start_is_cut_off() {
    let primed = Run { time: -0.5, samples: (0..8).map(|sample| sample as f32).collect() };
    // Four frames a second, two channels: the first half second is two frames.
    let kept = from_zero(primed, 2, 4).unwrap();
    assert_eq!(kept.time, 0.0);
    assert_eq!(kept.samples, [4.0, 5.0, 6.0, 7.0]);
    assert!(from_zero(Run { time: -2.0, samples: vec![0.0; 4] }, 2, 4).is_none());
    let after = Run { time: 1.0, samples: vec![0.5; 4] };
    assert_eq!(from_zero(after, 2, 4).unwrap().samples, [0.5; 4]);
}

#[test]
fn a_sound_decoder_starts_two_samples_early() {
    let sample = |time: f64| Sample { offset: 0, size: 1, time, duration: 0.25, sync: true };
    let track = TrackSamples {
        codec: *b"mp4a",
        config: Vec::new(),
        object_type: 0x40,
        samples: (0..8).map(|index| sample(f64::from(index) * 0.25 - 0.25)).collect(),
    };
    assert_eq!(sound_start(&track, 0.0), 0);
    assert_eq!(sound_start(&track, 1.0), 3);
    assert_eq!(sound_start(&track, 1.1), 3);
    assert_eq!(sound_start(&track, 100.0), 5);
}

/// A 3 x 2 picture's planes, each row padded to 8 bytes, as a browser may lay them out.
fn padded(rows: &[&[u8]]) -> Vec<u8> {
    rows.iter()
        .flat_map(|row| row.iter().copied().chain(std::iter::repeat_n(0xEE, 8 - row.len())))
        .collect()
}

#[test]
fn nv12_comes_out_tight_from_rows_with_padding() {
    let luma = padded(&[&[1, 2, 3], &[4, 5, 6]]);
    let chroma = padded(&[&[10, 20, 30, 40]]);
    let bytes = [luma.clone(), chroma].concat();
    let picture = nv12("NV12", &bytes, &[(0, 8), (luma.len(), 8)], 3, 2, 0.5).unwrap();
    assert_eq!(picture.luma, [1, 2, 3, 4, 5, 6]);
    assert_eq!(picture.chroma, [10, 20, 30, 40]);
    assert_eq!(picture.time, 0.5);
}

#[test]
fn separate_color_planes_are_interleaved() {
    let luma = padded(&[&[1, 2, 3], &[4, 5, 6]]);
    // I420: a blue and a red plane, half the width and height, rounded up.
    let bytes = [luma.clone(), padded(&[&[10, 11]]), padded(&[&[20, 21]])].concat();
    let planes = [(0, 8), (16, 8), (24, 8)];
    let picture = nv12("I420", &bytes, &planes, 3, 2, 0.0).unwrap();
    assert_eq!(picture.chroma, [10, 20, 11, 21]);
    // I444: whole planes, every other row and column taken.
    let bytes =
        [luma, padded(&[&[10, 99, 11], &[98, 97, 96]]), padded(&[&[20, 99, 21], &[98, 97, 96]])]
            .concat();
    let planes = [(0, 8), (16, 8), (32, 8)];
    let picture = nv12("I444", &bytes, &planes, 3, 2, 0.0).unwrap();
    assert_eq!(picture.chroma, [10, 20, 11, 21]);
}

/// RGBA is turned into NV12 in the colors a picture is drawn with: a small one's red as BT.601
/// writes it in its limited range.
#[test]
fn rgba_is_turned_into_the_colors_a_picture_is_drawn_with() {
    let red: Vec<u8> = (0..4).flat_map(|_| [255, 0, 0, 255]).collect();
    let picture = nv12("RGBA", &red, &[(0, 8)], 2, 2, 0.0).unwrap();
    assert_eq!(picture.luma, [81; 4]);
    assert_eq!(picture.chroma, [90, 240]);
}

#[test]
fn a_short_picture_is_refused() {
    assert!(nv12("NV12", &[0; 5], &[(0, 3), (6, 4)], 3, 2, 0.0).is_err());
    assert!(nv12("I420", &[0; 64], &[(0, 8)], 3, 2, 0.0).is_err());
}
