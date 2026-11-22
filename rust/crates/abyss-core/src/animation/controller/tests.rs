use super::*;

const HERO: &str = r#"{
  "abyssController": 3,
  "layers": [
    {
      "name": "Base",
      "fade": 0.25,
      "curve": "smooth",
      "fades": [
        { "from": "Jump", "to": "Fall", "seconds": 0.1, "curve": "linear" },
        { "to": "Jump", "seconds": 0.05 }
      ],
      "states": [
        {
          "name": "Fall",
          "when": "!Movement.Grounded && Movement.VerticalSpeed < -2",
          "clip": "models/hero.glb#Fall",
          "model": "6d33cf113bfc4cd183855291b38be3c0"
        },
        { "name": "Jump", "when": "!Movement.Grounded", "clip": "models/hero.glb#Jump", "leaves": "end" },
        { "name": "Idle", "clip": "models/hero.glb#Idle", "speed": 0.8, "leaves": { "after": 0.3 } }
      ]
    }
  ]
}"#;

fn hero_model() -> FileId {
    FileId::parse("6d33cf113bfc4cd183855291b38be3c0").unwrap()
}

/// A hero who walks and runs along its speed, and strafes on a plane.
const MOVER: &str = r#"{
  "abyssController": 3,
  "layers": [
    {
      "states": [
        {
          "name": "Strafe",
          "when": "Movement.Aiming",
          "blend": {
            "along": ["Movement.Strafe", "Movement.Forward"],
            "points": [
              { "clip": "models/hero.glb#Idle", "at": [0, 0] },
              { "clip": "models/hero.glb#Forward", "model": "6d33cf113bfc4cd183855291b38be3c0", "at": [0, 1] },
              { "clip": "models/hero.glb#Left", "at": [-1, 0.5] }
            ]
          }
        },
        {
          "name": "Move",
          "blend": {
            "along": "Movement.Speed",
            "points": [
              { "clip": "models/hero.glb#Walk", "model": "6d33cf113bfc4cd183855291b38be3c0", "at": 1.5 },
              { "clip": "models/hero.glb#Run", "at": 5 },
              { "at": 0 }
            ]
          }
        }
      ]
    }
  ]
}"#;

#[test]
fn a_file_says_its_layers_and_their_states_in_order() {
    let file = ControllerFile::parse("hero.controller", HERO).expect("reads");
    assert_eq!(file.layers.len(), 1);
    let base = &file.layers[0];
    assert_eq!((base.name.as_str(), base.fade, base.curve), ("Base", 0.25, Curve::Smooth));
    assert_eq!(
        base.fades,
        [
            FadeRule {
                from: Some("Jump".into()),
                to: "Fall".into(),
                seconds: 0.1,
                curve: Curve::Linear
            },
            FadeRule { from: None, to: "Jump".into(), seconds: 0.05, curve: Curve::Linear },
        ]
    );
    let names: Vec<_> = base.states.iter().map(|state| state.name.as_str()).collect();
    assert_eq!(names, ["Fall", "Jump", "Idle"]);
    assert_eq!(base.states[0].model, Some(hero_model()));
    assert_eq!(base.states[0].when, "!Movement.Grounded && Movement.VerticalSpeed < -2");
    assert_eq!(base.states[1].leaves, Leaves::End);
    assert_eq!((base.states[2].speed, base.states[2].leaves), (0.8, Leaves::After(0.3)));
}

#[test]
fn what_a_file_leaves_out_starts_as_its_documentation_says() {
    let file = ControllerFile::parse(
        "bare.controller",
        r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "Idle" } ] } ] }"#,
    )
    .expect("reads");
    let layer = &file.layers[0];
    assert_eq!((layer.name.as_str(), layer.fade, layer.curve), ("", DEFAULT_FADE, Curve::Linear));
    assert!(layer.fades.is_empty());
    let idle = &layer.states[0];
    assert_eq!(
        idle,
        &StateFile {
            name: "Idle".into(),
            when: String::new(),
            clip: String::new(),
            model: None,
            blend: None,
            speed: 1.0,
            leaves: Leaves::Condition
        }
    );
    assert!(
        ControllerFile::parse("empty.controller", r#"{ "abyssController": 3 }"#)
            .unwrap()
            .layers
            .is_empty()
    );
}

