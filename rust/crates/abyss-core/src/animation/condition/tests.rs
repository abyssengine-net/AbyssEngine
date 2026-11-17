use super::*;

/// The fields of a hero, as a world would say their kinds.
fn hero(name: &str) -> Result<Kind, String> {
    match name {
        "Movement.Speed" | "Movement.VerticalSpeed" | "Transform.translation.y" => Ok(Kind::Number),
        "Movement.Grounded" | "Weapon.Aiming" => Ok(Kind::Bool),
        other => Err(format!("No field {other}")),
    }
}

/// Runs `text` with the hero's fields at `values`, by name; a field not named cannot be read.
fn holds(text: &str, values: &[(&str, f64)]) -> bool {
    let condition = parse(text).expect("parses");
    condition.check(&mut hero).expect("checks");
    let program = condition.compile().expect("compiles");
    let fields = program.fields().to_vec();
    program.holds(&mut |slot| {
        values.iter().find(|(name, _)| *name == fields[slot]).map(|&(_, value)| value)
    })
}

fn mistake(text: &str) -> Mistake {
    match parse(text) {
        Err(mistake) => mistake,
        Ok(condition) => condition.check(&mut hero).expect_err("a mistake"),
    }
}

#[test]
fn an_empty_condition_always_holds() {
    for text in ["", "   ", "\t\n"] {
        let condition = parse(text).expect("parses");
        assert!(condition.always());
        assert_eq!(condition.check(&mut hero), Ok(()));
        let program = condition.compile().expect("compiles");
        assert!(program.always());
        assert!(program.holds(&mut |_| None), "reads nothing, so nothing can be missing");
    }
}

#[test]
fn a_comparison_reads_its_field() {
    assert!(holds("Movement.Speed > 0.1", &[("Movement.Speed", 1.2)]));
    assert!(!holds("Movement.Speed > 0.1", &[("Movement.Speed", 0.1)]));
    assert!(holds("Movement.Speed >= 0.1", &[("Movement.Speed", 0.1)]));
    assert!(holds("Movement.Speed < 2", &[("Movement.Speed", 1.0)]));
    assert!(!holds("Movement.Speed < 2", &[("Movement.Speed", 2.0)]), "not at the boundary");
    assert!(!holds("Movement.Speed <= 1", &[("Movement.Speed", 1.5)]));
    assert!(holds("Movement.Speed == 3", &[("Movement.Speed", 3.0)]));
    assert!(holds("Movement.Speed != 3", &[("Movement.Speed", 2.0)]));
    assert!(holds("0.5 < Movement.Speed", &[("Movement.Speed", 1.0)]), "a number can come first");
}

#[test]
fn numbers_are_written_as_people_write_them() {
    assert!(holds("Movement.Speed > .5", &[("Movement.Speed", 0.6)]));
    assert!(holds("Movement.Speed > 5.", &[("Movement.Speed", 6.0)]));
    assert!(holds("Movement.VerticalSpeed < -2", &[("Movement.VerticalSpeed", -3.0)]));
    assert!(!holds("Movement.VerticalSpeed < -2", &[("Movement.VerticalSpeed", -1.0)]));
    assert!(
        holds("-Movement.VerticalSpeed > 2", &[("Movement.VerticalSpeed", -3.0)]),
        "a field made negative"
    );
}

#[test]
fn a_field_true_or_false_is_a_condition_of_its_own() {
    assert!(holds("Movement.Grounded", &[("Movement.Grounded", 1.0)]));
    assert!(!holds("Movement.Grounded", &[("Movement.Grounded", 0.0)]));
    assert!(holds("!Movement.Grounded", &[("Movement.Grounded", 0.0)]));
    assert!(holds("Movement.Grounded == true", &[("Movement.Grounded", 1.0)]));
    assert!(holds(
        "Movement.Grounded != Weapon.Aiming",
        &[("Movement.Grounded", 1.0), ("Weapon.Aiming", 0.0)]
    ));
    assert!(holds("true", &[]) && !holds("false", &[]));
}

#[test]
fn and_or_and_brackets_join_conditions_as_csharp_does() {
    let falling = "!Movement.Grounded && Movement.VerticalSpeed < -2";
    assert!(holds(falling, &[("Movement.Grounded", 0.0), ("Movement.VerticalSpeed", -5.0)]));
    assert!(!holds(falling, &[("Movement.Grounded", 1.0), ("Movement.VerticalSpeed", -5.0)]));
    assert!(!holds(falling, &[("Movement.Grounded", 0.0), ("Movement.VerticalSpeed", 0.0)]));

    // && before ||: true || (false && false).
    assert!(holds(
        "Weapon.Aiming || Movement.Grounded && false",
        &[("Weapon.Aiming", 1.0), ("Movement.Grounded", 0.0)]
    ));
    // Brackets first: (true || false) && false.
    assert!(!holds(
        "(Weapon.Aiming || Movement.Grounded) && false",
        &[("Weapon.Aiming", 1.0), ("Movement.Grounded", 0.0)]
    ));
    // ! binds tighter than ==: (!false) == true.
    assert!(holds("!Movement.Grounded == true", &[("Movement.Grounded", 0.0)]));
    // Comparisons of order before == and !=: (1 < 2) == true.
    assert!(holds("Movement.Speed < 2 == true", &[("Movement.Speed", 1.0)]));
    assert!(holds("((((Movement.Speed > 1))))", &[("Movement.Speed", 2.0)]));
}

