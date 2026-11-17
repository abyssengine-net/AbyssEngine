use super::*;
use crate::audio::effect::{EffectKind, EffectValue};

/// Master, Music and SFX under it, and Footsteps under SFX.
const MIX: &str = r#"{"buses": [
    {"id": 0, "name": "Master"},
    {"id": 1, "name": "Music", "volume": -6, "send": 0},
    {"id": 2, "name": "SFX", "send": 0},
    {"id": 5, "name": "Footsteps", "volume": 3, "send": 2}
]}"#;

fn mix() -> BusLayout {
    BusLayout::parse(MIX).unwrap()
}

fn with(edit: impl FnOnce(&mut Vec<BusSettings>)) -> BusLayout {
    let mut buses = mix().buses().to_vec();
    edit(&mut buses);
    BusLayout::new(buses).unwrap()
}

/// A mix is read in its order, Master first, a bus found by its name; a project that says nothing
/// has Master alone.
#[test]
fn a_mix_is_read_in_its_order() {
    let layout = mix();
    let names: Vec<&str> = layout.buses().iter().map(|bus| bus.name.as_str()).collect();
    assert_eq!(names, ["Master", "Music", "SFX", "Footsteps"]);
    assert_eq!((layout.buses()[1].volume, layout.buses()[3].send), (-6.0, 2));
    assert_eq!(
        (layout.named("SFX"), layout.named("sfx"), layout.named("Voice")),
        (Some(2), None, None)
    );
    assert_eq!((layout.index_of(5), layout.index_of(9)), (Some(3), None));
    assert_eq!(BusLayout::default().buses(), [master()]);
}

/// A bus's effects are read in their order, and its bypass; an effect that is none is refused,
/// saying which bus and which effect.
#[test]
fn a_buses_effects_are_read_in_their_order() {
    let layout = BusLayout::parse(
        r#"{"buses": [{"id": 0, "name": "Master", "bypass": true, "effects": [
            {"kind": "eq", "lowGain": 6}, {"kind": "reverb", "on": false}]}]}"#,
    )
    .unwrap();
    let master = &layout.buses()[0];
    assert!(master.bypass);
    let kinds: Vec<EffectKind> = master.effects.iter().map(|effect| effect.kind).collect();
    assert_eq!(kinds, [EffectKind::Eq, EffectKind::Reverb]);
    assert_eq!(master.effects[0].get(EffectValue::LowGain), Some(6.0));
    assert!(!master.effects[1].on);
    assert!(!mix().buses()[1].bypass && mix().buses()[1].effects.is_empty());

    let refused = BusLayout::parse(
        r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "Music", "effects": [{"kind": "eq"}, {"kind": "chorus"}]}]}"#,
    )
    .unwrap_err()
    .to_string();
    assert!(
        refused.contains("the mix cannot be read: Music's effect 1: chorus is no kind of effect"),
        "{refused}"
    );
}

/// What is no mix is refused, saying why.
#[test]
fn what_is_no_mix_is_refused() {
    let refused = |json: &str| BusLayout::parse(json).unwrap_err().to_string();
    assert!(refused(r#"{"buses": []}"#).contains("first bus is not Master"));
    assert!(
        refused(r#"{"buses": [{"id": 1, "name": "Music"}]}"#).contains("first bus is not Master")
    );
    assert!(
        refused(r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 0, "name": "Music"}]}"#)
            .contains("two buses are 0")
    );
    assert!(
        refused(r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "Master"}]}"#)
            .contains("two buses are called Master")
    );
    assert!(
        refused(r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": " "}]}"#)
            .contains("bus 1 has no name")
    );
    assert!(refused(r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "A", "send": 2}, {"id": 2, "name": "B"}]}"#).contains("A sends to 2, which is no bus before it"));
    assert!(
        refused(r#"{"buses": [{"id": 0, "name": "Master", "color": 3}]}"#)
            .contains("cannot be read")
    );
    assert!(refused("not json").contains("cannot be read"));
    let infinite = BusSettings { volume: f32::INFINITY, ..master() };
    assert!(
        BusLayout::new(vec![infinite]).unwrap_err().to_string().contains("volume is no number")
    );
}

