//! The game's mix: its buses, as the project's `settings/audio.json` lays them out (Master, and
//! others each sending to Master or to an earlier bus), each a Kira track that the sounds played
//! on it, and the buses sending to it, are mixed through.
//!
//! # Buses by id
//!
//! A bus is known by a number the editor gives it, Master's being zero, which stays with it when
//! it is renamed; an Audio Source's Output holds it, and a sound is played on a bus by it
//! ([`super::PlayOptions::bus`]). Game code names a bus by its name, which is looked up here
//! ([`BusLayout::named`]). A sound requested on a bus the layout lacks plays on Master.
//!
//! # Volume, mute and solo
//!
//! A bus's fader is in decibels, from -80 to +6; Kira treats anything at or below -60 as silence.
//! A muted bus is silent, and while any bus is soloed, every bus that is not soloed, not on the
//! path from a soloed one to Master, and not sending to a soloed one is silent too.
//!
//! # What a game changes
//!
//! Game code can change a bus's volume and mute during play ([`super::GameAudio`]): the mix is
//! then the project's plus the game's changes, which the end of play undoes. A volume is given in
//! decibels or as a linear fraction from zero to one, which [`linear_to_decibels`] and
//! [`decibels_to_linear`] convert between.
//!
//! # Effects
//!
//! A bus runs its effects in order before its fader ([`super::effect`]); a disabled one, or every
//! one of a bypassed bus, is set fully dry. Game code changes an effect's settings, enables it, and
//! bypasses a bus until play ends, as it changes a volume.
//!
//! # Meters
//!
//! Each track measures the peak sample of each channel passing through it, after its effects and
//! before its fader; the editor's meters show that times the fader's gain, which is what leaves
//! it.

#[cfg(feature = "audio")]
use std::sync::Arc;
#[cfg(feature = "audio")]
use std::sync::atomic::{AtomicU32, Ordering};

#[cfg(feature = "audio")]
use kira::effect::{Effect, EffectBuilder};
#[cfg(feature = "audio")]
use kira::info::Info;
#[cfg(feature = "audio")]
use kira::track::{TrackBuilder, TrackHandle};
#[cfg(feature = "audio")]
use kira::{Decibels, Frame, Tween};
use serde::Deserialize;

#[cfg(feature = "audio")]
use super::effect::EffectHandle;
#[cfg(feature = "audio")]
use super::effect::EffectKind;
use super::effect::{BusEffect, EffectValue};
use crate::error::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// Master's identity.
pub const MASTER: u64 = 0;

/// The quietest a fader goes, in decibels.
pub const LEAST_VOLUME: f32 = -80.0;

/// The loudest a fader goes, in decibels.
pub const MOST_VOLUME: f32 = 6.0;

/// A share of the whole - one as loud as it is, a half half as loud - in decibels: 20 log10 of it,
/// so a half is about -6. Zero, or less, is [`LEAST_VOLUME`], the quietest a fader goes, which is
/// silent, rather than minus infinity, so it can be given to a bus as it is.
pub fn linear_to_decibels(linear: f32) -> f32 {
    if linear > 0.0 { (20.0 * linear.log10()).max(LEAST_VOLUME) } else { LEAST_VOLUME }
}

/// A tween of `seconds`, at once for zero or less.
#[cfg(feature = "audio")]
fn over(seconds: f32) -> Tween {
    Tween { duration: std::time::Duration::from_secs_f32(seconds.max(0.0)), ..Tween::default() }
}

/// Decibels as a share of the whole, zero being one: what [`linear_to_decibels`] undoes. The
/// quietest a fader goes, or less, is zero, since a bus there is silent.
pub fn decibels_to_linear(decibels: f32) -> f32 {
    if decibels > LEAST_VOLUME { 10_f32.powf(decibels / 20.0) } else { 0.0 }
}

