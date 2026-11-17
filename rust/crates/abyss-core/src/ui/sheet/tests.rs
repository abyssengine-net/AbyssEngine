//! A stylesheet's text read into its rules, and edited as a person would write it.

use super::{Edit, RuleKind, edit, outline, parts_of, selector_problem};

/// The sample's sheet, much as a person writes one: a comment at the top, comments over rules, a
/// shorthand, a nested rule, a group, and an import.
const SHEET: &str = "@import \"theme.css\";

/* The look of the menu. */

.panel {
    padding: 24px;
    background-color: #10131bcc;
}

/* Lifts a little under the pointer. */
.button:hover {
    background-color: #ffd56e;
    margin: 4px 8px;
    border: 3px solid #f3efe6 !important;

    & .label {
        color: #1b1f2b;
    }
}

@media (max-width: 800px) {
    .panel {
        padding: 12px;
    }
}
";

/// What a shorthand says: the fixed-side ones as they are, and `border` some of its parts.
fn covers(name: &str) -> Option<Vec<String>> {
    let sides =
        super::sides_of(name).map(|sides| sides.iter().map(|&side| side.to_owned()).collect());
    sides.or_else(|| {
        (name == "border").then(|| {
            ["border-top-width", "border-left-color", "border-top-color"]
                .iter()
                .map(|&side| side.to_owned())
                .collect()
        })
    })
}

fn edited(text: &str, what: Edit) -> String {
    edit(text, &what, &covers).unwrap()
}

fn set(rule: usize, css: &str, value: &str) -> Edit {
    Edit::Set { rule, css: css.to_owned(), value: value.to_owned() }
}

fn unset(rule: usize, css: &str) -> Edit {
    Edit::Unset { rule, css: css.to_owned() }
}

/// A sheet is read into its rules in the order they are written — an import, each rule, the rule
/// nested in one a step in, a group and the rule in it a step in — each with its selector, its line,
/// its declarations and where each is written, and its comment as its start.
#[test]
fn a_sheet_is_read_into_its_rules_where_each_is_written() {
    let rules = outline(SHEET);
    let listed: Vec<(&str, RuleKind, u32, u32)> = rules
        .iter()
        .map(|rule| (rule.selector.as_str(), rule.kind, rule.depth, rule.line))
        .collect();
    assert_eq!(
        listed,
        [
            ("@import \"theme.css\"", RuleKind::Other, 0, 1),
            (".panel", RuleKind::Rule, 0, 5),
            (".button:hover", RuleKind::Rule, 0, 11),
            ("& .label", RuleKind::Rule, 1, 16),
            ("@media (max-width: 800px)", RuleKind::Group, 0, 21),
            (".panel", RuleKind::Rule, 1, 22),
        ]
    );
    assert!(rules.iter().all(|rule| rule.valid));

    let hover = &rules[2];
    assert_eq!(
        &SHEET[hover.start..hover.selector_start],
        "/* Lifts a little under the pointer. */\n"
    );
    assert_eq!(&SHEET[hover.selector_start..hover.selector_end], ".button:hover");
    assert!(SHEET[hover.start..hover.end].ends_with("}\n}"), "its nested rule inside it");
    let names: Vec<(&str, &str, bool)> = hover
        .declarations
        .iter()
        .map(|declared| (declared.name.as_str(), declared.value.as_str(), declared.important))
        .collect();
    assert_eq!(
        names,
        [
            ("background-color", "#ffd56e", false),
            ("margin", "4px 8px", false),
            ("border", "3px solid #f3efe6", true),
        ],
        "its own, not its nested rule's"
    );
    let margin = &hover.declarations[1];
    assert_eq!(&SHEET[margin.start..margin.end], "margin: 4px 8px;");
    assert_eq!(&SHEET[margin.value_start..margin.value_end], "4px 8px");
    assert_eq!(&SHEET[rules[0].start..rules[0].end], "@import \"theme.css\";");
    assert_eq!(
        rules[1].start,
        SHEET.find(".panel").unwrap(),
        "a comment a blank line above not its own"
    );

    assert!(!outline(".a { color: red; }\n.b?? { color: blue; }\n")[1].valid, "flair refuses it");
}

