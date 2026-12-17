//! A player's clock of the steps it shares with its server.
//!
//! A server numbers its fixed steps as it takes them. A player numbers its own as the server's
//! clock says, ahead of the server: its inputs for a step must reach the server before the server
//! takes that step, so the player takes it as long before as they take to cross, and
//! [`TARGET_MARGIN`] steps more for a datagram that comes late.
//!
//! # Kept there
//!
//! As inputs arrive, the server measures how early they came: the margin, in steps, between the
//! step a datagram's newest inputs are for and the next step it takes. It tells the player the
//! least margin since it last said, with the step it measured, and its own last step, on
//! [`STEPS`](super::STEPS): the server's step (`u64`), the step measured (`u64`, 0 for none), the
//! numbering it was of (`u8`) and the margin (`i32`), little-endian. The player runs its fixed clock
//! up to [`MOST_NUDGE`] faster where its inputs come with too little margin, and slower where with
//! too much, so a network that gets slower or faster is followed without a jump. One far off - the
//! first word, or a margin past [`LATE_LIMIT`] or [`EARLY_LIMIT`] - sets the player's step numbers
//! at once.
//!
//! # Numberings
//!
//! Each time the steps are numbered counts, wrapping, and a player's inputs cross under the
//! numbering they were set in ([`super::inputs`]). A margin measured of an earlier numbering's is
//! passed over: inputs still on their way as the steps were numbered again say nothing of the new
//! numbers, which, set back, are below the old ones, so the step measured cannot tell them apart.

/// How many steps early a player's inputs are to reach its server: room for a datagram that comes
/// late without the server's taking the step before.
pub const TARGET_MARGIN: f64 = 2.0;

/// How much faster or slower than the game's a player's fixed clock runs at most, to keep its
/// margin: a twentieth, which no one sees.
pub const MOST_NUDGE: f64 = 0.05;

/// How late a player's inputs may arrive before its steps are numbered again at once, in steps:
/// further, nudging would take seconds, each step's inputs lost.
pub const LATE_LIMIT: i64 = -4;

/// How early a player's inputs may arrive before its steps are numbered again at once, in steps:
/// further, every press waits on the server that long, and nudging would take seconds.
pub const EARLY_LIMIT: i64 = 18;

/// How much faster the clock runs for each step of margin it lacks.
const GAIN: f64 = 0.01;

/// How much of each margin told is taken into the margin the clock keeps to: some, so one datagram
/// that came late nudges it a little.
const SMOOTHING: f64 = 0.2;

/// A player's numbering of the steps it shares with its server; see the module's notes.
#[derive(Clone, Debug, Default)]
pub struct Clock {
    /// What is added to this copy's own count of its fixed steps for the shared number: none until
    /// the server's clock first came.
    offset: Option<i64>,
    /// This copy's own number for its last step.
    local: u64,
    /// How many times the steps were numbered, wrapping: the numbering this copy's inputs cross
    /// under, and the one a margin told must be of.
    numbering: u8,
    /// The margin its inputs arrive with, as told and smoothed.
    margin: f64,
    /// How much faster the fixed clock runs than the game's: from -[`MOST_NUDGE`] to it.
    rate: f64,
}

impl Clock {
    /// The shared number of this copy's own step `local`, which it takes now: none until the
    /// server's clock came.
    pub fn step(&mut self, local: u64) -> Option<u64> {
        self.local = local;
        local.checked_add_signed(self.offset?)
    }

    /// Reads what the server said: its last step `server`, and the least `margin` the inputs it
    /// measured arrived with, of the datagram of step `measured` (0 for none) in the steps'
    /// `numbering`. `round_trip` and `step` are seconds: how long a datagram takes there and back,
    /// and a fixed step. Numbers no game reaches, as from a server that lies, number the steps as
    /// far as they go, never past.
    pub fn told(
        &mut self,
        server: u64,
        measured: u64,
        numbering: u8,
        margin: i64,
        round_trip: f64,
        step: f64,
    ) {
        let Some(offset) = self.offset else {
            let crossing = if step > 0.0 { (round_trip / step).round() as u64 } else { 0 };
            self.number(server.saturating_add(crossing).saturating_add(1 + TARGET_MARGIN as u64));
            return;
        };
        if measured == 0 || numbering != self.numbering {
            return;
        }
        if !(LATE_LIMIT..=EARLY_LIMIT).contains(&margin) {
            let next = (self.local + 1).saturating_add_signed(offset);
            self.number(next.saturating_add_signed(TARGET_MARGIN as i64 - margin));
            return;
        }
        self.margin += SMOOTHING * (margin as f64 - self.margin);
        self.rate = ((TARGET_MARGIN - self.margin) * GAIN).clamp(-MOST_NUDGE, MOST_NUDGE);
    }

    /// Numbers this copy's next step `next`, running the clock at the game's speed.
    fn number(&mut self, next: u64) {
        let next = next.min(i64::MAX as u64);
        self.offset = Some((next as i64).saturating_sub(self.local as i64).saturating_sub(1));
        self.numbering = self.numbering.wrapping_add(1);
        self.margin = TARGET_MARGIN;
        self.rate = 0.0;
    }

    /// How many times the steps were numbered, wrapping: what this copy's inputs cross under.
    pub fn numbering(&self) -> u8 {
        self.numbering
    }

    /// How much faster than the game's the fixed clock is to run: from -[`MOST_NUDGE`], slower, to
    /// it.
    pub fn rate(&self) -> f64 {
        self.rate
    }

    /// Whether the steps are numbered: the server's clock came.
    pub fn is_set(&self) -> bool {
        self.offset.is_some()
    }
}

#[cfg(test)]
mod tests;
