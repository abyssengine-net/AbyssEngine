//! A stylesheet's logical properties written as physical ones, left to right and right to left.

use std::path::Path;

use super::*;

/// `css` as flair is given it from `ui/menu.css`.
fn physical_of(css: &str, right_to_left: bool) -> String {
    physical(css, right_to_left, "ui/menu.css")
}

/// An `@sound` is left out of what flair reads, its lines kept, so flair's lines are the sheet's;
/// a file a sound property names is found from the sheet's folder, as written by `url()` or a
/// string, and a name, `none` and what is in a comment or a string are as they are.
#[test]
fn sounds_are_left_out_and_their_files_found_from_the_sheet() {
    let css = "@sound tap {\n  src: url(\"tap.ogg\"); /* } */\n  bus: \"UI }\";\n}\n.a { sound-enter: url(\"../audio/hover.ogg\"); sound-leave: \"/audio/off.ogg\" !important; }\n.b { sound-change: tick; sound-submit: none; content: \"sound-enter: url(x)\"; }";
    assert_eq!(
        physical_of(css, false),
        "\n\n\n\n.a { sound-enter: url(\"audio/hover.ogg\"); sound-leave: url(\"audio/off.ogg\") !important; }\n.b { sound-change: tick; sound-submit: none; content: \"sound-enter: url(x)\"; }"
    );
    assert_eq!(
        physical(".a { sound-enter: url(click.ogg); }", false, "acme.demo://ui/menu.css"),
        ".a { sound-enter: url(\"acme.demo://ui/click.ogg\"); }",
        "a package's sheet names its own package's files"
    );
}

/// Each logical property of one side is the physical one its side is: the start left in English,
/// right in Arabic, and the end the other.
#[test]
fn a_logical_side_is_the_physical_one_the_language_starts_from() {
    let css = ".icon { margin-inline-start: 10px; padding-inline-end: 4px; inset-inline-start: 3px; border-inline-end-width: 2px; border-start-end-radius: 6px; }";
    assert_eq!(
        physical_of(css, false),
        ".icon { margin-left: 10px; padding-right: 4px; left: 3px; border-right-width: 2px; border-top-right-radius: 6px; }"
    );
    assert_eq!(
        physical_of(css, true),
        ".icon { margin-right: 10px; padding-left: 4px; right: 3px; border-left-width: 2px; border-top-left-radius: 6px; }"
    );
}

/// A shorthand of both sides is two declarations: its first value the start's and its second the
/// end's, one value both, `!important` on each, a function's spaces kept; `border-inline` its whole
/// value each side's.
#[test]
fn a_shorthand_of_both_sides_is_a_declaration_for_each() {
    assert_eq!(
        physical_of("a { margin-inline: 4px 8px; }", true),
        "a { margin-right: 4px; margin-left: 8px; }"
    );
    assert_eq!(
        physical_of("a { padding-inline: 5%; }", false),
        "a { padding-left: 5%; padding-right: 5%; }"
    );
    assert_eq!(
        physical_of("a { inset-inline: calc(10px + 2%) auto !important }", false),
        "a { left: calc(10px + 2%) !important; right: auto !important }"
    );
    assert_eq!(
        physical_of("a { border-inline: 2px solid red; }", true),
        "a { border-right: 2px solid red; border-left: 2px solid red; }"
    );
}

/// What is no logical declaration is as it is: a physical side, a selector, a class named like a
/// property, a comment and a string.
#[test]
fn the_rest_of_a_sheet_is_as_it_is() {
    let css = "/* margin-inline-start: 1px; */\n.margin-inline-start:hover, a:hover > b { margin-left: 2px; content: \"margin-inline-start: 3px\"; }\n";
    assert_eq!(physical_of(css, true), css);
    let plain = "@media (min-width: 600px) { .a { color: red } }";
    assert_eq!(physical_of(plain, true), plain);
}

/// A web page's `env()` of the safe area is the variable the engine gives a document's top, its
/// fallback left out, in a shorthand of both sides as anywhere; any other `env()`, a name that only
/// ends in one, a comment and a string are as they are.
#[test]
fn a_pages_safe_area_is_the_engines_variable() {
    assert_eq!(
        physical_of(
            ".top { padding: env(safe-area-inset-top) 0 ENV( safe-area-inset-bottom , 34px); }",
            false
        ),
        ".top { padding: var(--safe-area-inset-top) 0 var(--safe-area-inset-bottom); }"
    );
    assert_eq!(
        physical_of(
            "a { margin-inline: env(safe-area-inset-left) env(safe-area-inset-right); }",
            true
        ),
        "a { margin-right: var(--safe-area-inset-left); margin-left: var(--safe-area-inset-right); }"
    );
    assert_eq!(
        physical_of("a { left: calc(env(safe-area-inset-left) + 8px); }", false),
        "a { left: calc(var(--safe-area-inset-left) + 8px); }"
    );
    let kept = "a { top: env(titlebar-area-y); width: myenv(safe-area-inset-top); } /* env(safe-area-inset-top) */ b { content: \"env(safe-area-inset-top)\" }";
    assert_eq!(physical_of(kept, false), kept);
}

/// Right to left, a sheet it imports is that sheet's twin; left to right, as it is.
#[test]
fn a_twin_imports_twins() {
    let css = "@import \"base.css\";\n.a { margin-inline-end: 1px; }";
    assert_eq!(physical_of(css, true), "@import \"base.rtl.css\";\n.a { margin-left: 1px; }");
    assert_eq!(physical_of(css, false), "@import \"base.css\";\n.a { margin-right: 1px; }");
}

/// A stylesheet is read from its own file, and its twin from the same one, right to left; what is
/// no stylesheet is none.
#[test]
fn a_twin_is_read_from_its_sheets_file() {
    assert_eq!(
        sheet_file(Path::new("ui/menu.css")),
        Some((Path::new("ui/menu.css").to_path_buf(), false))
    );
    assert_eq!(
        sheet_file(Path::new("ui/menu.rtl.css")),
        Some((Path::new("ui/menu.css").to_path_buf(), true))
    );
    assert_eq!(sheet_file(Path::new("ui/logo.png")), None);
    assert_eq!(right_to_left_path("ui/menu.css"), "ui/menu.rtl.css");
    assert_eq!(right_to_left_path("ui/menu.rtl.css"), "ui/menu.rtl.css");
    assert_eq!(right_to_left_path("ui/logo.png"), "ui/logo.png");
    assert_eq!(
        physical_bytes(vec![0xff, 0xfe], true, "ui/menu.css"),
        vec![0xff, 0xfe],
        "no text, as it is"
    );
}

/// A `background` that may hold a conic gradient is named as the engine's twin, which reads its
/// angles as written, left to right too; one that cannot, and a selector, are as they are.
#[test]
fn a_background_that_may_hold_a_conic_gradient_is_named_as_the_engines() {
    let css = ".ring { background: conic-gradient(red 270deg, blue); background-image: var(--rim); }\n\
               .plain { background: red; background-image: linear-gradient(red, blue); }";
    assert_eq!(
        physical_of(css, false),
        ".ring { -abyss-background: conic-gradient(red 270deg, blue); -abyss-background-image: var(--rim); }\n\
         .plain { background: red; background-image: linear-gradient(red, blue); }"
    );
}