/// A value set is replaced where it stands, its `!important` kept; one not set is added at its
/// rule's end, indented as its others; and to a rule with none, on a line of its own; a rule on one
/// line stays on one, given the `;` its last went without.
#[test]
fn a_value_is_set_where_it_stands_or_added_as_its_rule_is_written() {
    let text = edited(SHEET, set(1, "padding", "30px"));
    assert!(text.contains("    padding: 30px;\n    background-color: #10131bcc;"), "{text}");
    assert_eq!(text.len(), SHEET.len(), "nothing else");

    let text = edited(SHEET, set(1, "color", "#ffffff"));
    assert!(text.contains("    background-color: #10131bcc;\n    color: #ffffff;\n}"), "{text}");

    let text = edited(SHEET, set(2, "border-top-width", "5px"));
    assert!(
        text.contains("border: 3px solid #f3efe6 !important;\n    border-top-width: 5px;"),
        "{text}"
    );

    let empty = "/* x */\n.a {\n}\n";
    assert_eq!(edited(empty, set(0, "color", "red")), "/* x */\n.a {\n    color: red;\n}\n");
    assert_eq!(edited(".a {}\n", set(0, "color", "red")), ".a {\n    color: red;\n}\n");
    assert_eq!(
        edited(".a { color: red }\n", set(0, "width", "4px")),
        ".a { color: red; width: 4px; }\n"
    );
    assert_eq!(
        edited(".a {\n  color: red\n}\n", set(0, "width", "4px")),
        ".a {\n  color: red;\n  width: 4px;\n}\n",
        "its indent, and the `;` its last went without"
    );
}

/// A side of a fixed-side shorthand is set in the shorthand, written again shortest; a side set by a
/// longhand after it is set there.
#[test]
fn a_side_is_set_in_its_shorthand_written_shortest() {
    let text = edited(SHEET, set(2, "margin-left", "12px"));
    assert!(text.contains("    margin: 4px 8px 4px 12px;\n"), "{text}");
    let text = edited(SHEET, set(2, "margin-top", "8px"));
    assert!(text.contains("    margin: 8px 8px 4px;\n"), "right and left alike: {text}");
    let text = edited(".a { margin: 4px 8px 4px 4px; }", set(0, "margin-right", "4px"));
    assert_eq!(text, ".a { margin: 4px; }", "all four alike");
    let text = edited(".a { margin: 4px 8px 4px 2px; }", set(0, "margin-left", "8px"));
    assert_eq!(text, ".a { margin: 4px 8px; }", "top and bottom alike, and the sides");
    let text = edited(".a { margin: 1px 2px 3px; }", set(0, "margin-left", "5px"));
    assert_eq!(text, ".a { margin: 1px 2px 3px 5px; }", "three: the left as the right");
    let text = edited(".a { margin: 1px 2px 3px; }", set(0, "margin-right", "9px"));
    assert_eq!(text, ".a { margin: 1px 9px 3px 2px; }");
    let text = edited(".a { gap: 4px; }", set(0, "column-gap", "6px"));
    assert_eq!(text, ".a { gap: 4px 6px; }");
    let text = edited(".a { gap: 4px 6px; }", set(0, "column-gap", "4px"));
    assert_eq!(text, ".a { gap: 4px; }", "a pair alike");
    let text = edited(".a { margin: 4px; margin-left: 2px; }", set(0, "margin-left", "9px"));
    assert_eq!(text, ".a { margin: 4px; margin-left: 9px; }", "the later one sets it");
    let text = edited(".a { margin: calc(4px + 2px) 1px; }", set(0, "margin-right", "3px"));
    assert_eq!(
        text, ".a { margin: calc(4px + 2px) 3px calc(4px + 2px) 1px; }",
        "a function kept whole"
    );

    assert_eq!(parts_of("4px  8px"), Some(vec!["4px".to_owned(), "8px".to_owned()]));
    assert_eq!(
        parts_of("rgb(1, 2, 3) red"),
        Some(vec!["rgb(1, 2, 3)".to_owned(), "red".to_owned()])
    );
    assert_eq!(parts_of("4px / 2px"), None);
    assert_eq!(parts_of("Roboto, serif"), None);
}