/// A bus is heard unless it is muted, or, while any is soloed, it is neither soloed, on the way
/// from a soloed one to Master, nor sending to a soloed one.
#[test]
fn mute_and_solo_say_what_is_heard() {
    let layout = mix();
    assert!([0, 1, 2, 5].iter().all(|&bus| layout.heard(bus)));
    assert!(!layout.heard(9));

    let muted = with(|buses| buses[1].mute = true);
    assert_eq!([0, 1, 2, 5].map(|bus| muted.heard(bus)), [true, false, true, true]);

    // SFX soloed: Master on its way, Footsteps sending to it, Music silent.
    let soloed = with(|buses| buses[2].solo = true);
    assert_eq!([0, 1, 2, 5].map(|bus| soloed.heard(bus)), [true, false, true, true]);

    // Footsteps soloed: SFX and Master on its way, Music silent.
    let deep = with(|buses| buses[3].solo = true);
    assert_eq!([0, 1, 2, 5].map(|bus| deep.heard(bus)), [true, false, true, true]);
    let both = with(|buses| {
        buses[3].solo = true;
        buses[1].solo = true;
    });
    assert_eq!([0, 1, 2, 5].map(|bus| both.heard(bus)), [true, true, true, true]);

    // A soloed bus muted is silent all the same.
    let silent = with(|buses| {
        buses[2].solo = true;
        buses[2].mute = true;
    });
    assert!(!silent.heard(2));
}

/// A bus is turned to its fader, from −80 to +6, or to silence where it is not heard; a game's code
/// changes its volume and its mute, and nothing of a bus there is not.
#[test]
fn a_bus_is_turned_to_its_fader() {
    let mut layout = with(|buses| buses[3].volume = 12.0);
    assert_eq!([0, 1, 5].map(|bus| layout.volume(bus)), [0.0, -6.0, 6.0]);
    layout.set_volume(1, -200.0);
    assert_eq!(layout.volume(1), LEAST_VOLUME);
    layout.set_volume(1, -3.0);
    layout.set_volume(1, f32::NAN);
    assert_eq!(layout.volume(1), -3.0);
    layout.set_volume(1, f32::INFINITY);
    assert_eq!(layout.volume(1), MOST_VOLUME);
    layout.set_volume(1, f32::NEG_INFINITY);
    assert_eq!((layout.volume(1), layout.buses()[1].volume), (LEAST_VOLUME, LEAST_VOLUME));
    layout.set_mute(2, true);
    assert_eq!(layout.volume(2), f32::NEG_INFINITY);
    layout.set_volume(9, 0.0);
    layout.set_mute(9, true);
    assert_eq!(layout.volume(9), f32::NEG_INFINITY);
}

/// Two mixes are the same shape where each bus is where it was, sending where it did: a name, a
/// volume, a mute or a solo changes nothing of it, and Master's send is never read.
#[test]
fn a_mixs_shape_is_its_buses_and_their_sends() {
    let layout = mix();
    assert!(layout.same_shape(&with(|buses| {
        buses[1].name = "Score".to_owned();
        buses[1].volume = 0.0;
        buses[2].mute = true;
        buses[3].solo = true;
        buses[0].send = 7;
    })));
    assert!(!layout.same_shape(&with(|buses| buses[3].send = 0)));
    assert!(!layout.same_shape(&with(|buses| buses.swap(1, 2))));
    assert!(!layout.same_shape(&with(|buses| {
        buses.pop();
    })));
    assert!(!layout.same_shape(&with(|buses| buses[3].id = 6)));

    // An effect added, taken away or put in another place makes the tracks again; one ticked off,
    // its bus bypassed or a setting changed does not, but for a delay's time.
    let effects = with(|buses| {
        buses[1].effects =
            vec![BusEffect::new(EffectKind::Delay), BusEffect::new(EffectKind::Reverb)];
    });
    assert!(!layout.same_shape(&effects));
    let mut changed = effects.clone();
    changed.buses[1].effects[0].on = false;
    changed.buses[1].bypass = true;
    changed.buses[1].effects[1].set(EffectValue::RoomSize, 0.1);
    changed.buses[1].effects[0].set(EffectValue::Feedback, -30.0);
    assert!(effects.same_shape(&changed));
    changed.buses[1].effects[0].set(EffectValue::Time, 100.0);
    assert!(!effects.same_shape(&changed));
    let mut swapped = effects.clone();
    swapped.buses[1].effects.swap(0, 1);
    assert!(!effects.same_shape(&swapped));
    let mut fewer = effects.clone();
    fewer.buses[1].effects.pop();
    assert!(!effects.same_shape(&fewer));
}

