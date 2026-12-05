//! A bus's effects: Kira's, run in the bus's order before its fader (Reverb, Low Pass, High Pass,
//! EQ, Delay, Compressor and Distortion), each with settings that can change while a sound plays.
//!
//! # One table of settings
//!
//! Every effect kind has a list of settings ([`EffectKind::fields`]): each one's display name, its
//! key in `settings/audio.json`, its minimum and maximum, a new effect's value, its unit, and
//! whether a slider moves through it logarithmically, as for a frequency or a time. The editor
//! draws an effect's settings from it and validates a mix by it, through `abyss_audio_effects`,
//! so it is the one place a setting is described.
//!
//! # Disabled, and bypassed
//!
//! Kira has no switch on an effect, so a disabled effect, or one on a bypassed bus, is set fully
//! dry: its Mix zero, or an EQ's gains zero decibels. That is heard at once and stops nothing.
//! Kira takes a track's effects when the track is created, a delay's length with them, so an
//! effect added, removed or moved, or a Delay's Time changed, rebuilds the mix's tracks.
//!
//! # EQ
//!
//! Three of Kira's single-band filters: a low shelf, a bell and a high shelf, each with its gain
//! and frequency, and the bell its width.

#[cfg(feature = "audio")]
use std::time::Duration;

#[cfg(feature = "audio")]
use kira::effect::compressor::{CompressorBuilder, CompressorHandle};
#[cfg(feature = "audio")]
use kira::effect::delay::{DelayBuilder, DelayHandle};
#[cfg(feature = "audio")]
use kira::effect::distortion::{DistortionBuilder, DistortionHandle, DistortionKind};
#[cfg(feature = "audio")]
use kira::effect::eq_filter::{EqFilterBuilder, EqFilterHandle, EqFilterKind};
#[cfg(feature = "audio")]
use kira::effect::filter::{FilterBuilder, FilterHandle, FilterMode};
#[cfg(feature = "audio")]
use kira::effect::reverb::{ReverbBuilder, ReverbHandle};
#[cfg(feature = "audio")]
use kira::track::TrackBuilder;
#[cfg(feature = "audio")]
use kira::{Decibels, Mix, Tween};

#[cfg(test)]
mod tests;

/// A kind of effect, by the number the boundary gives it.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(u32)]
pub enum EffectKind {
    /// A room's reverberation.
    Reverb = 0,
    /// Takes away what is above a frequency.
    LowPass = 1,
    /// Takes away what is below a frequency.
    HighPass = 2,
    /// Lifts or lowers the lows, a band in the middle, and the highs.
    Eq = 3,
    /// An echo, which feeds back into itself.
    Delay = 4,
    /// Turns down what is louder than a threshold.
    Compressor = 5,
    /// Clips what is driven past full scale.
    Distortion = 6,
}

/// Every kind of effect, in the order the editor lists them.
pub const EFFECT_KINDS: [EffectKind; 7] = [
    EffectKind::Reverb,
    EffectKind::LowPass,
    EffectKind::HighPass,
    EffectKind::Eq,
    EffectKind::Delay,
    EffectKind::Compressor,
    EffectKind::Distortion,
];