/// One bus, as the project's mix says it.
#[derive(Debug, Clone, PartialEq)]
pub struct BusSettings {
    /// Its identity, which stays with it as it is renamed: zero for Master.
    pub id: u64,
    /// What it is called, which a game's code names it by.
    pub name: String,
    /// Its fader, in decibels.
    pub volume: f32,
    /// Whether it is muted.
    pub mute: bool,
    /// Whether it is soloed.
    pub solo: bool,
    /// The bus it sends to; read for every bus but Master, which sends to the speakers.
    pub send: u64,
    /// Whether its effects are bypassed: each turned dry.
    pub bypass: bool,
    /// Its effects, in the order they run.
    pub effects: Vec<BusEffect>,
    /// Whether its sounds, and those of every bus that sends to it, follow the game's time scale:
    /// slowed, sped up and held with it. A sound's own pitch is scaled by it.
    pub follows_time_scale: bool,
}

/// One bus as `settings/audio.json` writes it.
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct WrittenBus {
    id: u64,
    name: String,
    #[serde(default)]
    volume: f32,
    #[serde(default)]
    mute: bool,
    #[serde(default)]
    solo: bool,
    #[serde(default)]
    send: u64,
    #[serde(default)]
    bypass: bool,
    #[serde(default)]
    effects: Vec<serde_json::Map<String, serde_json::Value>>,
    #[serde(default, rename = "followsTimeScale")]
    follows_time_scale: bool,
}

/// The project's mix: its buses in the order the Audio tab shows them, Master first.
#[derive(Debug, Clone, PartialEq)]
pub struct BusLayout {
    buses: Vec<BusSettings>,
}

impl Default for BusLayout {
    /// Master alone, at zero decibels: a project that has said nothing of its mix.
    fn default() -> Self {
        Self { buses: vec![master()] }
    }
}

fn master() -> BusSettings {
    BusSettings {
        id: MASTER,
        name: "Master".to_owned(),
        volume: 0.0,
        mute: false,
        solo: false,
        send: MASTER,
        bypass: false,
        effects: Vec::new(),
        follows_time_scale: false,
    }
}

#[derive(Deserialize)]
struct Written {
    buses: Vec<WrittenBus>,
}

impl BusLayout {
    /// The layout `json` says, as `settings/audio.json` holds it: `{"buses": [{"id": 0, "name":
    /// "Master"}, {"id": 1, "name": "Music", "volume": -6, "send": 0}]}`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for text that is not one, saying why: Master not first, two
    /// buses of one identity or one name, a bus with no name, one sending to a bus not before it,
    /// or a volume that is no number.
    pub fn parse(json: &str) -> AbyssResult<Self> {
        let written: Written = serde_json::from_str(json)
            .map_err(|why| AbyssError::InvalidAudio(format!("the mix cannot be read: {why}")))?;
        let mut buses = Vec::with_capacity(written.buses.len());
        for bus in written.buses {
            let mut effects = Vec::with_capacity(bus.effects.len());
            for (at, object) in bus.effects.iter().enumerate() {
                effects.push(BusEffect::from_json(object).map_err(|why| {
                    AbyssError::InvalidAudio(format!(
                        "the mix cannot be read: {}'s effect {at}: {why}",
                        bus.name
                    ))
                })?);
            }
            buses.push(BusSettings {
                id: bus.id,
                name: bus.name,
                volume: bus.volume,
                mute: bus.mute,
                solo: bus.solo,
                send: bus.send,
                bypass: bus.bypass,
                effects,
                follows_time_scale: bus.follows_time_scale,
            });
        }
        Self::new(buses)
    }

    /// The layout of `buses`, as [`parse`](Self::parse) checks them.
    ///
    /// # Errors
    ///
    /// As [`parse`](Self::parse).
    pub fn new(buses: Vec<BusSettings>) -> AbyssResult<Self> {
        let refused =
            |why: String| Err(AbyssError::InvalidAudio(format!("the mix cannot be used: {why}")));
        if buses.first().map(|bus| bus.id) != Some(MASTER) {
            return refused("its first bus is not Master, of identity zero".to_owned());
        }

        for (at, bus) in buses.iter().enumerate() {
            let before = &buses[..at];
            if bus.name.trim().is_empty() {
                return refused(format!("bus {} has no name", bus.id));
            }
            if before.iter().any(|other| other.id == bus.id) {
                return refused(format!("two buses are {}", bus.id));
            }
            if before.iter().any(|other| other.name == bus.name) {
                return refused(format!("two buses are called {}", bus.name));
            }
            if at > 0 && !before.iter().any(|other| other.id == bus.send) {
                return refused(format!(
                    "{} sends to {}, which is no bus before it",
                    bus.name, bus.send
                ));
            }
            if !bus.volume.is_finite() {
                return refused(format!("{}'s volume is no number", bus.name));
            }
        }

        Ok(Self { buses })
    }