/// A game's code bypasses a bus and finds its effect by its place; one there is not is said why.
#[test]
fn an_effect_is_found_by_its_place() {
    let mut layout = with(|buses| buses[2].effects = vec![BusEffect::new(EffectKind::Compressor)]);
    layout.set_bypass(2, true);
    layout.set_bypass(9, true);
    assert!(layout.buses()[2].bypass);
    layout.effect_mut(2, 0).unwrap().set(EffectValue::Ratio, 8.0);
    assert_eq!(layout.buses()[2].effects[0].get(EffectValue::Ratio), Some(8.0));
    assert_eq!(layout.effect_mut(2, 1).unwrap_err(), "SFX has 1 effects, and no effect 1");
    assert_eq!(layout.effect_mut(9, 0).unwrap_err(), "the mix has no bus 9");
}

/// A mix extends another where it is the other with buses added after them, whatever their names
/// and faders; one the same, shorter, or changed before them does not.
#[test]
fn a_mix_with_buses_added_extends_the_one_before() {
    let layout = mix();
    let voice = BusSettings { id: 7, name: "Voice".to_owned(), send: 1, ..master() };
    let added = with(|buses| {
        buses[1].volume = -20.0;
        buses.push(voice.clone());
    });
    assert!(added.extends(&layout));
    assert!(!layout.extends(&layout));
    assert!(!layout.extends(&added));
    let moved = with(|buses| {
        buses[3].send = 1;
        buses.push(voice.clone());
    });
    assert!(!moved.extends(&layout));
}

/// A share of the whole and decibels turn into each other — a half about −6, one zero — the
/// quietest a fader goes standing for silence either way.
#[test]
fn linear_and_decibels_turn_into_each_other() {
    let near = |a: f32, b: f32| (a - b).abs() < 1e-3;
    assert_eq!(linear_to_decibels(1.0), 0.0);
    assert!(near(linear_to_decibels(0.5), -6.0206));
    assert!(near(linear_to_decibels(2.0), 6.0206));
    assert!(near(linear_to_decibels(0.1), -20.0));
    assert_eq!([0.0, -1.0, f32::NAN, 1e-6].map(linear_to_decibels), [LEAST_VOLUME; 4]);
    assert_eq!(decibels_to_linear(0.0), 1.0);
    assert!(near(decibels_to_linear(-6.0206), 0.5));
    assert!(near(decibels_to_linear(-20.0), 0.1));
    assert_eq!([LEAST_VOLUME, -200.0, f32::NEG_INFINITY].map(decibels_to_linear), [0.0; 3]);
    for linear in [0.001, 0.05, 0.25, 0.5, 0.75, 1.0, 1.5] {
        assert!(near(decibels_to_linear(linear_to_decibels(linear)), linear), "{linear}");
    }
}

/// A meter keeps the loudest of each channel until it is read, and starts again at zero.
#[test]
fn a_meter_keeps_the_loudest_until_read() {
    let peaks = Arc::new(Peaks::default());
    let (mut meter, ()) = Meter(peaks.clone()).build();
    let info = kira::info::MockInfoBuilder::new().build();
    let mut frames = [Frame { left: 0.25, right: -0.5 }, Frame { left: -0.75, right: 0.1 }];
    meter.process(&mut frames, 0.0, &info);
    meter.process(&mut [Frame { left: 0.1, right: 0.2 }], 0.0, &info);
    assert_eq!(peaks.take(), [0.75, 0.5]);
    assert_eq!(peaks.take(), [0.0, 0.0]);
    assert_eq!(frames[1], Frame { left: -0.75, right: 0.1 });
}