/// A setting of an effect, by the number the boundary gives it: what a game's code changes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(u32)]
pub enum EffectValue {
    /// How much a reverb's room reverberates: a bigger room the more.
    RoomSize = 0,
    /// How fast the highs leave a reverb.
    Damping = 1,
    /// How stereo a reverb is, from mono.
    StereoWidth = 2,
    /// How much of what an effect makes is heard, from zero, none of it, to one, all of it.
    Mix = 3,
    /// A filter's frequency, in hertz.
    Cutoff = 4,
    /// How much a filter rings at its cutoff.
    Resonance = 5,
    /// An EQ's low shelf, in decibels.
    LowGain = 6,
    /// Where an EQ's low shelf turns, in hertz.
    LowFrequency = 7,
    /// An EQ's bell, in decibels.
    MidGain = 8,
    /// Where an EQ's bell is, in hertz.
    MidFrequency = 9,
    /// How narrow an EQ's bell is: its Q.
    MidWidth = 10,
    /// An EQ's high shelf, in decibels.
    HighGain = 11,
    /// Where an EQ's high shelf turns, in hertz.
    HighFrequency = 12,
    /// How long a delay is, in milliseconds.
    Time = 13,
    /// How much of a delay feeds back into it, in decibels.
    Feedback = 14,
    /// What a compressor turns down above, in decibels.
    Threshold = 15,
    /// How much a compressor turns down: four to one makes four decibels over its threshold one.
    Ratio = 16,
    /// How fast a compressor comes in, in milliseconds.
    Attack = 17,
    /// How fast a compressor lets go, in milliseconds.
    Release = 18,
    /// What a compressor turns what it made up by, in decibels.
    MakeupGain = 19,
    /// How a distortion clips: hard, zero, or soft, one.
    Clip = 20,
    /// How far a distortion drives what it is given, in decibels.
    Drive = 21,
}

/// One setting of a kind of effect, as the table describes it.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Field {
    /// Which setting it is.
    pub value: EffectValue,
    /// What `settings/audio.json` calls it.
    pub key: &'static str,
    /// What the inspector calls it.
    pub name: &'static str,
    /// The least it goes.
    pub least: f32,
    /// The most it goes.
    pub most: f32,
    /// Where a new effect starts.
    pub start: f32,
    /// What it is counted in: `Hz`, `ms`, `dB`, `%` for a share shown as a percentage, `:1` for a
    /// ratio, or nothing.
    pub unit: &'static str,
    /// Whether a slider moves through it as a logarithm: a frequency, a time, a ratio, a width.
    pub log: bool,
    /// For a setting that is one of a few, what each is called, by its number; empty otherwise.
    pub choices: &'static [&'static str],
    /// What `settings/audio.json` calls each of [`choices`](Self::choices).
    pub choice_keys: &'static [&'static str],
}

#[allow(clippy::too_many_arguments)]
const fn number(
    value: EffectValue,
    key: &'static str,
    name: &'static str,
    least: f32,
    most: f32,
    start: f32,
    unit: &'static str,
    log: bool,
) -> Field {
    Field { value, key, name, least, most, start, unit, log, choices: &[], choice_keys: &[] }
}

const fn mix(start: f32) -> Field {
    number(EffectValue::Mix, "mix", "Mix", 0.0, 1.0, start, "%", false)
}

const fn filter() -> [Field; 3] {
    [
        number(EffectValue::Cutoff, "cutoff", "Cutoff", 20.0, 20_000.0, 1000.0, "Hz", true),
        number(EffectValue::Resonance, "resonance", "Resonance", 0.0, 1.0, 0.0, "", false),
        mix(1.0),
    ]
}

const REVERB: [Field; 4] = [
    number(EffectValue::RoomSize, "roomSize", "Room Size", 0.0, 0.99, 0.9, "", false),
    number(EffectValue::Damping, "damping", "Damping", 0.0, 1.0, 0.1, "", false),
    number(EffectValue::StereoWidth, "stereoWidth", "Stereo Width", 0.0, 1.0, 1.0, "", false),
    mix(0.5),
];

const LOW_PASS: [Field; 3] = filter();

const HIGH_PASS: [Field; 3] = filter();

const EQ: [Field; 7] = [
    number(EffectValue::LowGain, "lowGain", "Low Gain", -24.0, 24.0, 0.0, "dB", false),
    number(
        EffectValue::LowFrequency,
        "lowFrequency",
        "Low Frequency",
        20.0,
        1000.0,
        200.0,
        "Hz",
        true,
    ),
    number(EffectValue::MidGain, "midGain", "Mid Gain", -24.0, 24.0, 0.0, "dB", false),
    number(
        EffectValue::MidFrequency,
        "midFrequency",
        "Mid Frequency",
        100.0,
        10_000.0,
        1000.0,
        "Hz",
        true,
    ),
    number(EffectValue::MidWidth, "midWidth", "Mid Width", 0.1, 10.0, 1.0, "", true),
    number(EffectValue::HighGain, "highGain", "High Gain", -24.0, 24.0, 0.0, "dB", false),
    number(
        EffectValue::HighFrequency,
        "highFrequency",
        "High Frequency",
        1000.0,
        20_000.0,
        5000.0,
        "Hz",
        true,
    ),
];