#[test]
fn a_file_that_is_not_one_is_refused_saying_why() {
    let cases: &[(&str, &str)] = &[
        ("not json", "is not JSON"),
        ("[1, 2]", "is not a JSON object"),
        (r#"{ "abyssMaterial": 2 }"#, "so it is not a controller file"),
        (r#"{ "abyssController": 4 }"#, "is version 4, and this build reads version 3 alone"),
        (r#"{ "abyssController": 0 }"#, "is version 0"),
        (r#"{ "abyssController": 3, "layers": {} }"#, "`layers` that are not a list"),
        (r#"{ "abyssController": 3, "layers": [ 3 ] }"#, "a layer that is not a JSON object"),
        (
            r#"{ "abyssController": 3, "layers": [ { "fade": -1 } ] }"#,
            "whose `fade` is not a time from 0 to 60 seconds",
        ),
        (r#"{ "abyssController": 3, "layers": [ { "fade": 61 } ] }"#, "is not a time"),
        (
            r#"{ "abyssController": 3, "layers": [ { "curve": "bouncy" } ] }"#,
            "curve `bouncy` is neither `linear` nor `smooth`",
        ),
        (r#"{ "abyssController": 3, "layers": [ { "states": [ {} ] } ] }"#, "a state with no name"),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "  " } ] } ] }"#,
            "a state with no name",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "Base", "states": [ { "name": "A" }, { "name": "A" } ] } ] }"#,
            "two states named `A` in the layer `Base`",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "clip": "walk.glb" } ] } ] }"#,
            "is neither a model's clip, `models/x.glb#Walk`, nor a clip file",
        ),
        (
            r##"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "clip": "#Walk" } ] } ] }"##,
            "is neither a model's clip, `models/x.glb#Walk`, nor a clip file",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "model": "abc" } ] } ] }"#,
            "whose model `abc` is not an identity",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "speed": "fast" } ] } ] }"#,
            "speed is not a number",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "leaves": "soon" } ] } ] }"#,
            "whose `leaves` is neither",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "leaves": {} } ] } ] }"#,
            "says neither",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "when": 3 } ] } ] }"#,
            "whose `when` is not text",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "fades": [ { "seconds": 1 } ] } ] }"#,
            "does not say what it fades `to`",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "fades": [ { "to": "A" } ] } ] }"#,
            "does not say how many `seconds`",
        ),
        (
            r##"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "clip": "m.glb#W", "blend": {} } ] } ] }"##,
            "has the state `A` with both a clip and a blend space",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": 3 } ] } ] }"#,
            "whose blend space is not a JSON object",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "along": ["a", "b", "c"] } } ] } ] }"#,
            "is placed `along` neither one field nor two",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "along": [] } } ] } ] }"#,
            "is placed `along` neither one field nor two",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "along": 4 } } ] } ] }"#,
            "is placed `along` neither one field nor two",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "points": {} } } ] } ] }"#,
            "whose blend space's `points` are not a list",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "points": [ 1 ] } } ] } ] }"#,
            "point 1 that is not a JSON object",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "points": [ {}, { "at": [1, 2] } ] } } ] } ] }"#,
            "the state `A`, whose blend space's point 2 not `at` a number no further than",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "along": ["a", "b"], "points": [ { "at": 1 } ] } } ] } ] }"#,
            "point 1 not `at` two numbers, `[x, y]`",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "along": ["a", "b"], "points": [ { "at": [1] } ] } } ] } ] }"#,
            "point 1 not `at` two numbers",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "points": [ { "at": 2e6 } ] } } ] } ] }"#,
            "no further than 1000000 from 0",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": { "points": [ { "clip": "walk" } ] } } ] } ] }"#,
            "point 1, whose clip `walk` is neither a model's clip",
        ),
    ];
    for &(text, says) in cases {
        let error = ControllerFile::parse("hero.controller", text).expect_err(text).to_string();
        assert!(error.contains("the controller `hero.controller`"), "{text}: {error}");
        assert!(error.contains(says), "{text}: {error}");
    }
}

