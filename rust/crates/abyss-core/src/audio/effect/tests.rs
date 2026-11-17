use super::*;

fn object(json: &str) -> serde_json::Map<String, serde_json::Value> {
    match serde_json::from_str(json).expect("JSON") {
        serde_json::Value::Object(object) => object,
        _ => panic!("not an object"),
    }
}

/// Every kind has its settings, each starting inside its range, a mix where its kind has one; and a
/// kind and a setting are found by their keys and numbers.
#[test]
fn every_kind_has_its_settings() {
    let names: Vec<&str> = EFFECT_KINDS.iter().map(|kind| kind.name()).collect();
    assert_eq!(
        names,
        ["Reverb", "Low Pass", "High Pass", "EQ", "Delay", "Compressor", "Distortion"]
    );
    for kind in EFFECT_KINDS {
        assert_eq!(EffectKind::from_key(kind.key()), Some(kind));
        assert!(!kind.fields().is_empty());
        for field in kind.fields() {
            assert!(
                field.least <= field.start && field.start <= field.most,
                "{} {}",
                kind.name(),
                field.name
            );
            assert_eq!(EffectValue::from_number(field.value as u32), Some(field.value));
            assert_eq!(field.choices.len(), field.choice_keys.len());
        }
        assert_eq!(kind.index_of(EffectValue::Mix).is_some(), kind != EffectKind::Eq);
    }
    assert_eq!(EffectKind::from_key("chorus"), None);
    assert_eq!(EffectValue::from_number(22), None);
    let keys: Vec<&str> = EffectKind::Eq.fields().iter().map(|field| field.key).collect();
    assert_eq!(
        keys,
        [
            "lowGain",
            "lowFrequency",
            "midGain",
            "midFrequency",
            "midWidth",
            "highGain",
            "highFrequency"
        ]
    );
    assert_eq!(BusEffect::new(EffectKind::Compressor).get(EffectValue::Threshold), Some(-20.0));
    assert_eq!(BusEffect::new(EffectKind::Compressor).get(EffectValue::Ratio), Some(4.0));
}

/// A setting is kept to its range, a choice to a whole one; a setting its kind has not, or no
/// number, changes nothing.
#[test]
fn a_setting_is_kept_to_its_range() {
    let mut effect = BusEffect::new(EffectKind::LowPass);
    assert!(effect.set(EffectValue::Cutoff, 400.0));
    assert_eq!(effect.get(EffectValue::Cutoff), Some(400.0));
    assert!(effect.set(EffectValue::Cutoff, 1e9));
    assert_eq!(effect.get(EffectValue::Cutoff), Some(20_000.0));
    assert!(effect.set(EffectValue::Cutoff, f32::NEG_INFINITY));
    assert_eq!(effect.get(EffectValue::Cutoff), Some(20.0));
    assert!(!effect.set(EffectValue::Cutoff, f32::NAN));
    assert_eq!(effect.get(EffectValue::Cutoff), Some(20.0));
    assert!(!effect.set(EffectValue::RoomSize, 0.5));
    assert_eq!(effect.get(EffectValue::RoomSize), None);

    let mut clipped = BusEffect::new(EffectKind::Distortion);
    assert!(clipped.set(EffectValue::Clip, 0.7));
    assert_eq!(clipped.get(EffectValue::Clip), Some(1.0));
    assert_eq!(clipped.values().len(), 3);
}

/// An effect is read from the mix's file by its keys, what it leaves out where it starts; what is
/// no effect is refused, saying why.
#[test]
fn an_effect_is_read_from_the_file() {
    let effect = BusEffect::from_json(&object(
        r#"{"kind": "distortion", "on": false, "clip": "soft", "drive": 100}"#,
    ))
    .unwrap();
    assert_eq!(effect.kind, EffectKind::Distortion);
    assert!(!effect.on);
    assert_eq!(effect.values(), [1.0, 48.0, 1.0]);
    assert!(BusEffect::from_json(&object(r#"{"kind": "eq"}"#)).unwrap().on);

    let refused = |json: &str| BusEffect::from_json(&object(json)).unwrap_err();
    assert_eq!(refused(r#"{"cutoff": 3}"#), "an effect says no kind");
    assert_eq!(refused(r#"{"kind": 3}"#), "an effect says no kind");
    assert_eq!(refused(r#"{"kind": "chorus"}"#), "chorus is no kind of effect");
    assert_eq!(refused(r#"{"kind": "reverb", "cutoff": 3}"#), "Reverb has no cutoff");
    assert_eq!(refused(r#"{"kind": "reverb", "mix": "all"}"#), "Reverb's mix is not one it can be");
    assert_eq!(refused(r#"{"kind": "reverb", "mix": 1e300}"#), "Reverb's mix is not one it can be");
    assert_eq!(
        refused(r#"{"kind": "distortion", "clip": "gentle"}"#),
        "Distortion's clip is not one it can be"
    );
    assert_eq!(refused(r#"{"kind": "delay", "on": 1}"#), "Delay's on is no tick");
}

/// Two effects make the same track where they are of one kind, and a delay of one time; any other
/// setting can change as it plays.
#[test]
fn an_effects_shape_is_its_kind_and_a_delays_time() {
    let mut delay = BusEffect::new(EffectKind::Delay);
    let mut other = delay.clone();
    other.set(EffectValue::Feedback, -20.0);
    other.on = false;
    assert!(delay.same_shape(&other));
    other.set(EffectValue::Time, 250.0);
    assert!(!delay.same_shape(&other));
    delay.set(EffectValue::Time, 250.0);
    assert!(delay.same_shape(&other));
    assert!(!delay.same_shape(&BusEffect::new(EffectKind::Reverb)));

    let mut reverb = BusEffect::new(EffectKind::Reverb);
    let room = reverb.clone();
    reverb.set(EffectValue::RoomSize, 0.2);
    assert!(reverb.same_shape(&room));
}

/// The table the editor reads holds every kind and every setting, its range and where it starts,
/// and a choice's names and keys.
#[test]
fn the_table_is_written_for_the_editor() {
    let table: serde_json::Value = serde_json::from_str(&table_json()).unwrap();
    let kinds = table.as_array().unwrap();
    assert_eq!(kinds.len(), 7);
    assert_eq!(kinds[3]["key"], "eq");
    assert_eq!(kinds[3]["kind"], 3);
    assert_eq!(kinds[3]["fields"].as_array().unwrap().len(), 7);
    let cutoff = &kinds[1]["fields"][0];
    assert_eq!(
        (
            cutoff["value"].clone(),
            cutoff["key"].clone(),
            cutoff["least"].clone(),
            cutoff["most"].clone()
        ),
        (4.into(), "cutoff".into(), 20.0.into(), 20_000.0.into())
    );
    assert_eq!(
        (cutoff["start"].clone(), cutoff["unit"].clone(), cutoff["log"].clone()),
        (1000.0.into(), "Hz".into(), true.into())
    );
    let clip = &kinds[6]["fields"][0];
    assert_eq!(clip["choices"], serde_json::json!(["Hard Clip", "Soft Clip"]));
    assert_eq!(clip["choiceKeys"], serde_json::json!(["hard", "soft"]));
}