const DELAY: [Field; 3] = [
    number(EffectValue::Time, "time", "Time", 10.0, 2000.0, 500.0, "ms", true),
    number(EffectValue::Feedback, "feedback", "Feedback", -60.0, 0.0, -6.0, "dB", false),
    mix(0.5),
];

const COMPRESSOR: [Field; 6] = [
    number(EffectValue::Threshold, "threshold", "Threshold", -60.0, 0.0, -20.0, "dB", false),
    number(EffectValue::Ratio, "ratio", "Ratio", 1.0, 20.0, 4.0, ":1", true),
    number(EffectValue::Attack, "attack", "Attack", 0.1, 100.0, 10.0, "ms", true),
    number(EffectValue::Release, "release", "Release", 10.0, 1000.0, 100.0, "ms", true),
    number(EffectValue::MakeupGain, "makeupGain", "Makeup Gain", 0.0, 24.0, 0.0, "dB", false),
    mix(1.0),
];

const DISTORTION: [Field; 3] = [
    Field {
        value: EffectValue::Clip,
        key: "clip",
        name: "Kind",
        least: 0.0,
        most: 1.0,
        start: 0.0,
        unit: "",
        log: false,
        choices: &["Hard Clip", "Soft Clip"],
        choice_keys: &CLIP_KEYS,
    },
    number(EffectValue::Drive, "drive", "Drive", 0.0, 48.0, 0.0, "dB", false),
    mix(1.0),
];

/// What `settings/audio.json` calls a choice of [`EffectValue::Clip`], by its number.
pub const CLIP_KEYS: [&str; 2] = ["hard", "soft"];

impl EffectKind {
    /// What `settings/audio.json` calls it.
    pub fn key(self) -> &'static str {
        match self {
            Self::Reverb => "reverb",
            Self::LowPass => "lowPass",
            Self::HighPass => "highPass",
            Self::Eq => "eq",
            Self::Delay => "delay",
            Self::Compressor => "compressor",
            Self::Distortion => "distortion",
        }
    }

    /// What the editor calls it.
    pub fn name(self) -> &'static str {
        match self {
            Self::Reverb => "Reverb",
            Self::LowPass => "Low Pass",
            Self::HighPass => "High Pass",
            Self::Eq => "EQ",
            Self::Delay => "Delay",
            Self::Compressor => "Compressor",
            Self::Distortion => "Distortion",
        }
    }

    /// Its settings, in the order the inspector shows them.
    pub fn fields(self) -> &'static [Field] {
        match self {
            Self::Reverb => &REVERB,
            Self::LowPass => &LOW_PASS,
            Self::HighPass => &HIGH_PASS,
            Self::Eq => &EQ,
            Self::Delay => &DELAY,
            Self::Compressor => &COMPRESSOR,
            Self::Distortion => &DISTORTION,
        }
    }

    /// The kind `settings/audio.json` calls `key`.
    pub fn from_key(key: &str) -> Option<Self> {
        EFFECT_KINDS.into_iter().find(|kind| kind.key() == key)
    }

    /// Where its setting `value` is among its fields, if it has it.
    pub fn index_of(self, value: EffectValue) -> Option<usize> {
        self.fields().iter().position(|field| field.value == value)
    }
}

impl EffectValue {
    /// The setting of number `number`, as the boundary gives it.
    pub fn from_number(number: u32) -> Option<Self> {
        ALL_VALUES.into_iter().find(|value| *value as u32 == number)
    }
}