#[test]
fn a_condition_that_is_not_one_does_not_refuse_the_file() {
    let file = ControllerFile::parse(
        "hero.controller",
        r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "when": "Movement.Speed >" } ] } ] }"#,
    )
    .expect("its state never plays instead");
    assert_eq!(file.layers[0].states[0].when, "Movement.Speed >");
}

#[test]
fn a_fade_naming_both_states_wins_over_one_naming_where_it_goes_and_the_layers_own() {
    let file = ControllerFile::parse("hero.controller", HERO).unwrap();
    let base = &file.layers[0];
    assert_eq!(base.fade_into(Some("Jump"), "Fall"), (0.1, Curve::Linear));
    assert_eq!(base.fade_into(Some("Idle"), "Fall"), (0.25, Curve::Smooth), "no rule from Idle");
    assert_eq!(base.fade_into(Some("Idle"), "Jump"), (0.05, Curve::Linear), "from any state");
    assert_eq!(base.fade_into(None, "Jump"), (0.05, Curve::Linear), "from nothing");
    assert_eq!(base.fade_into(None, "Idle"), (0.25, Curve::Smooth));

    let mut both = base.clone();
    both.fades.push(FadeRule {
        from: Some("Idle".into()),
        to: "Jump".into(),
        seconds: 0.4,
        curve: Curve::Smooth,
    });
    assert_eq!(both.fade_into(Some("Idle"), "Jump"), (0.4, Curve::Smooth), "though it comes after");
}

#[test]
fn a_curve_runs_from_nothing_to_all_and_smooth_eases_both_ends() {
    for curve in [Curve::Linear, Curve::Smooth] {
        assert_eq!((curve.at(0.0), curve.at(1.0)), (0.0, 1.0), "{curve}");
        assert_eq!(
            (curve.at(-1.0), curve.at(2.0)),
            (0.0, 1.0),
            "{curve} outside is held at its ends"
        );
        assert!((curve.at(0.5) - 0.5).abs() < 1e-6, "{curve} is half way at half time");
    }
    assert!(Curve::Smooth.at(0.1) < Curve::Linear.at(0.1), "slower at first");
    assert!(Curve::Smooth.at(0.9) > Curve::Linear.at(0.9), "slower at last");
}

#[test]
fn a_clip_is_found_by_its_models_identity_where_the_path_is_old() {
    let file = ControllerFile::parse("hero.controller", HERO).unwrap();
    let fall = &file.layers[0].states[0];
    let jump = &file.layers[0].states[1];

    let mut index = AssetIndex::default();
    assert_eq!(
        fall.clip_in(&index),
        "models/hero.glb#Fall",
        "as written where the identity is unknown"
    );
    index.insert(hero_model(), "characters/hero.glb");
    assert_eq!(fall.clip_in(&index), "characters/hero.glb#Fall", "where the model is now");
    assert_eq!(jump.clip_in(&index), "models/hero.glb#Jump", "a clip with no identity as written");
}

