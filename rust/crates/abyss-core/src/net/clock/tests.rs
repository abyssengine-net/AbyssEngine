use super::*;

const STEP: f64 = 1.0 / 60.0;

/// The first word numbers the player's next step past the server's by the round trip and the
/// margin; before it, no step has a number.
#[test]
fn the_server_s_first_word_numbers_the_steps_ahead_of_its_own() {
    let mut clock = Clock::default();
    assert_eq!(clock.step(10), None);
    assert!(!clock.is_set());

    // 100 ms there and back is six steps.
    clock.told(500, 0, 0, 0.1, STEP);
    assert_eq!(clock.step(11), Some(501 + 6 + 2));
    assert_eq!(clock.step(12), Some(501 + 6 + 3));
    assert_eq!(clock.rate(), 0.0);
}

/// Inputs that come with less margin than they should run the clock faster, and with more slower,
/// never past a twentieth; a margin measured of a step before the last numbering is passed over.
#[test]
fn a_margin_off_nudges_the_clock() {
    let mut clock = Clock::default();
    clock.step(1);
    clock.told(100, 0, 0, 0.0, STEP);
    let first = clock.step(2).unwrap();

    clock.told(100, first - 1, -2, 0.0, STEP);
    assert_eq!(clock.rate(), 0.0, "measured before the clock was set");

    for _ in 0..50 {
        clock.told(100, first, 0, 0.0, STEP);
    }
    assert!(clock.rate() > 0.0 && clock.rate() <= MOST_NUDGE, "{}", clock.rate());

    for _ in 0..50 {
        clock.told(100, first, 12, 0.0, STEP);
    }
    assert!(clock.rate() < 0.0, "{}", clock.rate());
    for _ in 0..200 {
        clock.told(100, first, EARLY_LIMIT, 0.0, STEP);
    }
    assert_eq!(clock.rate(), -MOST_NUDGE);
    assert_eq!(clock.step(3), Some(first + 1), "nudging numbers nothing again");
}

/// Inputs far too late or too early number the steps again at once, by as much as the margin is
/// off, and the clock runs at the game's speed again.
#[test]
fn a_margin_far_off_numbers_the_steps_again() {
    let mut clock = Clock::default();
    clock.step(1);
    clock.told(100, 0, 0, 0.0, STEP);
    let first = clock.step(2).unwrap();

    clock.told(100, first, -10, 0.0, STEP);
    assert_eq!(clock.step(3), Some(first + 1 + 12), "ten late, two more for the margin");
    assert_eq!(clock.rate(), 0.0);

    clock.told(100, first + 5, -10, 0.0, STEP);
    assert_eq!(clock.step(4), Some(first + 14), "measured before the steps were numbered again");

    clock.told(100, first + 14, 40, 0.0, STEP);
    assert_eq!(clock.step(5), Some(first + 15 - 38));
}

/// A word that came before the step's length was known, or numbers no game reaches, number the
/// steps as far as they go and no further.
#[test]
fn numbers_past_any_game_s_go_no_further() {
    let mut clock = Clock::default();
    clock.told(7, 0, 0, 0.05, 0.0);
    assert_eq!(clock.step(1), Some(7 + 1 + 2), "no step's length: the round trip not counted");

    let mut clock = Clock::default();
    clock.told(u64::MAX, 0, 0, f64::INFINITY, STEP);
    let first = clock.step(1).unwrap();
    assert_eq!(first, i64::MAX as u64);
    clock.told(u64::MAX, first, i64::from(i32::MIN), 0.0, STEP);
    assert!(clock.step(2).is_some());
}