const ALL_VALUES: [EffectValue; 22] = [
    EffectValue::RoomSize,
    EffectValue::Damping,
    EffectValue::StereoWidth,
    EffectValue::Mix,
    EffectValue::Cutoff,
    EffectValue::Resonance,
    EffectValue::LowGain,
    EffectValue::LowFrequency,
    EffectValue::MidGain,
    EffectValue::MidFrequency,
    EffectValue::MidWidth,
    EffectValue::HighGain,
    EffectValue::HighFrequency,
    EffectValue::Time,
    EffectValue::Feedback,
    EffectValue::Threshold,
    EffectValue::Ratio,
    EffectValue::Attack,
    EffectValue::Release,
    EffectValue::MakeupGain,
    EffectValue::Clip,
    EffectValue::Drive,
];

/// One effect on a bus: its kind, whether it is on, and its settings, in its kind's order.
#[derive(Debug, Clone, PartialEq)]
pub struct BusEffect {
    /// What kind it is.
    pub kind: EffectKind,
    /// Whether it is on; one off is turned dry.
    pub on: bool,
    values: Vec<f32>,
}

impl BusEffect {
    /// A new effect of `kind`, on, every setting where it starts.
    pub fn new(kind: EffectKind) -> Self {
        Self { kind, on: true, values: kind.fields().iter().map(|field| field.start).collect() }
    }

    /// Its settings, in its kind's order.
    pub fn values(&self) -> &[f32] {
        &self.values
    }

    /// Its setting `value`, if its kind has it.
    pub fn get(&self, value: EffectValue) -> Option<f32> {
        self.kind.index_of(value).map(|at| self.values[at])
    }

    /// Changes its setting `value`, kept between the least and the most it goes, and a choice to a
    /// whole one; whether its kind has it and `amount` is a number.
    pub fn set(&mut self, value: EffectValue, amount: f32) -> bool {
        let Some(at) = self.kind.index_of(value) else {
            return false;
        };
        if amount.is_nan() {
            return false;
        }
        let field = &self.kind.fields()[at];
        let held = amount.clamp(field.least, field.most);
        self.values[at] = if field.choices.is_empty() { held } else { held.round() };
        true
    }

    /// The effect a JSON object of `settings/audio.json` says: `{"kind": "lowPass", "on": false,
    /// "cutoff": 2400}`, a setting it leaves out where it starts.
    ///
    /// # Errors
    ///
    /// What is wrong with it, for the mix's refusal: no kind or one there is not, a setting its
    /// kind has not, or one that is no number of the range, or no choice there is.
    pub fn from_json(object: &serde_json::Map<String, serde_json::Value>) -> Result<Self, String> {
        let kind = match object.get("kind") {
            Some(serde_json::Value::String(key)) => {
                EffectKind::from_key(key).ok_or_else(|| format!("{key} is no kind of effect"))?
            }
            _ => return Err("an effect says no kind".to_owned()),
        };
        let mut effect = Self::new(kind);
        for (key, given) in object {
            match key.as_str() {
                "kind" => {}
                "on" => {
                    effect.on = given
                        .as_bool()
                        .ok_or_else(|| format!("{}'s on is no tick", kind.name()))?;
                }
                _ => {
                    let field = kind
                        .fields()
                        .iter()
                        .find(|field| field.key == key)
                        .ok_or_else(|| format!("{} has no {key}", kind.name()))?;
                    let amount = if field.choices.is_empty() {
                        given
                            .as_f64()
                            .map(|number| number as f32)
                            .filter(|number| number.is_finite())
                    } else {
                        given
                            .as_str()
                            .and_then(|choice| {
                                field.choice_keys.iter().position(|each| *each == choice)
                            })
                            .map(|at| at as f32)
                    };
                    let amount = amount
                        .ok_or_else(|| format!("{}'s {key} is not one it can be", kind.name()))?;
                    effect.set(field.value, amount);
                }
            }
        }
        Ok(effect)
    }