/// Unset takes a rule's own declarations of a property out, each with its line where it is alone on
/// it; a side of a fixed-side shorthand writes the shorthand out as its other sides; a part of
/// another shorthand cannot be unset alone.
#[test]
fn a_value_unset_is_taken_out_with_its_line() {
    let text = edited(SHEET, unset(1, "background-color"));
    assert!(text.contains(".panel {\n    padding: 24px;\n}\n"), "{text}");

    let text = edited(SHEET, unset(2, "margin-right"));
    assert!(
        text.contains(
            "    margin-top: 4px;\n    margin-bottom: 4px;\n    margin-left: 8px;\n    border:"
        ),
        "{text}"
    );
    let text = edited(".a { color: red; width: 1px; }", unset(0, "color"));
    assert_eq!(text, ".a { width: 1px; }");

    let text = edited(".a {\n    margin: 1px 2px !important;\n}\n", unset(0, "margin-top"));
    assert_eq!(
        text,
        ".a {\n    margin-right: 2px !important;\n    margin-bottom: 1px !important;\n    margin-left: 2px !important;\n}\n",
        "each side as important as it was"
    );

    let refused = edit(SHEET, &unset(2, "border-top-width"), &covers).unwrap_err();
    assert!(refused.contains("border"), "{refused}");
}

/// A rule is added at the sheet's end, a blank line before it; renamed in place; duplicated right
/// after itself, its comment with it; deleted with its comment and the blank line after it; and
/// moved before another beside it, earlier or later, or from the top to the end, and nowhere else.
/// A selector flair does not read is refused, and why said.
#[test]
fn rules_are_added_renamed_duplicated_moved_and_deleted() {
    let added = edited(SHEET, Edit::Add { selector: ".toggle:checked > .box".to_owned() });
    assert!(added.ends_with("    }\n}\n\n.toggle:checked > .box {\n}\n"), "{added}");
    assert_eq!(edited("", Edit::Add { selector: ".a".to_owned() }), ".a {\n}\n");

    let renamed = edited(SHEET, Edit::Rename { rule: 2, selector: ".button:active".to_owned() });
    assert!(renamed.contains("*/\n.button:active {\n"), "{renamed}");

    let copied = edited(SHEET, Edit::Duplicate { rule: 1 });
    assert_eq!(copied.matches("/* The look of the menu. */").count(), 1, "not its comment");
    assert_eq!(copied.matches(".panel {\n    padding: 24px;").count(), 2, "{copied}");
    assert_eq!(copied.matches("/* Lifts").count(), 1);
    assert!(
        copied.contains("#10131bcc;\n}\n\n.panel {\n    padding: 24px;\n    background-color: #10131bcc;\n}\n\n/* Lifts"),
        "right after it, a blank line between: {copied}"
    );

    let gone = edited(SHEET, Edit::Delete { rule: 2 });
    assert!(!gone.contains("Lifts") && !gone.contains(".button"), "{gone}");
    assert!(
        gone.contains("    background-color: #10131bcc;\n}\n\n@media"),
        "one blank line: {gone}"
    );

    let moved = edited(SHEET, Edit::Move { rule: 2, before: Some(1) });
    let hover = moved.find("/* Lifts").unwrap();
    let panel = moved.find(".panel {").unwrap();
    assert!(hover < panel, "{moved}");
    assert_eq!(outline(&moved).len(), outline(SHEET).len());
    let last = edited(SHEET, Edit::Move { rule: 1, before: None });
    assert!(
        last.trim_end()
            .ends_with(".panel {\n    padding: 24px;\n    background-color: #10131bcc;\n}"),
        "{last}"
    );
    let later = edited(SHEET, Edit::Move { rule: 1, before: Some(4) });
    assert!(
        later.contains("    }\n}\n\n.panel {\n    padding: 24px;\n    background-color: #10131bcc;\n}\n\n@media"),
        "before a rule after it: {later}"
    );
    let selectors: Vec<String> = outline(&later).into_iter().map(|rule| rule.selector).collect();
    assert_eq!(selectors[1..4], [".button:hover", "& .label", ".panel"]);
    let nested = edit(SHEET, &Edit::Move { rule: 3, before: Some(1) }, &covers).unwrap_err();
    assert!(nested.contains("beside"), "{nested}");
    assert!(
        edit(SHEET, &Edit::Move { rule: 5, before: Some(3) }, &covers).is_err(),
        "as deep, but in another rule"
    );
    assert!(
        edit(SHEET, &Edit::Move { rule: 3, before: None }, &covers).is_err(),
        "out of its rule"
    );

    let refused = edit(SHEET, &Edit::Add { selector: ".a??".to_owned() }, &covers).unwrap_err();
    assert!(refused.contains("not a selector"), "{refused}");
    assert!(selector_problem("", false).is_some());
    assert_eq!(selector_problem(".a, #B > Button:hover", false), None);
    assert!(edit(SHEET, &set(9, "color", "red"), &covers).unwrap_err().contains("no rule 9"));
    assert!(edit(SHEET, &set(0, "color", "red"), &covers).is_err(), "an import is edited as text");
}