    /// Its buses, Master first.
    pub fn buses(&self) -> &[BusSettings] {
        &self.buses
    }

    /// The bus called `name`, if there is one.
    pub fn named(&self, name: &str) -> Option<u64> {
        self.buses.iter().find(|bus| bus.name == name).map(|bus| bus.id)
    }

    /// Where the bus `id` is in the order, if it is there.
    pub fn index_of(&self, id: u64) -> Option<usize> {
        self.buses.iter().position(|bus| bus.id == id)
    }

    /// Whether two layouts have the same buses in the same places, each sending where it did: what
    /// a change of volume, mute or solo or a name leaves as it was, and the tracks with it.
    pub fn same_shape(&self, other: &Self) -> bool {
        self.buses.len() == other.buses.len()
            && self.buses.iter().zip(&other.buses).all(|(a, b)| {
                a.id == b.id
                    && (a.id == MASTER || a.send == b.send)
                    && a.effects.len() == b.effects.len()
                    && a.effects.iter().zip(&b.effects).all(|(x, y)| x.same_shape(y))
            })
    }

    /// Whether this is `before` with buses added after its own: what the Audio tab's Add Bus makes,
    /// which leaves every track as it was and makes the new ones.
    pub fn extends(&self, before: &Self) -> bool {
        self.buses.len() > before.buses.len()
            && Self { buses: self.buses[..before.buses.len()].to_vec() }.same_shape(before)
    }

    /// Whether the bus `id` is heard: not muted, and, while any bus is soloed, soloed itself, on
    /// the way from a soloed one to Master, or sending to a soloed one.
    pub fn heard(&self, id: u64) -> bool {
        let Some(bus) = self.buses.iter().find(|bus| bus.id == id) else {
            return false;
        };
        if bus.mute {
            return false;
        }
        if !self.buses.iter().any(|bus| bus.solo) {
            return true;
        }
        let soloed = |id: u64| self.buses.iter().any(|bus| bus.id == id && bus.solo);
        self.route(id).any(soloed)
            || self
                .buses
                .iter()
                .filter(|bus| bus.solo)
                .any(|bus| self.route(bus.id).any(|on| on == id))
    }

    /// The buses from `id` to Master, itself first.
    fn route(&self, id: u64) -> impl Iterator<Item = u64> + '_ {
        let mut at = Some(id);
        std::iter::from_fn(move || {
            let here = at?;
            at = (here != MASTER)
                .then(|| self.buses.iter().find(|bus| bus.id == here).map(|bus| bus.send))
                .flatten();
            Some(here)
        })
    }

    /// What the bus `id`'s track is turned to: its fader, kept from -80 to +6, or silence where it
    /// is not heard.
    pub fn volume(&self, id: u64) -> f32 {
        match self.buses.iter().find(|bus| bus.id == id) {
            Some(bus) if self.heard(id) => bus.volume.clamp(LEAST_VOLUME, MOST_VOLUME),
            _ => f32::NEG_INFINITY,
        }
    }

    /// Changes the bus `id`'s volume, in decibels, as a game's code asks, kept from -80 to +6, so
    /// minus infinity silences it; nothing for a bus there is not, or for a volume that is no
    /// number.
    pub fn set_volume(&mut self, id: u64, volume: f32) {
        if let Some(bus) = self.buses.iter_mut().find(|bus| bus.id == id)
            && !volume.is_nan()
        {
            bus.volume = volume.clamp(LEAST_VOLUME, MOST_VOLUME);
        }
    }

    /// Mutes the bus `id`, or lifts its mute, as a game's code asks; nothing for a bus there is
    /// not.
    pub fn set_mute(&mut self, id: u64, mute: bool) {
        if let Some(bus) = self.buses.iter_mut().find(|bus| bus.id == id) {
            bus.mute = mute;
        }
    }

    /// Bypasses the bus `id`'s effects, or lifts it; nothing for a bus there is not.
    pub fn set_bypass(&mut self, id: u64, bypass: bool) {
        if let Some(bus) = self.buses.iter_mut().find(|bus| bus.id == id) {
            bus.bypass = bypass;
        }
    }

    /// The effect `index` of the bus `id`, the first zero, to change as a game's code asks.
    ///
    /// # Errors
    ///
    /// What is not there, for the log: the bus, or an effect there.
    pub fn effect_mut(&mut self, id: u64, index: usize) -> Result<&mut BusEffect, String> {
        let bus = self
            .buses
            .iter_mut()
            .find(|bus| bus.id == id)
            .ok_or_else(|| format!("the mix has no bus {id}"))?;
        let name = bus.name.clone();
        let count = bus.effects.len();
        bus.effects
            .get_mut(index)
            .ok_or_else(|| format!("{name} has {count} effects, and no effect {index}"))
    }
}