    /// Adds it to `track` at its settings, for its handles; whether it is on, and its bus
    /// bypassed, is the handles' to say, which the mix tunes as soon as it has made its tracks.
    #[cfg(feature = "audio")]
    pub(crate) fn build(&self, track: &mut TrackBuilder) -> EffectHandle {
        let value = |value: EffectValue| f64::from(self.get(value).unwrap_or(0.0));
        let mix = |start: f64| Mix(start as f32);
        match self.kind {
            EffectKind::Reverb => EffectHandle::Reverb(
                track.add_effect(
                    ReverbBuilder::new()
                        .feedback(value(EffectValue::RoomSize))
                        .damping(value(EffectValue::Damping))
                        .stereo_width(value(EffectValue::StereoWidth))
                        .mix(mix(value(EffectValue::Mix))),
                ),
            ),
            EffectKind::LowPass | EffectKind::HighPass => EffectHandle::Filter(
                track.add_effect(
                    FilterBuilder::new()
                        .mode(if self.kind == EffectKind::LowPass {
                            FilterMode::LowPass
                        } else {
                            FilterMode::HighPass
                        })
                        .cutoff(value(EffectValue::Cutoff))
                        .resonance(value(EffectValue::Resonance))
                        .mix(mix(value(EffectValue::Mix))),
                ),
            ),
            EffectKind::Eq => {
                let gain = |value: f64| Decibels(value as f32);
                EffectHandle::Eq(Box::new([
                    track.add_effect(EqFilterBuilder::new(
                        EqFilterKind::LowShelf,
                        value(EffectValue::LowFrequency),
                        gain(value(EffectValue::LowGain)),
                        SHELF_Q,
                    )),
                    track.add_effect(EqFilterBuilder::new(
                        EqFilterKind::Bell,
                        value(EffectValue::MidFrequency),
                        gain(value(EffectValue::MidGain)),
                        value(EffectValue::MidWidth),
                    )),
                    track.add_effect(EqFilterBuilder::new(
                        EqFilterKind::HighShelf,
                        value(EffectValue::HighFrequency),
                        gain(value(EffectValue::HighGain)),
                        SHELF_Q,
                    )),
                ]))
            }
            EffectKind::Delay => EffectHandle::Delay(
                track.add_effect(
                    DelayBuilder::new()
                        .delay_time(Duration::from_secs_f64(value(EffectValue::Time) / 1000.0))
                        .feedback(Decibels(value(EffectValue::Feedback) as f32))
                        .mix(mix(value(EffectValue::Mix))),
                ),
            ),
            EffectKind::Compressor => EffectHandle::Compressor(
                track.add_effect(
                    CompressorBuilder::new()
                        .threshold(value(EffectValue::Threshold))
                        .ratio(value(EffectValue::Ratio))
                        .attack_duration(Duration::from_secs_f64(
                            value(EffectValue::Attack) / 1000.0,
                        ))
                        .release_duration(Duration::from_secs_f64(
                            value(EffectValue::Release) / 1000.0,
                        ))
                        .makeup_gain(Decibels(value(EffectValue::MakeupGain) as f32))
                        .mix(mix(value(EffectValue::Mix))),
                ),
            ),
            EffectKind::Distortion => EffectHandle::Distortion(
                track.add_effect(
                    DistortionBuilder::new()
                        .kind(clip(value(EffectValue::Clip)))
                        .drive(Decibels(value(EffectValue::Drive) as f32))
                        .mix(mix(value(EffectValue::Mix))),
                ),
            ),
        }
    }

    /// Whether a track made with it is one made with `other`: the same kind, and for a delay the
    /// same time, which Kira takes as the track is made.
    pub(crate) fn same_shape(&self, other: &Self) -> bool {
        self.kind == other.kind
            && (self.kind != EffectKind::Delay
                || self.get(EffectValue::Time) == other.get(EffectValue::Time))
    }
}

/// How wide an EQ's shelves turn.
#[cfg(feature = "audio")]
const SHELF_Q: f64 = std::f64::consts::FRAC_1_SQRT_2;

#[cfg(feature = "audio")]
fn clip(value: f64) -> DistortionKind {
    if value >= 0.5 { DistortionKind::SoftClip } else { DistortionKind::HardClip }
}

/// What an effect on a track is changed through, by its kind.
#[cfg(feature = "audio")]
pub(crate) enum EffectHandle {
    Reverb(ReverbHandle),
    Filter(FilterHandle),
    Eq(Box<[EqFilterHandle; 3]>),
    Delay(DelayHandle),
    Compressor(CompressorHandle),
    Distortion(DistortionHandle),
}