/// A world with bevy_flair's properties registered: its shorthands are, as the world's first frame
/// finishes the app.
fn flaired() -> crate::world::AbyssWorld {
    let mut world =
        crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
    world.update_bevy().unwrap();
    world
}

/// Every property a rule can set is listed, as bevy_flair has it: a length — a corner's radius one
/// too — a color, a keyword with the words it can be, a number, and what each is where nothing sets
/// it.
#[test]
fn every_property_a_rule_can_set_is_listed_with_what_it_is() {
    use super::{Property, PropertyKind, properties};
    let world = flaired();
    let listed = properties(world.bevy_world());
    assert!(listed.len() >= 90, "{}", listed.len());
    let named = |css: &str| listed.iter().find(|property| property.css == css).unwrap().clone();

    assert_eq!(
        named("width"),
        Property {
            css: "width".into(),
            kind: PropertyKind::Length,
            keywords: vec![],
            initial: "auto".into()
        }
    );
    let corner = named("border-top-left-radius");
    assert_eq!((corner.kind, corner.initial.as_str()), (PropertyKind::Length, "0px"));
    let color = named("background-color");
    assert_eq!((color.kind, color.initial.as_str()), (PropertyKind::Color, "#00000000"));
    let display = named("display");
    assert_eq!(display.kind, PropertyKind::Keyword);
    assert!(
        ["flex", "grid", "block", "none"]
            .iter()
            .all(|word| display.keywords.iter().any(|it| it == word))
    );
    assert_eq!(
        named("justify-content").keywords.iter().filter(|word| *word == "flex-start").count(),
        1
    );
    assert_eq!(named("flex-grow").kind, PropertyKind::Number);
    assert!(listed.iter().all(|property| !property.css.is_empty()));
}

/// What a rule sets, each property once, as it sets it last: its own value read as flair reads it —
/// a length's unit and number, a color, a keyword — a fixed-side shorthand's part on each side, and
/// another shorthand's whole value on each it says; a value flair does not read as written.
#[test]
fn what_a_rule_sets_is_read_as_flair_reads_it() {
    use super::values;
    let world = flaired();
    let set = values(world.bevy_world(), SHEET, 2);
    let named = |css: &str| set.iter().find(|value| value.css == css).unwrap().clone();

    let color = named("background-color");
    assert_eq!(color.from, "background-color");
    let [red, green, blue, alpha] = color.color.unwrap();
    assert!(
        (red - 1.0).abs() < 1e-3 && (green - 0.835).abs() < 1e-2 && (blue - 0.431).abs() < 1e-2
    );
    assert!((alpha - 1.0).abs() < 1e-6);

    let left = named("margin-left");
    assert_eq!(
        (left.from.as_str(), left.text.as_str(), left.unit.as_deref(), left.number),
        ("margin", "8px", Some("px"), Some(8.0))
    );
    assert_eq!(named("margin-top").number, Some(4.0));

    let top = named("border-top-width");
    assert_eq!(
        (top.from.as_str(), top.text.as_str(), top.important),
        ("border", "3px solid #f3efe6", true)
    );
    assert_eq!((top.unit, top.number), (None, None), "said in no fixed place");

    let text = ".a { display: flex; flex-grow: 2; width: auto; width: 10vw; color: var(--ink); }";
    let set = values(world.bevy_world(), text, 0);
    let named = |css: &str| set.iter().find(|value| value.css == css).unwrap().clone();
    assert_eq!(named("display").keyword.as_deref(), Some("flex"));
    assert_eq!(named("flex-grow").number, Some(2.0));
    let width = named("width");
    assert_eq!((width.unit.as_deref(), width.number), (Some("vw"), Some(10.0)), "the last");
    assert_eq!(set.iter().filter(|value| value.css == "width").count(), 1);
    let ink = named("color");
    assert_eq!((ink.text.as_str(), ink.color), ("var(--ink)", None), "read only as it is used");

    assert!(values(world.bevy_world(), SHEET, 99).is_empty());
}