/// The loudest sample of each channel through a track since it was last read, as the bits of an
/// `f32`, which for numbers no smaller than zero order as the numbers do.
#[derive(Debug, Default)]
#[cfg(feature = "audio")]
pub struct Peaks([AtomicU32; 2]);

#[cfg(feature = "audio")]
impl Peaks {
    /// The loudest of each channel since this was last asked, from zero; it starts again at
    /// zero.
    pub fn take(&self) -> [f32; 2] {
        [0, 1].map(|channel| f32::from_bits(self.0[channel].swap(0, Ordering::Relaxed)))
    }

    fn hear(&self, left: f32, right: f32) {
        self.0[0].fetch_max(left.to_bits(), Ordering::Relaxed);
        self.0[1].fetch_max(right.to_bits(), Ordering::Relaxed);
    }
}

/// What measures a track: an effect that changes nothing, and keeps the loudest of what passes.
#[cfg(feature = "audio")]
pub struct Meter(pub Arc<Peaks>);

#[cfg(feature = "audio")]
struct Metering(Arc<Peaks>);

#[cfg(feature = "audio")]
impl EffectBuilder for Meter {
    type Handle = ();

    fn build(self) -> (Box<dyn Effect>, Self::Handle) {
        (Box::new(Metering(self.0)), ())
    }
}

#[cfg(feature = "audio")]
impl Effect for Metering {
    fn process(&mut self, input: &mut [Frame], _dt: f64, _info: &Info) {
        let (left, right) = input.iter().fold((0.0_f32, 0.0_f32), |(left, right), frame| {
            (left.max(frame.left.abs()), right.max(frame.right.abs()))
        });
        self.0.hear(left, right);
    }
}

/// A change a game's code asks of a bus as it plays.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum BusChange {
    /// Its fader, in decibels.
    Volume(f32),
    /// Muted, or not.
    Mute(bool),
    /// Its effects bypassed, or not.
    Bypass(bool),
    /// Its effect `index` ticked on or off.
    EffectOn {
        /// Which effect, the first zero.
        index: usize,
        /// On or off.
        on: bool,
    },
    /// A setting of its effect `index`, over `fade` seconds.
    Effect {
        /// Which effect, the first zero.
        index: usize,
        /// Which setting.
        value: EffectValue,
        /// What it becomes, in the setting's own unit.
        amount: f32,
        /// How many seconds it takes to get there.
        fade: f32,
    },
}

/// The mix as it plays: a track of Kira's for each bus, in the layout's order, Master's under the
/// game's track and each other's under the bus it sends to.
#[cfg(feature = "audio")]
pub(crate) struct Mix {
    /// What the project says.
    project: BusLayout,
    /// What plays: the project's, with what the game's code changed.
    live: BusLayout,
    tracks: Vec<BusTrack>,
    /// The buses a sound was asked to play on that are not there, said once each.
    unknown: Vec<u64>,
}