#[cfg(feature = "audio")]
impl EffectHandle {
    /// Turns the effect to `effect`'s settings over `tween`, dry when `dry`: every setting Kira
    /// changes as it plays, which is all of them but a delay's time.
    pub(crate) fn tune(&mut self, effect: &BusEffect, dry: bool, tween: Tween) {
        let value = |value: EffectValue| f64::from(effect.get(value).unwrap_or(0.0));
        let mix = Mix(if dry { 0.0 } else { value(EffectValue::Mix) as f32 });
        match self {
            Self::Reverb(handle) => {
                handle.set_feedback(value(EffectValue::RoomSize), tween);
                handle.set_damping(value(EffectValue::Damping), tween);
                handle.set_stereo_width(value(EffectValue::StereoWidth), tween);
                handle.set_mix(mix, tween);
            }
            Self::Filter(handle) => {
                handle.set_cutoff(value(EffectValue::Cutoff), tween);
                handle.set_resonance(value(EffectValue::Resonance), tween);
                handle.set_mix(mix, tween);
            }
            Self::Eq(bands) => {
                let gain = |value: f64| Decibels(if dry { 0.0 } else { value as f32 });
                let [low, mid, high] = bands.as_mut();
                low.set_frequency(value(EffectValue::LowFrequency), tween);
                low.set_gain(gain(value(EffectValue::LowGain)), tween);
                mid.set_frequency(value(EffectValue::MidFrequency), tween);
                mid.set_gain(gain(value(EffectValue::MidGain)), tween);
                mid.set_q(value(EffectValue::MidWidth), tween);
                high.set_frequency(value(EffectValue::HighFrequency), tween);
                high.set_gain(gain(value(EffectValue::HighGain)), tween);
            }
            Self::Delay(handle) => {
                handle.set_feedback(Decibels(value(EffectValue::Feedback) as f32), tween);
                handle.set_mix(mix, tween);
            }
            Self::Compressor(handle) => {
                handle.set_threshold(value(EffectValue::Threshold), tween);
                handle.set_ratio(value(EffectValue::Ratio), tween);
                handle.set_attack_duration(
                    Duration::from_secs_f64(value(EffectValue::Attack) / 1000.0),
                    tween,
                );
                handle.set_release_duration(
                    Duration::from_secs_f64(value(EffectValue::Release) / 1000.0),
                    tween,
                );
                handle.set_makeup_gain(Decibels(value(EffectValue::MakeupGain) as f32), tween);
                handle.set_mix(mix, tween);
            }
            Self::Distortion(handle) => {
                handle.set_kind(clip(value(EffectValue::Clip)));
                handle.set_drive(Decibels(value(EffectValue::Drive) as f32), tween);
                handle.set_mix(mix, tween);
            }
        }
    }
}

/// Every kind of effect and its settings, as JSON, for the editor: `[{"kind": 0, "key":
/// "reverb", "name": "Reverb", "fields": [{"value": 0, "key": "roomSize", "name": "Room Size",
/// "least": 0, "most": 0.99, "start": 0.9, "unit": "", "log": false, "choices": []}, ...]}, ...]`.
pub fn table_json() -> String {
    let kinds: Vec<serde_json::Value> = EFFECT_KINDS
        .iter()
        .map(|kind| {
            serde_json::json!({
                "kind": *kind as u32,
                "key": kind.key(),
                "name": kind.name(),
                "fields": kind.fields().iter().map(|field| serde_json::json!({
                    "value": field.value as u32,
                    "key": field.key,
                    "name": field.name,
                    "least": field.least,
                    "most": field.most,
                    "start": field.start,
                    "unit": field.unit,
                    "log": field.log,
                    "choices": field.choices,
                    "choiceKeys": field.choice_keys,
                })).collect::<Vec<_>>(),
            })
        })
        .collect();
    serde_json::Value::Array(kinds).to_string()
}