#[test]
fn a_clip_file_is_a_states_clip_found_by_its_identity_where_it_has_moved() {
    let coin = FileId([7; 16]);
    let text = format!(
        r#"{{ "abyssController": 3, "layers": [ {{ "name": "Base", "states": [ {{ "name": "Spin", "clip": "sprites/coin.anim", "model": "{}" }}, {{ "name": "Rest", "clip": "sprites/rest.anim" }} ] }} ] }}"#,
        coin.text()
    );
    let file = ControllerFile::parse("coin.controller", &text).unwrap();
    let (spin, rest) = (&file.layers[0].states[0], &file.layers[0].states[1]);

    let mut index = AssetIndex::default();
    assert_eq!(spin.clip_in(&index), "sprites/coin.anim", "as written where it is unknown");
    index.insert(coin, "coins/spin.anim");
    assert_eq!(spin.clip_in(&index), "coins/spin.anim", "where the file is now");
    assert_eq!(rest.clip_in(&index), "sprites/rest.anim", "with no identity, as written");

    // An identity that is no clip file's now leaves the path as written.
    let mut model = AssetIndex::default();
    model.insert(coin, "models/coin.glb");
    assert_eq!(spin.clip_in(&model), "sprites/coin.anim");

    // And packed where it is now.
    let read = read_packed("coin.controller", &pack(&file, &index)).unwrap();
    assert_eq!(read.layers[0].states[0].clip, "coins/spin.anim");
    assert_eq!(read.layers[0].states[1].clip, "sprites/rest.anim");
}

#[test]
fn a_packed_controller_reads_back_as_it_was_with_each_clip_where_its_model_is() {
    let file = ControllerFile::parse("hero.controller", HERO).unwrap();
    let mut index = AssetIndex::default();
    index.insert(hero_model(), "characters/hero.glb");

    let bytes = pack(&file, &index);
    assert_eq!(&bytes[..8], b"ABYCTL\0\0");
    let read = read_packed("hero.controller", &bytes).expect("reads back");

    let mut expected = file.clone();
    for state in &mut expected.layers[0].states {
        state.clip = state.clip_in(&index);
        state.model = None;
    }
    assert_eq!(read, expected);
    assert_eq!(read.layers[0].states[0].clip, "characters/hero.glb#Fall");
}

#[test]
fn a_damaged_pack_entry_is_refused_saying_why() {
    let file = ControllerFile::parse("hero.controller", HERO).unwrap();
    let bytes = pack(&file, &AssetIndex::default());

    let says =
        |bytes: &[u8]| read_packed("hero.controller", bytes).expect_err("refused").to_string();
    assert!(says(b"ABYMAT\0\0\x01\0\0\0").contains("is not a packed controller"));
    let mut newer = bytes.clone();
    newer[8] = 4;
    assert!(says(&newer).contains("is version 4, and this build reads 3"));
    for cut in [0, 4, 12, 20, bytes.len() - 1] {
        assert!(says(&bytes[..cut]).contains("is cut short"), "cut at {cut}");
    }
    let mut longer = bytes.clone();
    longer.push(0);
    assert!(says(&longer).contains("bytes left over"));
    let mut huge = bytes.clone();
    huge[12..16].copy_from_slice(&u32::MAX.to_le_bytes());
    assert!(says(&huge).contains("more than a controller may"));
}

#[test]
fn a_controller_is_known_by_its_extension() {
    assert!(is_controller_file("animators/hero.controller"));
    assert!(is_controller_file("HERO.CONTROLLER"));
    assert!(!is_controller_file("hero.controller.mat"));
    assert!(!is_controller_file("controller"));
}

