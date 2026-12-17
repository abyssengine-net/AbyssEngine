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
    clock.told(500, 0, 0, 0, 0.1, STEP);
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
    clock.told(100, 0, 0, 0, 0.0, STEP);
    let first = clock.step(2).unwrap();

    clock.told(100, first - 1, 0, -2, 0.0, STEP);
    assert_eq!(clock.rate(), 0.0, "measured before the clock was set");
    let numbering = clock.numbering();

    for _ in 0..50 {
        clock.told(100, first, numbering, 0, 0.0, STEP);
    }
    assert!(clock.rate() > 0.0 && clock.rate() <= MOST_NUDGE, "{}", clock.rate());

    for _ in 0..50 {
        clock.told(100, first, numbering, 12, 0.0, STEP);
    }
    assert!(clock.rate() < 0.0, "{}", clock.rate());
    for _ in 0..200 {
        clock.told(100, first, numbering, EARLY_LIMIT, 0.0, STEP);
    }
    assert_eq!(clock.rate(), -MOST_NUDGE);
    assert_eq!(clock.step(3), Some(first + 1), "nudging numbers nothing again");
}

/// Inputs far too late or too early number the steps again at once, by as much as the margin is
/// off, and the clock runs at the game's speed again; a margin measured of the steps as they were
/// numbered before is passed over.
#[test]
fn a_margin_far_off_numbers_the_steps_again() {
    let mut clock = Clock::default();
    clock.step(1);
    clock.told(100, 0, 0, 0, 0.0, STEP);
    let first = clock.step(2).unwrap();

    let numbering = clock.numbering();
    clock.told(100, first, numbering, -10, 0.0, STEP);
    assert_eq!(clock.step(3), Some(first + 1 + 12), "ten late, two more for the margin");
    assert_eq!(clock.rate(), 0.0);

    clock.told(100, first + 5, numbering, -10, 0.0, STEP);
    assert_eq!(clock.step(4), Some(first + 14), "measured before the steps were numbered again");

    clock.told(100, first + 14, clock.numbering(), 40, 0.0, STEP);
    assert_eq!(clock.step(5), Some(first + 15 - 38));
}

/// A word that came before the step's length was known, or numbers no game reaches, number the
/// steps as far as they go and no further.
#[test]
fn numbers_past_any_game_s_go_no_further() {
    let mut clock = Clock::default();
    clock.told(7, 0, 0, 0, 0.05, 0.0);
    assert_eq!(clock.step(1), Some(7 + 1 + 2), "no step's length: the round trip not counted");

    let mut clock = Clock::default();
    clock.told(u64::MAX, 0, 0, 0, f64::INFINITY, STEP);
    let first = clock.step(1).unwrap();
    assert_eq!(first, i64::MAX as u64);
    clock.told(u64::MAX, first, clock.numbering(), i64::from(i32::MIN), 0.0, STEP);
    assert!(clock.step(2).is_some());
}

/// Steps numbered back are below the old numbers, so a margin measured of the old numbering's
/// inputs, still on their way as they were numbered again, names a step past the new first one: its
/// numbering, not its step, tells it is passed over, and the steps are not numbered back twice.
#[test]
fn a_margin_of_steps_numbered_before_is_passed_over_when_numbered_back() {
    let mut clock = Clock::default();
    clock.step(1);
    clock.told(100, 0, 0, 0, 0.0, STEP);
    let first = clock.step(2).unwrap();
    let before = clock.numbering();

    clock.told(100, first, before, 30, 0.0, STEP);
    let back = clock.step(3).unwrap();
    assert_eq!(back, first + 1 - 28, "thirty early, numbered back to two");
    assert_ne!(clock.numbering(), before);

    clock.told(100, first + 1, before, 29, 0.0, STEP);
    assert_eq!(clock.step(4), Some(back + 1), "of the numbering before");

    clock.told(100, back, clock.numbering(), 30, 0.0, STEP);
    assert_eq!(clock.step(5), Some(back + 2 - 28), "of this numbering");
}