#[test]
fn a_field_inside_a_struct_goes_on_with_more_names() {
    assert!(holds("Transform.translation.y < 0", &[("Transform.translation.y", -1.0)]));
}

#[test]
fn a_field_that_cannot_be_read_makes_the_whole_condition_false() {
    assert!(!holds("Movement.Speed > 0.1 || true", &[]), "even beside something always true");
    assert!(!holds("!Movement.Grounded", &[]));
}

#[test]
fn each_field_is_read_once_however_often_it_is_named() {
    let condition = parse("Movement.Speed > 1 && Movement.Speed < 5 || Weapon.Aiming").unwrap();
    assert_eq!(condition.fields(), ["Movement.Speed", "Weapon.Aiming"]);
    let program = condition.compile().unwrap();
    assert_eq!(program.fields(), ["Movement.Speed", "Weapon.Aiming"]);
    let mut reads = Vec::new();
    assert!(program.holds(&mut |slot| {
        reads.push(slot);
        Some(if slot == 0 { 2.0 } else { 0.0 })
    }));
    assert_eq!(reads, [0, 0, 1], "read by number, as often as the steps say");
}

#[test]
fn a_mistake_says_what_and_where() {
    let cases: &[(&str, usize, &str)] = &[
        ("Movement.Speed > ", 17, "Something to compare is missing at the end"),
        ("Movement.Speed & 1", 15, "& alone"),
        ("Movement.Speed = 1", 15, "= alone"),
        ("Movement.Speed | 1", 15, "| alone"),
        ("Movement.Speed > 1.2.3", 17, "1.2.3 is not a number"),
        ("Movement.Speed > 1 Weapon.Aiming", 19, "Weapon.Aiming is left over"),
        ("(Movement.Speed > 1", 0, "never closed"),
        ("Movement.Speed > 1)", 18, ") is left over"),
        ("Speed > 1", 0, "Speed is not a field"),
        ("Movement. > 1", 0, "a name follows each dot"),
        ("Movement..Speed > 1", 0, "a name follows each dot"),
        ("Movement.Speed > 1 @", 19, "cannot have @"),
        ("Movement.Speed > 1 é", 19, "cannot have é"),
        ("&& Movement.Grounded", 0, "&& cannot start a value"),
    ];
    for &(text, at, says) in cases {
        let mistake = parse(text).expect_err(text);
        assert_eq!(mistake.at, at, "{text}: {}", mistake.message);
        assert!(mistake.message.contains(says), "{text}: {}", mistake.message);
    }
}

#[test]
fn a_value_of_the_wrong_kind_is_a_mistake() {
    let cases: &[(&str, usize, &str)] = &[
        ("Movement.Speed", 0, "this is a number"),
        ("Movement.Speed && Movement.Grounded", 0, "&& takes true or false, and this is a number"),
        ("Movement.Grounded || 1", 21, "|| takes true or false, and this is a number"),
        ("!Movement.Speed", 1, "! takes true or false"),
        ("-Movement.Grounded > 1", 1, "- takes a number"),
        ("Movement.Grounded < 1", 0, "< takes a number, and this is true or false"),
        (
            "Movement.Speed == true",
            0,
            "== compares two of a kind, and this is a number against true or false",
        ),
        ("Movement.Sped > 1", 0, "No field Movement.Sped"),
    ];
    for &(text, at, says) in cases {
        let found = mistake(text);
        assert_eq!(found.at, at, "{text}: {}", found.message);
        assert!(found.message.contains(says), "{text}: {}", found.message);
    }
}

#[test]
fn too_deep_or_too_many_fields_is_said_not_crashed_on() {
    let deep = format!("{}Movement.Grounded{}", "(".repeat(200), ")".repeat(200));
    assert!(mistake(&deep).message.contains("no more than 64 deep"));
    let nots = format!("{}Movement.Grounded", "!".repeat(200));
    assert!(mistake(&nots).message.contains("no more than 64 deep"));

    let many = (0..300).map(|n| format!("A.F{n} > 0")).collect::<Vec<_>>().join(" || ");
    let condition = parse(&many).expect("parses");
    assert!(condition.compile().expect_err("too many").message.contains("no more than 256 fields"));
}

#[test]
fn the_deepest_condition_allowed_still_runs() {
    // Each bracket leaves a value waiting at every level of precedence before the next opens.
    let mut text = String::from("Movement.Grounded");
    for _ in 0..63 {
        text = format!(
            "Movement.Grounded || Movement.Grounded && Movement.Speed == Movement.Speed < ({text} == true)"
        );
    }
    let condition = parse(&text).expect("parses at 63 deep");
    let program = condition.compile().expect("compiles");
    let fields = program.fields().to_vec();
    let values = |slot: usize| Some(if fields[slot] == "Movement.Grounded" { 1.0 } else { 2.0 });
    assert!(program.holds(&mut |slot| values(slot)));
}