/// A blend space on a line or a plane: its fields and its points, each its clip and its place.
#[test]
fn a_state_plays_a_blend_space_along_one_field_or_two() {
    let file = ControllerFile::parse("hero.controller", MOVER).expect("reads");
    let [strafe, moves] = &file.layers[0].states[..] else { panic!("two states") };
    assert!(strafe.clip.is_empty() && moves.clip.is_empty());

    let plane = strafe.blend.as_ref().expect("a blend space");
    assert!(plane.on_plane());
    assert_eq!(plane.along, ["Movement.Strafe", "Movement.Forward"]);
    let places: Vec<[f32; 2]> = plane.points.iter().map(|point| point.at).collect();
    assert_eq!(places, [[0.0, 0.0], [0.0, 1.0], [-1.0, 0.5]]);
    assert_eq!(plane.points[1].model, Some(hero_model()));

    let line = moves.blend.as_ref().expect("a blend space");
    assert!(!line.on_plane());
    assert_eq!(line.along, ["Movement.Speed"]);
    assert_eq!(
        line.points,
        [
            BlendPoint {
                clip: "models/hero.glb#Walk".into(),
                model: Some(hero_model()),
                at: [1.5, 0.0]
            },
            BlendPoint { clip: "models/hero.glb#Run".into(), model: None, at: [5.0, 0.0] },
            BlendPoint { clip: String::new(), model: None, at: [0.0, 0.0] },
        ]
    );

    let unplaced = ControllerFile::parse(
        "hero.controller",
        r#"{ "abyssController": 3, "layers": [ { "states": [ { "name": "A", "blend": {} } ] } ] }"#,
    )
    .expect("a blend space not placed yet reads");
    let blend = unplaced.layers[0].states[0].blend.as_ref().unwrap();
    assert_eq!((blend.along.as_slice(), blend.points.len()), (&[String::new()][..], 0));

    let many = vec![r#"{ "at": 1 }"#; 65].join(", ");
    let crowded = format!(
        r#"{{ "abyssController": 3, "layers": [ {{ "states": [ {{ "name": "A", "blend": {{ "points": [ {many} ] }} }} ] }} ] }}"#
    );
    let refused = ControllerFile::parse("hero.controller", &crowded).expect_err("too many");
    assert!(
        refused.to_string().contains("has 65 points, and one has no more than 64"),
        "{refused}"
    );
}

/// Its points' clips are found by their models' identities too, and packed where the models are.
#[test]
fn a_blend_spaces_clips_are_placed_and_packed_where_their_models_are() {
    let file = ControllerFile::parse("hero.controller", MOVER).unwrap();
    let mut index = AssetIndex::default();
    index.insert(hero_model(), "characters/hero.glb");

    let mut placed = file.layers[0].states[1].clone();
    placed.place_clips(&index);
    let clips: Vec<&str> =
        placed.blend.as_ref().unwrap().points.iter().map(|point| point.clip.as_str()).collect();
    assert_eq!(clips, ["characters/hero.glb#Walk", "models/hero.glb#Run", ""]);

    let read = read_packed("hero.controller", &pack(&file, &index)).expect("reads back");
    let mut expected = file.clone();
    for state in &mut expected.layers[0].states {
        state.place_clips(&index);
        for point in state.blend.iter_mut().flat_map(|blend| &mut blend.points) {
            point.model = None;
        }
    }
    assert_eq!(read, expected);
    assert_eq!(
        read.layers[0].states[0].blend.as_ref().unwrap().points[1].clip,
        "characters/hero.glb#Forward"
    );

    let says =
        |bytes: &[u8]| read_packed("hero.controller", bytes).expect_err("refused").to_string();
    let bytes = pack(&file, &index);
    // The first state's blend space says how many fields it is along just after its leaving: the
    // header, the layer's empty name, fade, curve, weight, blending, no mask and no fades, then the
    // count of states, and the state's name, condition, empty clip, speed and leaving.
    let fields = 8 + 4 + 4 + 4 + 4 + 1 + (4 + 1 + 1) + 4 + 4 + (4 + 6) + (4 + 15) + 4 + 4 + 1 + 4;
    assert_eq!(bytes[fields], 2, "two fields");
    let mut three = bytes.clone();
    three[fields] = 3;
    assert!(says(&three).contains("placed along 3 fields"));
}

/// A file of an earlier version is refused, saying which this build reads.
#[test]
fn a_file_of_an_earlier_version_is_refused() {
    let older = HERO.replacen("\"abyssController\": 3", "\"abyssController\": 2", 1);
    let error = ControllerFile::parse("hero.controller", &older).unwrap_err().to_string();
    assert!(error.contains("is version 2, and this build reads version 3 alone"), "{error}");
}

/// A hero whose upper body aims over its legs, masked to the bones above its waist, and a layer
/// that adds a flinch.
const LAYERED: &str = r#"{
  "abyssController": 3,
  "layers": [
    { "name": "Base", "states": [ { "name": "Idle", "clip": "models/hero.glb#Idle" } ] },
    {
      "name": "Upper Body",
      "weight": 0.75,
      "mask": {
        "from": "models/hero.glb",
        "model": "6d33cf113bfc4cd183855291b38be3c0",
        "bones": ["Spine1", "Neck", "Head"]
      },
      "states": [ { "name": "Aim", "clip": "models/hero.glb#Aim" } ]
    },
    { "name": "Hit", "blending": "additive", "weight": 0.5, "states": [] }
  ]
}"#;