/// A value flair does not read for a property is said to be so; one it reads, one holding a
/// variable, and what is no property it reads, are not. An edit in a world knows its shorthands.
#[test]
fn a_value_flair_does_not_read_is_said_and_edits_know_the_shorthands() {
    use super::{edit_in, value_problem};
    let world = flaired();
    let bevy = world.bevy_world();
    assert_eq!(value_problem(bevy, "padding-left", "12px"), None);
    assert_eq!(value_problem(bevy, "display", "grid"), None);
    assert_eq!(value_problem(bevy, "color", "var(--accent)"), None);
    assert!(value_problem(bevy, "padding-left", "red").unwrap().contains("padding-left"));
    assert!(value_problem(bevy, "display", "flexy").is_some());
    assert!(value_problem(bevy, "padding-left", "12px 4px").is_some(), "the whole of it");

    let refused = edit_in(bevy, SHEET, &unset(2, "border-top-width")).unwrap_err();
    assert!(refused.contains("border"), "{refused}");
    let set = edit_in(bevy, SHEET, &set(2, "border-top-width", "5px")).unwrap();
    assert!(set.contains("!important;\n    border-top-width: 5px;"), "{set}");
}

/// What every property starts as is written as a sheet writes it — never as Rust writes a value —
/// and read back by flair, but for what CSS says and flair does not read: no shadow, gradient or
/// image, a grid item placed by the grid, and no font features. What an element no rule sets
/// shows is what is written, where it is not flair's initial value.
#[test]
fn what_each_property_starts_as_is_written_as_a_sheet_writes_it() {
    use super::{properties, value_problem};
    let world = flaired();
    let bevy = world.bevy_world();
    let listed = properties(bevy);
    let starts =
        |css: &str| listed.iter().find(|property| property.css == css).unwrap().initial.clone();
    for property in &listed {
        let rusty = ["::", "{", "(", "Handle", "[", "Px", "Rel"];
        assert!(
            !rusty.iter().any(|it| property.initial.contains(it)),
            "{} starts as {}",
            property.css,
            property.initial
        );
    }
    let unread: Vec<&str> = listed
        .iter()
        .filter(|property| value_problem(bevy, &property.css, &property.initial).is_some())
        .map(|property| property.css.as_str())
        .collect();
    assert_eq!(
        unread,
        [
            "-bevy-background-gradient",
            "border-image",
            "-bevy-image",
            "font-feature-settings",
            "font-variation-settings"
        ]
    );
    let shown = [
        ("box-shadow", "none"),
        ("grid-row", "auto"),
        ("grid-template-rows", "none"),
        ("overflow-clip-margin", "padding-box 0"),
        ("z-index", "0"),
        ("translate", "0px"),
        ("scale", "1"),
        ("rotate", "0deg"),
        ("-bevy-image", "none"),
        ("line-height", "1.2"),
        ("letter-spacing", "0px"),
        ("font-family", "Roboto"),
        ("font-size", "1rem"),
        ("font-weight", "400"),
        ("font-width", "normal"),
        ("font-feature-settings", "normal"),
        ("text-shadow", "none"),
        ("outline-width", "0px"),
        ("outline-color", "#00000000"),
        ("aspect-ratio", "auto"),
    ];
    for (css, written) in shown {
        assert_eq!(starts(css), written, "{css}");
    }
}

