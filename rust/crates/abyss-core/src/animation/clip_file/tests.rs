//! A clip file: read as it says, refused saying why, as long as what is on it reaches, and packed
//! with each frame's image where it is now.

use super::*;
use crate::model::animation::{KeyEase, LengthUnit};

const COIN: &str = "e1f027e90c274848";
const TURN: &str = "11ee6444f37c5ed7";

fn coin() -> FileId {
    FileId([3; 16])
}

/// The file the module's notes show, its frames written out of order.
fn spin() -> String {
    format!(
        r#"{{
  "abyssClip": 2,
  "samples": 12,
  "loop": true,
  "frames": [
    {{ "time": 0.08333, "image": "sprites/coin.png", "guid": "{guid}", "slice": "{TURN}" }},
    {{ "time": 0, "image": "sprites/coin.png", "guid": "{guid}", "slice": "{COIN}" }}
  ],
  "events": [ {{ "time": 0.5, "type": "Footstep", "fields": {{ "Loud": true }} }}, {{ "time": 0.1, "type": "Blink" }} ],
  "curves": [ {{ "field": "Footing.Plant", "smooth": true, "keys": [[0, 0], [0.4, 1]] }} ],
  "markers": [ {{ "time": 0.2, "name": "Up" }}, {{ "time": 0, "name": "Down" }} ]
}}"#,
        guid = coin().text()
    )
}

