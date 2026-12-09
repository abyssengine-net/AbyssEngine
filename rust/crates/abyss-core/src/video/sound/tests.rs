//! A video's sound asked for frames as Kira asks, its rings filled here.

use kira::info::MockInfoBuilder;

use super::*;

/// What Kira's own rate asks for: a frame a 48000th of a second.
const DT: f64 = 1.0 / 48_000.0;

/// A ring of `channels` at `rate` holding `frames` frames of `value`, and its writing end.
fn ring(
    channels: u16,
    rate: u32,
    frames: usize,
    value: f32,
) -> ((Reading, u16, u32), rtrb::Producer<f32>) {
    let (mut producer, consumer) = rtrb::RingBuffer::new(48_000 * 2);
    for _ in 0..frames * usize::from(channels) {
        producer.push(value).unwrap();
    }
    ((consumer, channels, rate), producer)
}

fn made(
    rings: Vec<Option<(Reading, u16, u32)>>,
    volumes: &[f32],
) -> (Box<dyn Sound>, VideoControl, VideoSoundHandle) {
    let (data, handle) = VideoSoundData::new(rings, volumes);
    let (sound, control) = data.into_sound().unwrap();
    (sound, control, handle)
}

/// Asks for `count` frames.
fn ask(sound: &mut Box<dyn Sound>, count: usize) -> Vec<Frame> {
    let info = MockInfoBuilder::new().build();
    let mut out = vec![Frame::ZERO; count];
    sound.on_start_processing();
    sound.process(&mut out, DT, &info);
    out
}

#[test]
fn every_heard_track_is_mixed_at_its_own_volume() {
    let (stereo, _a) = ring(2, 48_000, 1000, 0.5);
    let (mono, _b) = ring(1, 48_000, 1000, 0.25);
    let (mut sound, _, handle) = made(vec![Some(stereo), Some(mono)], &[1.0, 0.0]);
    assert!(ask(&mut sound, 10).iter().all(|frame| (frame.left - 0.5).abs() < 1e-6));
    handle.shared.set_volume(1, 1.0);
    let both = ask(&mut sound, 10);
    assert!(
        both.iter()
            .all(|frame| (frame.left - 0.75).abs() < 1e-6 && (frame.right - 0.75).abs() < 1e-6)
    );
    // The clock follows the first heard track: 20 frames, one of them the second it reads ahead.
    assert!((handle.shared.played().1 - 19.0).abs() < 1e-9, "{:?}", handle.shared.played());
}

#[test]
fn a_track_short_of_samples_holds_them_all() {
    let (full, _a) = ring(2, 48_000, 1000, 0.5);
    let (short, mut filling) = ring(2, 48_000, 0, 0.25);
    let (mut sound, _, handle) = made(vec![Some(full), Some(short)], &[1.0, 1.0]);
    assert!(ask(&mut sound, 10).iter().all(|frame| frame.left == 0.0));
    assert_eq!(handle.shared.played().1, 0.0);
    for _ in 0..200 {
        filling.push(0.25).unwrap();
    }
    let heard = ask(&mut sound, 10);
    assert!(heard.iter().all(|frame| (frame.left - 0.75).abs() < 1e-6), "{heard:?}");
}

#[test]
fn a_track_at_its_end_is_heard_as_silence_and_the_rest_play_on() {
    let (long, _a) = ring(1, 48_000, 1000, 0.5);
    let (short, ended) = ring(1, 48_000, 5, 0.25);
    drop(ended);
    let (mut sound, _, handle) = made(vec![Some(long), Some(short)], &[1.0, 1.0]);
    let heard = ask(&mut sound, 20);
    assert!((heard[0].left - 0.75).abs() < 1e-6);
    assert!((heard[19].left - 0.5).abs() < 1e-6, "{heard:?}");
    assert!(!handle.shared.finished());

    let (alone, ending) = ring(1, 48_000, 3, 0.5);
    drop(ending);
    let (mut sound, _, handle) = made(vec![Some(alone)], &[1.0]);
    ask(&mut sound, 10);
    assert!(handle.shared.finished());
}

#[test]
fn it_plays_at_its_rate_and_a_track_at_another_rate_is_heard_at_kiras() {
    // A ramp, so where it is read is heard.
    let (mut producer, consumer) = rtrb::RingBuffer::new(4096);
    for at in 0..1000 {
        producer.push(at as f32).unwrap();
    }
    let (mut sound, control, _) = made(vec![Some((consumer, 1, 24_000))], &[1.0]);
    let heard = ask(&mut sound, 5);
    // Half a frame of the track a frame of Kira's: between its frames.
    let values: Vec<f32> = heard.iter().map(|frame| frame.left).collect();
    assert_eq!(values, [0.0, 0.5, 1.0, 1.5, 2.0]);

    control.set_rate(2.0);
    let faster: Vec<f32> = ask(&mut sound, 3).iter().map(|frame| frame.left).collect();
    assert_eq!(faster, [3.0, 4.0, 5.0]);
}

#[test]
fn new_rings_from_a_seek_start_the_clock_again() {
    let (first, _a) = ring(1, 48_000, 1000, 0.5);
    let (mut sound, _, mut handle) = made(vec![Some(first)], &[1.0]);
    ask(&mut sound, 100);
    assert!(handle.shared.played().1 > 90.0);

    let (after, _b) = ring(1, 48_000, 1000, 0.25);
    handle.swap(7, vec![Some(after)]);
    let heard = ask(&mut sound, 10);
    assert!(heard.iter().all(|frame| (frame.left - 0.25).abs() < 1e-6));
    let (swap, played) = handle.shared.played();
    assert_eq!(swap, 7);
    assert!((played - 9.0).abs() < 1e-9, "{played}");
    // The rings it let go of come back to be dropped here.
    handle.let_go_of();
}

#[test]
fn held_it_is_silent_and_takes_nothing() {
    let (track, _a) = ring(1, 48_000, 1000, 0.5);
    let (mut sound, control, handle) = made(vec![Some(track)], &[1.0]);
    control.pause();
    assert!(ask(&mut sound, 10).iter().all(|frame| frame.left == 0.0));
    assert_eq!(handle.shared.played().1, 0.0);
    control.resume();
    assert!((ask(&mut sound, 10)[0].left - 0.5).abs() < 1e-6);
    control.stop();
    assert!(sound.finished());
}