#[cfg(feature = "audio")]
struct BusTrack {
    id: u64,
    track: TrackHandle,
    peaks: Arc<Peaks>,
    /// Its effects' handles, in the order the bus lists them.
    effects: Vec<EffectHandle>,
}

#[cfg(feature = "audio")]
impl Mix {
    /// The mix of `layout`, its tracks made under `game`.
    pub(crate) fn new(game: &mut TrackHandle, layout: BusLayout) -> AbyssResult<Self> {
        let tracks = Self::build(game, &layout)?;
        let mut mix = Self { project: layout.clone(), live: layout, tracks, unknown: Vec::new() };
        mix.turn();
        Ok(mix)
    }

    /// Plays the project's `layout` from now on, what the game changed forgotten: its tracks turned
    /// where it has the buses it had, each sending where it did; new ones made for buses added
    /// after them; and every one made again otherwise, which the caller stops every sound for, Kira
    /// dropping a track's sounds without saying they stopped. Says whether they were made again.
    pub(crate) fn use_layout(
        &mut self,
        game: &mut TrackHandle,
        layout: BusLayout,
    ) -> AbyssResult<bool> {
        let made_again = if layout.same_shape(&self.project) {
            false
        } else if layout.extends(&self.project) {
            for bus in &layout.buses()[self.tracks.len()..] {
                Self::add(game, &mut self.tracks, bus)?;
            }
            false
        } else {
            self.tracks.clear();
            self.tracks = Self::build(game, &layout)?;
            self.unknown.clear();
            true
        };
        self.project = layout.clone();
        self.live = layout;
        self.turn();
        self.tune(Tween::default());
        Ok(made_again)
    }

    /// Forgets what the game's code changed: what play's end does.
    pub(crate) fn reset(&mut self) {
        self.live = self.project.clone();
        self.turn();
        self.tune(Tween::default());
    }

    /// Changes a bus as a game's code asks, until play ends; what cannot be changed is said in the
    /// log.
    pub(crate) fn change(&mut self, bus: u64, change: BusChange) {
        let refused = match change {
            BusChange::Volume(volume) => {
                self.live.set_volume(bus, volume);
                None
            }
            BusChange::Mute(mute) => {
                self.live.set_mute(bus, mute);
                None
            }
            BusChange::Bypass(bypass) => {
                self.live.set_bypass(bus, bypass);
                None
            }
            BusChange::EffectOn { index, on } => {
                self.live.effect_mut(bus, index).map(|effect| effect.on = on).err()
            }
            BusChange::Effect { index, value, amount, fade } => {
                match self.live.effect_mut(bus, index) {
                    Err(why) => Some(why),
                    Ok(effect) if value == EffectValue::Time && effect.kind == EffectKind::Delay => {
                        Some("a delay's time is Kira's as its bus's track is made, and a game's code cannot change it".to_owned())
                    }
                    Ok(effect) => {
                        let kind = effect.kind;
                        (!effect.set(value, amount))
                            .then(|| format!("{} has no {value:?}, or {amount} is no number", kind.name()))
                            .or_else(|| {
                                self.tune_bus(bus, Some(index), over(fade));
                                None
                            })
                    }
                }
            }
        };
        if let Some(why) = refused {
            bevy_log::warn!("The mix did not change: {why}");
        }
        match change {
            BusChange::Volume(_) | BusChange::Mute(_) => self.turn(),
            BusChange::Bypass(_) | BusChange::EffectOn { .. } => {
                self.tune_bus(bus, None, Tween::default())
            }
            BusChange::Effect { .. } => {}
        }
    }

    /// The mix as it plays now.
    pub(crate) fn live(&self) -> &BusLayout {
        &self.live
    }