#[test]
fn a_clip_file_is_read_as_it_says() {
    let file = ClipFile::parse("sprites/spin.anim", &spin()).unwrap();
    assert_eq!(file.samples, 12.0);
    assert!(file.looped);
    assert_eq!(
        file.frames,
        [
            FrameKey {
                time: 0.0,
                image: "sprites/coin.png".into(),
                guid: Some(coin()),
                slice: sheet::parse_id(COIN),
            },
            FrameKey {
                time: 0.08333,
                image: "sprites/coin.png".into(),
                guid: Some(coin()),
                slice: sheet::parse_id(TURN),
            },
        ],
        "in the order of their times"
    );
    assert_eq!(
        file.events.iter().map(|event| event.kind.as_str()).collect::<Vec<_>>(),
        ["Blink", "Footstep"]
    );
    assert_eq!(file.events[1].fields, r#"{"Loud":true}"#);
    assert_eq!(file.curves[0].field, "Footing.Plant");
    assert!(file.curves[0].smooth);
    assert_eq!(
        file.markers.iter().map(|marker| marker.name.as_str()).collect::<Vec<_>>(),
        ["Down", "Up"]
    );

    let clip = file.to_clip("spin");
    assert_eq!(clip.name, "spin");
    assert!(clip.channels.is_empty() && clip.looped);
    assert_eq!((clip.events, clip.curves, clip.markers), (file.events, file.curves, file.markers));
}

#[test]
fn what_a_clip_file_leaves_out_starts_as_a_clip_that_plays_once_at_twelve() {
    let file = ClipFile::parse("empty.anim", r#"{ "abyssClip": 2, "frames": null }"#).unwrap();
    assert_eq!(file, ClipFile::default());
    assert_eq!(file.samples, SAMPLES);
    assert!(!file.looped);
}

/// As long as what is on it reaches: its last frame and a sample, its curves' last keys, its events
/// and its markers, and a sample at least.
#[test]
fn a_clip_is_as_long_as_what_is_on_it_reaches() {
    let sixteen = ClipFile {
        frames: (0..16)
            .map(|at| FrameKey {
                time: at as f32 / 12.0,
                image: "sprites/coin.png".into(),
                guid: None,
                slice: None,
            })
            .collect(),
        ..ClipFile::default()
    };
    assert!((sixteen.duration() - (16.0 / 12.0)).abs() < 1e-5, "{}", sixteen.duration());
    assert!((ClipFile::default().duration() - (1.0 / 12.0)).abs() < 1e-6, "a sample at least");

    let file = ClipFile::parse("sprites/spin.anim", &spin()).unwrap();
    assert_eq!(file.duration(), 0.5, "its last event, past its frames and its curve");
    let mut marked = file.clone();
    marked.markers.push(ClipMarker { time: 0.75, name: "Late".into() });
    assert_eq!(marked.duration(), 0.75, "its last marker");
    let mut keyed = file.clone();
    keyed.curves[0].keys.push(crate::model::animation::CurveKey::at(0.9, 2.0));
    assert_eq!(keyed.duration(), 0.9, "its curve's last key");
    let mut fast = sixteen.clone();
    fast.samples = 24.0;
    assert!((fast.duration() - ((15.0 / 12.0) + (1.0 / 24.0))).abs() < 1e-5, "a sample of its own");
}

#[test]
fn a_clip_file_is_told_by_its_extension_and_a_models_clip_is_not_one() {
    for (path, is) in [
        ("sprites/coin.anim", true),
        ("Sprites/COIN.ANIM", true),
        ("coin.anim", true),
        ("models/fox.glb#Walk", false),
        ("sprites/coin.anim#Spin", false),
        ("models/fox.glb#Idle.anim", false),
        ("sprites/anim", false),
        ("sprites/coin.animation", false),
        ("sprites/coin.controller", false),
    ] {
        assert_eq!(is_clip_file(path), is, "{path}");
    }
}

#[test]
fn what_is_not_a_clip_file_is_refused_saying_why() {
    let cases: &[(&str, &str)] = &[
        ("not json", "is not JSON"),
        ("[]", "is not a JSON object"),
        (r#"{ "abyssController": 3 }"#, "does not say \"abyssClip\""),
        (r#"{ "abyssClip": 3 }"#, "is version 3, and this build reads version 2 alone"),
        (r#"{ "abyssClip": 0 }"#, "is version 0"),
        (r#"{ "abyssClip": 2, "samples": 0 }"#, "samples, 0, that are not 0 to 1000"),
        (r#"{ "abyssClip": 2, "samples": 1001 }"#, "samples, 1001,"),
        (r#"{ "abyssClip": 2, "samples": "fast" }"#, "samples, \"fast\","),
        (r#"{ "abyssClip": 2, "loop": "yes" }"#, "neither true nor false"),
        (r#"{ "abyssClip": 2, "frames": {} }"#, "has frames that are not a list"),
        (r#"{ "abyssClip": 2, "frames": [ { "time": 0 } ] }"#, "is not a time and an image"),
        (
            r#"{ "abyssClip": 2, "frames": [ { "time": -1, "image": "a.png" } ] }"#,
            "is not a time and an image",
        ),
        (
            r#"{ "abyssClip": 2, "frames": [ { "time": 0, "image": " " } ] }"#,
            "is not a time and an image",
        ),
        (r#"{ "abyssClip": 2, "frames": [ 7 ] }"#, "is not a time and an image"),
        (
            r#"{ "abyssClip": 2, "frames": [ { "time": 0, "image": "a.png", "guid": "abc" } ] }"#,
            "image's identity, \"abc\", is not one",
        ),
        (
            r#"{ "abyssClip": 2, "frames": [ { "time": 0, "image": "a.png", "slice": "7" } ] }"#,
            "slice, \"7\", is not sixteen hex digits",
        ),
        (
            r#"{ "abyssClip": 2, "frames": [ { "time": 0, "image": "a.png", "slice": 7 } ] }"#,
            "slice, 7, is not sixteen hex digits",
        ),
        (r#"{ "abyssClip": 2, "events": [ { "time": 0 } ] }"#, "an event that is not"),
        (r#"{ "abyssClip": 2, "events": 3 }"#, "has events that are not a list"),
        (r#"{ "abyssClip": 2, "curves": [ { "field": "Speed" } ] }"#, "a curve that is not"),
        (r#"{ "abyssClip": 2, "markers": [ { "time": 0, "name": "" } ] }"#, "a sync marker"),
    ];
    for &(text, says) in cases {
        let error = ClipFile::parse("sprites/spin.anim", text).expect_err(text).to_string();
        assert!(error.contains("the clip `sprites/spin.anim`"), "{text}: {error}");
        assert!(error.contains(says), "{text}: {error}");
    }
}

#[test]
fn a_frames_image_is_found_by_its_identity_where_it_has_moved() {
    let mut file = ClipFile::parse("sprites/spin.anim", &spin()).unwrap();
    let mut index = AssetIndex::default();
    file.place_images(&index);
    assert_eq!(file.frames[0].image, "sprites/coin.png", "as written where it is unknown");
    index.insert(coin(), "coins/gold.png");
    file.place_images(&index);
    assert!(file.frames.iter().all(|frame| frame.image == "coins/gold.png"));
}

#[test]
fn a_packed_clip_reads_back_as_it_was_with_each_image_where_it_is_now() {
    let mut file = ClipFile::parse("sprites/spin.anim", &spin()).unwrap();
    file.frames.push(FrameKey {
        time: 0.25,
        image: "sprites/whole.png".into(),
        guid: None,
        slice: None,
    });
    file.samples = 24.0;
    let mut index = AssetIndex::default();
    index.insert(coin(), "coins/gold.png");

    let bytes = pack(&file, &index);
    assert_eq!(&bytes[..8], b"ABYCLIP\0");
    let read = read_packed("sprites/spin.anim", &bytes).expect("reads back");

    let mut expected = file.clone();
    for frame in &mut expected.frames {
        frame.guid = None;
    }
    expected.frames[0].image = "coins/gold.png".into();
    expected.frames[1].image = "coins/gold.png".into();
    assert_eq!(read, expected);
    assert_eq!(read.duration(), file.duration());
}

/// A curve says what under its animator it writes on, by the names down to it, and the unit of a
/// length; the animator itself and pixels where it says neither. Packed, both read back; a path with
/// a name missing, or a unit CSS has no name for, is refused.
#[test]
fn a_curve_says_what_it_writes_on_and_the_unit_of_a_length() {
    let menu = r#"{ "abyssClip": 2, "curves": [
        { "path": "Panel/Title", "field": "Node.left", "unit": "%", "keys": [[0, -20], [0.25, 0]] },
        { "path": "", "field": "BackgroundColor.a", "unit": "vmax", "keys": [[0, 0]] },
        { "field": "UiTransform.rotation", "keys": [[0, 0]] }
    ] }"#;
    let file = ClipFile::parse("ui/menu.anim", menu).unwrap();
    let said: Vec<(Vec<String>, &str, LengthUnit)> = file
        .curves
        .iter()
        .map(|curve| (curve.path.clone(), curve.field.as_str(), curve.unit))
        .collect();
    assert_eq!(
        said,
        [
            (vec!["Panel".to_owned(), "Title".to_owned()], "Node.left", LengthUnit::Percent),
            (Vec::new(), "BackgroundColor.a", LengthUnit::VMax),
            (Vec::new(), "UiTransform.rotation", LengthUnit::Px),
        ]
    );
    let read = read_packed("ui/menu.anim", &pack(&file, &AssetIndex::default())).unwrap();
    assert_eq!(read.curves, file.curves, "packed as they were");

    for unit in ["px", "%", "vw", "vh", "vmin", "vmax", "em", "rem"] {
        assert_eq!(LengthUnit::named(unit).map(LengthUnit::name), Some(unit));
    }
    for refused in [
        r#""path": "Panel//Title","#,
        r#""path": "/Panel","#,
        r#""path": 3,"#,
        r#""unit": "pt","#,
        r#""unit": 1,"#,
    ] {
        let text = format!(
            r#"{{ "abyssClip": 2, "curves": [ {{ {refused} "field": "Node.left", "keys": [[0, 0]] }} ] }}"#
        );
        let said = ClipFile::parse("ui/menu.anim", &text).expect_err(refused).to_string();
        assert!(said.contains("a path and a unit"), "{said}");
    }
}

/// A key says how the curve goes on from it — smooth, straight, or held — or nothing, and goes on as
/// its curve does; packed, each reads back as it was. A key naming anything else is refused.
#[test]
fn a_key_says_how_the_curve_goes_on_from_it() {
    let eased = r#"{ "abyssClip": 2, "curves": [ { "field": "Footing.Plant", "smooth": true,
        "keys": [[0, 0, "constant"], [0.5, 1, "linear"], [1, 0], [1.5, 1, "smooth"]] } ] }"#;
    let file = ClipFile::parse("sprites/spin.anim", eased).unwrap();
    let eases: Vec<KeyEase> = file.curves[0].keys.iter().map(|key| key.ease).collect();
    assert_eq!(eases, [KeyEase::Constant, KeyEase::Linear, KeyEase::Curve, KeyEase::Smooth]);
    let read = read_packed("sprites/spin.anim", &pack(&file, &AssetIndex::default())).unwrap();
    assert_eq!(read.curves, file.curves, "packed as they were");
    for ease in KeyEase::ALL {
        assert_eq!(ease.name().and_then(KeyEase::named), ease.name().map(|_| ease));
    }

    for refused in
        [r#"[0, 0, "bouncy"]"#, r#"[0, 0, 1]"#, r#"[0, 0, "linear", 1]"#, r#"[0, 0, "curve"]"#]
    {
        let text = format!(
            r#"{{ "abyssClip": 2, "curves": [ {{ "field": "Footing.Plant", "keys": [{refused}] }} ] }}"#
        );
        let said = ClipFile::parse("sprites/spin.anim", &text).expect_err(refused).to_string();
        assert!(said.contains("how each goes on"), "{said}");
    }
}

#[test]
fn a_damaged_pack_entry_is_refused_saying_why() {
    let file = ClipFile::parse("sprites/spin.anim", &spin()).unwrap();
    let bytes = pack(&file, &AssetIndex::default());
    let says =
        |bytes: &[u8]| read_packed("sprites/spin.anim", bytes).expect_err("refused").to_string();

    let mut magic = bytes.clone();
    magic[0] = b'X';
    assert!(says(&magic).contains("is not a clip's pack entry"), "{}", says(&magic));
    let mut version = bytes.clone();
    version[8] = 9;
    assert!(says(&version).contains("laid out as version 9, not 3"), "{}", says(&version));
    let mut samples = bytes.clone();
    samples[12..16].copy_from_slice(&0f32.to_le_bytes());
    assert!(says(&samples).contains("it has 0 samples a second"), "{}", says(&samples));
    assert!(says(&bytes[..bytes.len() - 3]).contains("ends part way through"));
    let mut longer = bytes.clone();
    longer.push(0);
    assert!(says(&longer).contains("goes on past its last frame"), "{}", says(&longer));
    assert!(says(&magic).contains("`sprites/spin.anim` could not be read as a clip's pack entry"));
}