/// Each layer's weight, blending and mask, and what one leaves out: a weight of 1, overriding
/// every bone.
#[test]
fn a_layer_says_its_weight_blending_and_mask() {
    let file = ControllerFile::parse("hero.controller", LAYERED).expect("reads");
    let [base, upper, hit] = &file.layers[..] else { panic!("three layers") };
    assert_eq!((base.weight, base.blending, base.mask.is_none()), (1.0, Blending::Override, true));
    assert_eq!((upper.weight, upper.blending), (0.75, Blending::Override));
    assert_eq!(
        upper.mask,
        Some(MaskFile {
            from: "models/hero.glb".into(),
            model: Some(hero_model()),
            bones: vec!["Spine1".into(), "Neck".into(), "Head".into()],
        })
    );
    assert_eq!((hit.weight, hit.blending, hit.mask.is_none()), (0.5, Blending::Additive, true));

    let refusals: &[(&str, &str)] = &[
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "A", "weight": 1.5 } ] }"#,
            "the layer `A`, whose weight is not from 0 to 1",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "A", "weight": "much" } ] }"#,
            "whose weight is not from 0 to 1",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "A", "blending": "multiply" } ] }"#,
            "whose blending `multiply` is neither `override` nor `additive`",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "A", "mask": 3 } ] }"#,
            "the layer `A`, whose mask is not a JSON object",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "A", "mask": { "bones": [1] } } ] }"#,
            "whose mask has `bones` that are not names",
        ),
        (
            r#"{ "abyssController": 3, "layers": [ { "name": "A", "mask": { "model": "abc" } } ] }"#,
            "whose mask names a model `abc` that is not an identity",
        ),
    ];
    for &(text, says) in refusals {
        let error = ControllerFile::parse("hero.controller", text).expect_err(text).to_string();
        assert!(error.contains(says), "{text}: {error}");
    }
    let many = vec![r#""Bone""#; MOST_BONES + 1].join(", ");
    let crowded = format!(
        r#"{{ "abyssController": 3, "layers": [ {{ "name": "A", "mask": {{ "bones": [ {many} ] }} }} ] }}"#
    );
    let error =
        ControllerFile::parse("hero.controller", &crowded).expect_err("too many").to_string();
    assert!(error.contains("names 4097 bones, and one names no more than 4096"), "{error}");
}

/// Packed, each layer keeps its weight, blending and mask's bones; the mask's model, which only the
/// editor reads, is left out.
#[test]
fn a_packed_layer_keeps_its_weight_blending_and_bones() {
    let file = ControllerFile::parse("hero.controller", LAYERED).unwrap();
    let read = read_packed("hero.controller", &pack(&file, &AssetIndex::default())).unwrap();
    let mut expected = file.clone();
    for layer in &mut expected.layers {
        if let Some(mask) = &mut layer.mask {
            mask.from.clear();
            mask.model = None;
        }
        for state in &mut layer.states {
            state.model = None;
        }
    }
    assert_eq!(read, expected);
}