/// Bevy's interface and text types as a sheet writes them, set: a shadow, a placement, a size in
/// a unit, a pair unlike, a font by its family, a text shadow and none.
#[test]
fn bevy_values_are_written_as_a_sheet_writes_them() {
    use super::super::rules::written_reflect;
    use bevy_ui::{BoxShadow, GridPlacement, ShadowStyle, Val, Val2};
    let shadow = BoxShadow(vec![ShadowStyle {
        color: bevy_color::Color::BLACK,
        x_offset: Val::Px(2.0),
        y_offset: Val::Px(3.0),
        blur_radius: Val::Px(4.0),
        spread_radius: Val::Px(0.0),
    }]);
    assert_eq!(written_reflect(&shadow), "2px 3px 4px 0px #000000");
    assert_eq!(written_reflect(&GridPlacement::start_span(2, 3)), "2 / span 3");
    assert_eq!(written_reflect(&GridPlacement::start_end(1, 4)), "1 / 4");
    assert_eq!(written_reflect(&GridPlacement::span(2)), "span 2");
    assert_eq!(written_reflect(&GridPlacement::start(5)), "5");
    assert_eq!(written_reflect(&bevy_text::FontSize::Rem(1.5)), "1.5rem");
    assert_eq!(written_reflect(&bevy_text::FontSize::VMin(10.0)), "10vmin");
    assert_eq!(written_reflect(&bevy_text::LineHeight::Px(24.0)), "24px");
    assert_eq!(written_reflect(&Val2::new(Val::Px(1.0), Val::Percent(50.0))), "1px 50%");
    assert_eq!(written_reflect(&bevy_text::FontWeight(700)), "700");
    assert_eq!(written_reflect(&bevy_text::FontWidth(1.25)), "125%");
    let named = bevy_text::FontSource::Family("Inter".into());
    assert_eq!(written_reflect(&named), "\"Inter\"");
    assert_eq!(
        written_reflect(&bevy_text::FontSource::Generic(bevy_text::GenericFontFamily::SansSerif)),
        "sans-serif"
    );
    let shadow = bevy_ui::widget::TextShadow::default();
    assert_eq!(written_reflect(&shadow), "4 4 #000000bf");
    let none = bevy_ui::widget::TextShadow { color: bevy_color::Color::NONE, ..shadow };
    assert_eq!(written_reflect(&none), "none");
}

/// A declaration flair keeps is told from one it passes over: a property's value its reader does
/// not read, or a variable given a fallback, which flair 0.8.1 does not read anywhere; a shorthand,
/// a transition, a variable and a value holding one kept. `!important` is left off a value read.
#[test]
fn what_flair_keeps_of_a_declaration_is_told() {
    use super::{falls_back, value_problem, without_important};
    let world = flaired();
    let bevy = world.bevy_world();
    let css = bevy.resource::<bevy_flair::core::CssPropertyRegistry>();
    let properties = bevy.resource::<bevy_flair::core::PropertyRegistry>();
    let types = bevy.resource::<bevy_ecs::reflect::AppTypeRegistry>().read();
    let keeps =
        |name: &str, value: &str| super::super::rules::knows(css, properties, &types, name, value);
    assert!(keeps("width", "10px"));
    assert!(!keeps("width", "banana"));
    assert!(keeps("width", "var(--w)"));
    assert!(!keeps("width", "var(--w, 4px)"));
    assert!(keeps("--gap", "7px"));
    assert!(!keeps("--gap", "var(--x, 1px)"));
    assert!(keeps("margin", "4px 8px"), "a shorthand");
    assert!(keeps("transition", "width 1s"));
    assert!(!keeps("colr", "red"));

    assert!(falls_back("calc(var(--a, 1px) + 2px)"));
    assert!(falls_back("var(--a) var(--b, red)"));
    assert!(!falls_back("var(--a) var(--b)"));
    assert!(!falls_back("rgb(1, 2, 3)"));
    assert_eq!(without_important("red !important"), "red");
    assert_eq!(without_important(" 4px  ! IMPORTANT "), "4px");
    assert_eq!(without_important("4px"), "4px");
    assert!(value_problem(bevy, "color", "var(--ink, red)").unwrap().contains("fallback"));
    assert_eq!(value_problem(bevy, "color", "var(--ink)"), None);
}