    /// The track of the bus `id`, or Master's for a bus there is not, which is said once.
    /// Whether a sound on bus `id` follows the game's time scale: the bus, or one it sends to on
    /// its way to the speakers, says so. A bus the mix has not is Master, as a sound on it plays.
    pub(crate) fn follows_time_scale(&self, id: u64) -> bool {
        let buses = &self.live.buses;
        let mut at = buses.iter().position(|bus| bus.id == id).unwrap_or(0);
        // A bus sends only to one before it, so the way is as long as the list at most.
        for _ in 0..buses.len() {
            let bus = &buses[at];
            if bus.follows_time_scale {
                return true;
            }
            if bus.id == MASTER {
                return false;
            }
            at = buses.iter().position(|to| to.id == bus.send).unwrap_or(0);
        }
        false
    }

    pub(crate) fn track(&mut self, id: u64) -> &mut TrackHandle {
        let at = match self.tracks.iter().position(|bus| bus.id == id) {
            Some(at) => at,
            None => {
                if !self.unknown.contains(&id) {
                    self.unknown.push(id);
                    bevy_log::warn!(
                        "A sound asked for bus {id}, which the mix does not have: it plays on Master"
                    );
                }
                0
            }
        };
        &mut self.tracks[at].track
    }

    /// Each bus's loudest sample of each channel since this was last asked, as it leaves its fader,
    /// from zero: what the editor's meters show.
    pub(crate) fn levels(&self) -> Vec<(u64, [f32; 2])> {
        self.tracks
            .iter()
            .map(|bus| {
                // As Kira turns the track: nothing at or below its silence.
                let gain = Decibels(self.live.volume(bus.id)).as_amplitude();
                (bus.id, bus.peaks.take().map(|peak| peak * gain))
            })
            .collect()
    }

    /// Tunes every bus's effects to what its bus says over `tween`.
    fn tune(&mut self, tween: Tween) {
        let ids: Vec<u64> = self.tracks.iter().map(|track| track.id).collect();
        for id in ids {
            self.tune_bus(id, None, tween);
        }
    }

    /// Tunes the bus `id`'s effects to what it says over `tween`: only effect `only`, where that is
    /// given.
    fn tune_bus(&mut self, id: u64, only: Option<usize>, tween: Tween) {
        let (Some(track), Some(bus)) = (
            self.tracks.iter_mut().find(|track| track.id == id),
            self.live.buses.iter().find(|bus| bus.id == id),
        ) else {
            return;
        };
        for (at, (handle, effect)) in track.effects.iter_mut().zip(&bus.effects).enumerate() {
            if only.is_none_or(|only| only == at) {
                handle.tune(effect, bus.bypass || !effect.on, tween);
            }
        }
    }

    /// Turns each track to what its bus says.
    fn turn(&mut self) {
        for bus in &mut self.tracks {
            let volume = self.live.volume(bus.id).max(Decibels::SILENCE.0);
            bus.track.set_volume(Decibels(volume), Tween::default());
        }
    }

    fn build(game: &mut TrackHandle, layout: &BusLayout) -> AbyssResult<Vec<BusTrack>> {
        let mut tracks: Vec<BusTrack> = Vec::with_capacity(layout.buses().len());
        for bus in layout.buses() {
            Self::add(game, &mut tracks, bus)?;
        }
        Ok(tracks)
    }

    /// Makes a bus's track under the track of the bus it sends to, or under the game's for Master.
    fn add(
        game: &mut TrackHandle,
        tracks: &mut Vec<BusTrack>,
        bus: &BusSettings,
    ) -> AbyssResult<()> {
        let peaks = Arc::new(Peaks::default());
        let mut builder = TrackBuilder::new().sub_track_capacity(512).sound_capacity(512);
        let effects = bus.effects.iter().map(|effect| effect.build(&mut builder)).collect();
        let builder = builder.with_effect(Meter(peaks.clone()));
        let parent = if bus.id == MASTER {
            game
        } else {
            let at = tracks.iter().position(|track| track.id == bus.send).unwrap_or(0);
            &mut tracks[at].track
        };
        let track = parent.add_sub_track(builder).map_err(|_| {
            AbyssError::InvalidAudio(format!("Kira had no room for the bus {}", bus.name))
        })?;
        tracks.push(BusTrack { id: bus.id, track, peaks, effects });
        Ok(())
    }
}
