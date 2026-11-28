//! A stylesheet's text as the editor's Style Sheets panel edits it: its rules, each with where its
//! selector and every declaration are written, and edits that change only the text they must.
//!
//! # Read as flair reads it
//!
//! A sheet is read with the CSS parser bevy_flair reads it with (bevy_flair_css_parser 0.8.1,
//! `src/parser.rs`), and each rule kept with where it is written: its selector, the braces of its
//! block, and each declaration - its name, its value, and where each begins and ends. A rule is
//! listed with the comment written right above it, which goes where the rule goes. `@media` and
//! `@layer` are listed as groups, the rules in them a step in; a rule nested in another, a step in
//! under it; `@import`, `@font-face` and `@keyframes`, as they are, edited in the sheet's text.
//!
//! # Written as a person would
//!
//! An edit changes the least text that says it ([`edit`]): a value replaced where it stands; a
//! property set added at its rule's end, indented as the rule's others are; one unset taken out with
//! its line; a rule added at the sheet's end, a blank line before it; a rule duplicated, moved or
//! deleted whole, with its comment. So what a person wrote - comments, blank lines, order, how
//! values are spelled - stays as they wrote it.
//!
//! A shorthand that says one to four sides - `margin`, `padding`, `border-width`, `border-color`,
//! `border-radius` - or two - `gap`, `overflow`, `place-items` - stays one line as a part of it
//! changes, written again in its shortest form (`margin: 4px 8px` with its left set to `12px` is
//! `margin: 4px 8px 4px 12px`). A part of any other shorthand, which says what it says in no fixed
//! order - `border: 3px solid red` - is set by its own property written after it, which wins.

use bevy_flair::parser::cssparser::{
    AtRuleParser, CowRcStr, DeclarationParser, ParseError, Parser, ParserInput, ParserState,
    QualifiedRuleParser, RuleBodyItemParser, RuleBodyParser, StyleSheetParser,
};
use bevy_flair::style::css_selector::CssSelector;
use serde::Serialize;

/// What a rule of a sheet is.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum RuleKind {
    /// A selector and a block of declarations.
    Rule,
    /// `@media` or `@layer`: the rules in it, listed after it a step in.
    Group,
    /// What is edited in the sheet's text alone: `@import`, `@font-face`, `@keyframes`.
    Other,
}

/// A declaration of a rule, and where it is written: byte offsets into the sheet's text.
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct Declared {
    /// Its property's name, lowercase.
    pub name: String,
    /// Its value as written, without `!important`.
    pub value: String,
    /// Whether it is `!important`.
    pub important: bool,
    /// Where its name begins.
    pub start: usize,
    /// Just after its `;`, or after its value where it has none.
    pub end: usize,
    /// Where its value begins.
    pub value_start: usize,
    /// Where its value ends, before any `!important`.
    pub value_end: usize,
}

/// A rule of a sheet, and where it is written: byte offsets into the sheet's text.
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct SheetRule {
    /// Its selector as written, or a group's or another at-rule's prelude with its name.
    pub selector: String,
    /// What it is.
    pub kind: RuleKind,
    /// How many groups and rules it is in.
    pub depth: u32,
    /// The line its selector is on, from one.
    pub line: u32,
    /// Whether flair reads its selector; a rule it refuses is skipped as the sheet is read.
    pub valid: bool,
    /// Where it begins: the comment right above it, where one is, or its selector.
    pub start: usize,
    /// Where its selector begins.
    pub selector_start: usize,
    /// Where its selector ends.
    pub selector_end: usize,
    /// Just after its `{`; at its end for one without a block.
    pub open: usize,
    /// Where its `}` is; at its end for one without a block.
    pub close: usize,
    /// Just after its `}`.
    pub end: usize,
    /// Its own declarations, in order: not those of a rule nested in it.
    pub declarations: Vec<Declared>,
}

/// A sheet's rules, in the order they are written, a group's and a rule's own after it.
pub fn outline(text: &str) -> Vec<SheetRule> {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    let mut reader = Reader { text, rules: Vec::new(), depth: 0 };
    let items: Vec<_> = StyleSheetParser::new(&mut parser, &mut reader).collect();
    drop(items);
    let mut rules = reader.rules;
    for rule in &mut rules {
        rule.start = lead(text, rule.selector_start);
    }
    rules
}

/// A sheet's rules, as [`outline`] reads them, as JSON.
pub fn outline_json(text: &str) -> String {
    serde_json::to_string(&outline(text)).unwrap_or_default()
}

/// Why `selector` is no selector flair reads, or none where it is one: at the top of a sheet, or
/// nested in a rule.
pub fn selector_problem(selector: &str, nested: bool) -> Option<String> {
    if selector.trim().is_empty() {
        return Some("a selector says what it styles: .class, #Name, Button".to_owned());
    }
    let mut input = ParserInput::new(selector);
    let mut parser = Parser::new(&mut input);
    let parsed = if nested {
        parser.parse_entirely(|parser| CssSelector::parse_comma_separated_for_nested(parser))
    } else {
        parser.parse_entirely(|parser| CssSelector::parse_comma_separated(parser))
    };
    parsed.err().map(|error| {
        let at = error.location.column.saturating_sub(1) as usize;
        let near: String = selector.chars().skip(at).take(12).collect();
        if near.trim().is_empty() {
            "the selector ends too soon".to_owned()
        } else {
            format!("not a selector flair reads, at \"{}\"", near.trim())
        }
    })
}

/// Where a rule's comment begins: the comment ending on the line right above `at`, where one is
/// and nothing else is on its lines; `at`'s line otherwise, where nothing is before it on it.
fn lead(text: &str, at: usize) -> usize {
    let line = own_line(text, at);
    if line == 0 || line != line_start(text, at) {
        return line;
    }
    let above_end = line - 1;
    let above = line_start(text, above_end);
    if !text[above..above_end].trim_end().ends_with("*/") {
        return line;
    }
    let Some(opened) = text[..above_end].rfind("/*") else {
        return line;
    };
    let comment = line_start(text, opened);
    if text[comment..opened].trim().is_empty() { comment } else { line }
}

/// Where a rule begins on its line: the line's start where only spaces are before it.
fn own_line(text: &str, at: usize) -> usize {
    let line = line_start(text, at);
    if text[line..at].trim().is_empty() { line } else { at }
}

/// Where the line `at` is on begins.
fn line_start(text: &str, at: usize) -> usize {
    text[..at].rfind('\n').map_or(0, |newline| newline + 1)
}

/// Reads a sheet, or what is in a group or a rule, into its rules.
struct Reader<'t> {
    text: &'t str,
    rules: Vec<SheetRule>,
    depth: u32,
}

impl Reader<'_> {
    /// Lists a rule as its block begins, so what is in it comes after it; its block's end and its
    /// declarations are filled in as its block ends.
    fn begin(
        &mut self,
        (selector, selector_start, selector_end): (String, usize, usize),
        kind: RuleKind,
        valid: bool,
        line: u32,
        open: usize,
    ) -> usize {
        self.rules.push(SheetRule {
            selector,
            kind,
            depth: self.depth,
            line,
            valid,
            start: selector_start,
            selector_start,
            selector_end,
            open,
            close: open,
            end: open,
            declarations: Vec::new(),
        });
        self.rules.len() - 1
    }

    /// Reads a rule's block into it: its own declarations, and the rules nested in it, listed after
    /// it a step in.
    fn block(&mut self, at: usize, input: &mut Parser<'_, '_>) {
        self.depth += 1;
        let mut body = Body { reader: self, declarations: Vec::new() };
        let items: Vec<_> = RuleBodyParser::new(input, &mut body).collect();
        drop(items);
        let declarations = body.declarations;
        self.depth -= 1;
        let close = input.position().byte_index();
        let end = if self.text[close..].starts_with('}') { close + 1 } else { close };
        let rule = &mut self.rules[at];
        rule.close = close;
        rule.end = end;
        rule.declarations = declarations;
    }

    /// A group's block: the rules in it.
    fn group(&mut self, at: usize, input: &mut Parser<'_, '_>) {
        self.depth += 1;
        let items: Vec<_> = StyleSheetParser::new(input, self).collect();
        drop(items);
        self.depth -= 1;
        let close = input.position().byte_index();
        let end = if self.text[close..].starts_with('}') { close + 1 } else { close };
        let rule = &mut self.rules[at];
        rule.close = close;
        rule.end = end;
    }
}

/// The prelude of a rule or an at-rule as written, trimmed, where it begins and ends, and the line
/// it begins on, from one.
fn prelude(text: &str, input: &mut Parser<'_, '_>) -> ((String, usize, usize), u32) {
    input.skip_whitespace();
    let line = input.current_source_location().line + 1;
    let start = input.position().byte_index();
    while input.next().is_ok() {}
    let end = input.position().byte_index();
    let written = text[start..end].trim_end();
    ((written.to_owned(), start, start + written.len()), line)
}

/// What an at-rule is, and its prelude: its name before it.
struct At {
    kind: RuleKind,
    prelude: (String, usize, usize),
    line: u32,
}

/// Reads an at-rule's prelude, its name before it.
fn at_prelude(text: &str, name: &str, input: &mut Parser<'_, '_>) -> At {
    let line = input.current_source_location().line + 1;
    let ((written, start, end), _) = prelude(text, input);
    // Back over the name and its `@`, to where the at-rule begins.
    let named = text[..start].rfind('@').unwrap_or(start);
    let kind = if name.eq_ignore_ascii_case("media") || name.eq_ignore_ascii_case("layer") {
        RuleKind::Group
    } else {
        RuleKind::Other
    };
    let selector =
        if written.is_empty() { format!("@{name}") } else { format!("@{name} {written}") };
    At { kind, prelude: (selector, named, end), line }
}

impl<'i> QualifiedRuleParser<'i> for Reader<'_> {
    type Prelude = ((String, usize, usize), u32);
    type QualifiedRule = ();
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        input: &mut Parser<'i, 't>,
    ) -> Result<Self::Prelude, ParseError<'i, ()>> {
        Ok(prelude(self.text, input))
    }

    fn parse_block<'t>(
        &mut self,
        (selector, line): Self::Prelude,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<(), ParseError<'i, ()>> {
        let valid = selector_problem(&selector.0, self.depth > 0).is_none();
        let open = input.position().byte_index();
        let at = self.begin(selector, RuleKind::Rule, valid, line, open);
        self.block(at, input);
        Ok(())
    }
}

impl<'i> AtRuleParser<'i> for Reader<'_> {
    type Prelude = At;
    type AtRule = ();
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
    ) -> Result<At, ParseError<'i, ()>> {
        Ok(at_prelude(self.text, &name, input))
    }

    fn rule_without_block(&mut self, at: At, _: &ParserState) -> Result<(), ()> {
        // Its `;`, where it has one, is its end.
        let after = at.prelude.2;
        let end = self.text[after..]
            .find(|letter: char| !letter.is_whitespace())
            .filter(|&skip| self.text[after + skip..].starts_with(';'))
            .map_or(after, |skip| after + skip + 1);
        let index = self.begin(at.prelude, at.kind, true, at.line, end);
        self.rules[index].end = end;
        Ok(())
    }

    fn parse_block<'t>(
        &mut self,
        at: At,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<(), ParseError<'i, ()>> {
        let open = input.position().byte_index();
        let kind = at.kind;
        let index = self.begin(at.prelude, kind, true, at.line, open);
        if kind == RuleKind::Group {
            self.group(index, input);
        } else {
            while input.next().is_ok() {}
            let close = input.position().byte_index();
            let end = if self.text[close..].starts_with('}') { close + 1 } else { close };
            self.rules[index].close = close;
            self.rules[index].end = end;
        }
        Ok(())
    }
}

/// Reads a rule's block: its declarations into itself, and the rules nested in it into the sheet's.
struct Body<'r, 't> {
    reader: &'r mut Reader<'t>,
    declarations: Vec<Declared>,
}

impl<'i> DeclarationParser<'i> for Body<'_, '_> {
    type Declaration = ();
    type Error = ();

    fn parse_value<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
        start: &ParserState,
    ) -> Result<(), ParseError<'i, ()>> {
        let text = self.reader.text;
        input.skip_whitespace();
        let value_start = input.position().byte_index();
        while input.next().is_ok() {}
        let written = text[value_start..input.position().byte_index()].trim_end();
        let after = value_start + written.len();
        let mut value_end = after;
        let mut important = false;
        if let Some(bang) = written.rfind('!')
            && written[bang + 1..].trim().eq_ignore_ascii_case("important")
        {
            important = true;
            value_end = value_start + written[..bang].trim_end().len();
        }
        // Its `;`, where it has one, is its end.
        let rest = &text[after..];
        let gap = rest.len() - rest.trim_start().len();
        let end = if rest[gap..].starts_with(';') { after + gap + 1 } else { after };
        self.declarations.push(Declared {
            name: name.to_ascii_lowercase(),
            value: text[value_start..value_end].to_owned(),
            important,
            start: start.position().byte_index(),
            end,
            value_start,
            value_end,
        });
        Ok(())
    }
}

impl<'i> QualifiedRuleParser<'i> for Body<'_, '_> {
    type Prelude = ((String, usize, usize), u32);
    type QualifiedRule = ();
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        input: &mut Parser<'i, 't>,
    ) -> Result<Self::Prelude, ParseError<'i, ()>> {
        Ok(prelude(self.reader.text, input))
    }

    fn parse_block<'t>(
        &mut self,
        prelude: Self::Prelude,
        start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<(), ParseError<'i, ()>> {
        QualifiedRuleParser::parse_block(self.reader, prelude, start, input)
    }
}

impl<'i> AtRuleParser<'i> for Body<'_, '_> {
    type Prelude = At;
    type AtRule = ();
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
    ) -> Result<At, ParseError<'i, ()>> {
        Ok(at_prelude(self.reader.text, &name, input))
    }

    fn parse_block<'t>(
        &mut self,
        at: At,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<(), ParseError<'i, ()>> {
        // A group in a rule holds declarations, as the rule does: read as a rule a step in.
        let open = input.position().byte_index();
        let index = self.reader.begin(at.prelude, at.kind, true, at.line, open);
        self.reader.block(index, input);
        Ok(())
    }
}

impl<'i> RuleBodyItemParser<'i, (), ()> for Body<'_, '_> {
    fn parse_declarations(&self) -> bool {
        true
    }

    fn parse_qualified(&self) -> bool {
        true
    }
}

/// The shorthands that say one to four sides, and the longhands each says, in the order its values
/// are written: top, right, bottom, left - or a corner's, from the top left round.
pub const BOX_SHORTHANDS: &[(&str, [&str; 4])] = &[
    ("margin", ["margin-top", "margin-right", "margin-bottom", "margin-left"]),
    ("padding", ["padding-top", "padding-right", "padding-bottom", "padding-left"]),
    (
        "border-width",
        ["border-top-width", "border-right-width", "border-bottom-width", "border-left-width"],
    ),
    (
        "border-color",
        ["border-top-color", "border-right-color", "border-bottom-color", "border-left-color"],
    ),
    (
        "border-radius",
        [
            "border-top-left-radius",
            "border-top-right-radius",
            "border-bottom-right-radius",
            "border-bottom-left-radius",
        ],
    ),
];

/// The shorthands that say one or two, and the longhands each says, in the order its values are
/// written.
pub const PAIR_SHORTHANDS: &[(&str, [&str; 2])] = &[
    ("gap", ["row-gap", "column-gap"]),
    ("overflow", ["overflow-x", "overflow-y"]),
    ("place-items", ["align-items", "justify-items"]),
];

/// The longhands a shorthand of fixed sides says, in the order its values are written; none for
/// anything else.
pub fn sides_of(shorthand: &str) -> Option<&'static [&'static str]> {
    BOX_SHORTHANDS
        .iter()
        .find(|(name, _)| *name == shorthand)
        .map(|(_, sides)| sides.as_slice())
        .or_else(|| {
            PAIR_SHORTHANDS
                .iter()
                .find(|(name, _)| *name == shorthand)
                .map(|(_, sides)| sides.as_slice())
        })
}

/// A value written as its parts: what is separated by space at the top, a function's or a
/// bracket's contents kept whole. None where it has a `/` or a `,` at the top, which no fixed-side
/// shorthand's parts are written with here.
pub fn parts_of(value: &str) -> Option<Vec<String>> {
    let mut parts = Vec::new();
    let mut part = String::new();
    let mut depth = 0u32;
    for letter in value.chars() {
        match letter {
            '(' | '[' => {
                depth += 1;
                part.push(letter);
            }
            ')' | ']' => {
                depth = depth.saturating_sub(1);
                part.push(letter);
            }
            '/' | ',' if depth == 0 => return None,
            letter if letter.is_whitespace() && depth == 0 => {
                if !part.is_empty() {
                    parts.push(std::mem::take(&mut part));
                }
            }
            letter => part.push(letter),
        }
    }
    if !part.is_empty() {
        parts.push(part);
    }
    Some(parts)
}

/// A fixed-side shorthand's values for each of its `count` sides, from the one to `count` written.
fn spread(parts: &[String], count: usize) -> Option<Vec<String>> {
    match (count, parts.len()) {
        (4, 1) => Some(vec![parts[0].clone(); 4]),
        (4, 2) => {
            Some(vec![parts[0].clone(), parts[1].clone(), parts[0].clone(), parts[1].clone()])
        }
        (4, 3) => {
            Some(vec![parts[0].clone(), parts[1].clone(), parts[2].clone(), parts[1].clone()])
        }
        (4, 4) | (2, 2) => Some(parts.to_vec()),
        (2, 1) => Some(vec![parts[0].clone(); 2]),
        _ => None,
    }
}

/// A fixed-side shorthand's sides written in its shortest form.
fn shortest(sides: &[String]) -> String {
    let words: &[String] = match sides.len() {
        4 if sides[1] == sides[3] && sides[0] == sides[2] && sides[0] == sides[1] => &sides[..1],
        4 if sides[1] == sides[3] && sides[0] == sides[2] => &sides[..2],
        4 if sides[1] == sides[3] => &sides[..3],
        2 if sides[0] == sides[1] => &sides[..1],
        _ => sides,
    };
    words.join(" ")
}

/// What is done to a sheet's text: see the module's notes.
#[derive(Clone, Debug, PartialEq, Eq, serde::Deserialize)]
#[serde(tag = "op", rename_all = "kebab-case")]
pub enum Edit {
    /// A property set in a rule.
    Set {
        /// The rule, by its place among the sheet's rules.
        rule: usize,
        /// The property's name.
        css: String,
        /// Its value, as written.
        value: String,
    },
    /// A property a rule sets no more.
    Unset {
        /// The rule, by its place among the sheet's rules.
        rule: usize,
        /// The property's name.
        css: String,
    },
    /// A rule, empty, at the sheet's end.
    Add {
        /// Its selector.
        selector: String,
    },
    /// A rule's selector written anew.
    Rename {
        /// The rule, by its place among the sheet's rules.
        rule: usize,
        /// Its new selector.
        selector: String,
    },
    /// A copy of a rule, its comment with it, right after it.
    Duplicate {
        /// The rule, by its place among the sheet's rules.
        rule: usize,
    },
    /// A rule, its comment with it, taken out.
    Delete {
        /// The rule, by its place among the sheet's rules.
        rule: usize,
    },
    /// A rule, its comment with it, moved before another beside it - in the same group or rule, or
    /// at the top - or, from the top, to the sheet's end.
    Move {
        /// The rule, by its place among the sheet's rules.
        rule: usize,
        /// The rule it goes before; none for the end.
        before: Option<usize>,
    },
}

/// `text` with `edit` done to it, or why it cannot be: see the module's notes. `covers` names the
/// longhands a shorthand says, none for what is no shorthand.
///
/// # Errors
///
/// What names no rule of the sheet, or what the text cannot say as asked: a selector flair does not
/// read, a part of a shorthand of no fixed sides unset.
pub fn edit(
    text: &str,
    edit: &Edit,
    covers: &dyn Fn(&str) -> Option<Vec<String>>,
) -> Result<String, String> {
    let rules = outline(text);
    let rule = |at: usize| {
        rules.get(at).ok_or_else(|| format!("the sheet has no rule {at}: it has {}", rules.len()))
    };
    match edit {
        Edit::Set { rule: at, css, value } => {
            let found = rule(*at)?;
            if found.kind == RuleKind::Other {
                return Err(format!("{} is edited in the sheet's text", found.selector));
            }
            Ok(set(text, found, css, value.trim(), covers))
        }
        Edit::Unset { rule: at, css } => unset(text, rule(*at)?, css, covers),
        Edit::Add { selector } => {
            if let Some(problem) = selector_problem(selector, false) {
                return Err(problem);
            }
            let kept = text.trim_end();
            let gap = if kept.is_empty() { "" } else { "\n\n" };
            Ok(format!("{kept}{gap}{} {{\n}}\n", selector.trim()))
        }
        Edit::Rename { rule: at, selector } => {
            let found = rule(*at)?;
            if found.kind != RuleKind::Rule {
                return Err(format!("{} has no selector to rename", found.selector));
            }
            if let Some(problem) = selector_problem(selector, found.depth > 0) {
                return Err(problem);
            }
            Ok(replace(text, found.selector_start, found.selector_end, selector.trim()))
        }
        Edit::Duplicate { rule: at } => {
            let found = rule(*at)?;
            let copy = &text[found.start..found.end];
            Ok(format!("{}\n\n{copy}{}", &text[..found.end], &text[found.end..]))
        }
        Edit::Delete { rule: at } => Ok(cut(text, rule(*at)?).0),
        Edit::Move { rule: at, before } => {
            let found = rule(*at)?.clone();
            if before.is_some_and(|before| before == *at) {
                return Ok(text.to_owned());
            }
            let target = before.map(|before| rule(before).cloned()).transpose()?;
            // Beside it: in the same group or rule, or at the top; and to the end from the top.
            let parent =
                |at: usize| (0..at).rev().find(|&above| rules[above].depth < rules[at].depth);
            if before.map_or(found.depth > 0, |before| parent(before) != parent(*at)) {
                return Err("a rule is moved among the rules beside it".to_owned());
            }
            let block = text[found.start..found.end].to_owned();
            let (rest, removed) = cut(text, &found);
            match target {
                None => {
                    let kept = rest.trim_end();
                    Ok(format!("{kept}\n\n{block}\n"))
                }
                Some(target) => {
                    let place = if target.start > found.start {
                        target.start - removed
                    } else {
                        target.start
                    };
                    Ok(format!("{}{block}\n\n{}", &rest[..place], &rest[place..]))
                }
            }
        }
    }
}

/// `text` with `from..to` written as `with`.
fn replace(text: &str, from: usize, to: usize, with: &str) -> String {
    format!("{}{with}{}", &text[..from], &text[to..])
}

/// `text` with a rule and its comment taken out, and the blank line after it, and how many bytes
/// went.
fn cut(text: &str, rule: &SheetRule) -> (String, usize) {
    let mut end = rule.end;
    // The rest of its line, and a blank line after.
    let line_end = |from: usize| {
        let rest = &text[from..];
        let gap = rest.len() - rest.trim_start_matches([' ', '\t', '\r']).len();
        rest[gap..].starts_with('\n').then_some(from + gap + 1)
    };
    if let Some(after) = line_end(end) {
        end = after;
        if let Some(blank) = line_end(end) {
            end = blank;
        }
    }
    let start = line_start(text, rule.start);
    let start = if text[start..rule.start].trim().is_empty() { start } else { rule.start };
    (format!("{}{}", &text[..start], &text[end..]), end - start)
}

/// The declaration of `rule` that sets `css` last - its own, or a shorthand's that says it - and,
/// for a shorthand, which part of it.
fn setting<'r>(
    rule: &'r SheetRule,
    css: &str,
    covers: &dyn Fn(&str) -> Option<Vec<String>>,
) -> Option<&'r Declared> {
    rule.declarations.iter().rev().find(|declared| {
        declared.name == css
            || covers(&declared.name).is_some_and(|longhands| longhands.iter().any(|it| it == css))
    })
}

/// `css` set to `value` in `rule`.
fn set(
    text: &str,
    rule: &SheetRule,
    css: &str,
    value: &str,
    covers: &dyn Fn(&str) -> Option<Vec<String>>,
) -> String {
    match setting(rule, css, covers) {
        Some(declared) if declared.name == css => {
            replace(text, declared.value_start, declared.value_end, value)
        }
        Some(declared) => {
            // A fixed-side shorthand written again with the part changed; anything else said
            // after it.
            let rewritten = sides_of(&declared.name).and_then(|sides| {
                let at = sides.iter().position(|side| *side == css)?;
                let mut spread = spread(&parts_of(&declared.value)?, sides.len())?;
                spread[at] = value.to_owned();
                Some(shortest(&spread))
            });
            match rewritten {
                Some(written) => replace(text, declared.value_start, declared.value_end, &written),
                None => append(text, rule, css, value),
            }
        }
        None => append(text, rule, css, value),
    }
}

/// `css: value;` written at the end of `rule`, as its others are written.
fn append(text: &str, rule: &SheetRule, css: &str, value: &str) -> String {
    let declaration = format!("{css}: {value};");
    let inside = &text[rule.open..rule.close];
    // The last declaration given the `;` it may have gone without, before another follows it.
    let ended = |last: &Declared| {
        if text[..last.end].ends_with(';') {
            text[..last.end].to_owned()
        } else {
            format!("{};", &text[..last.end])
        }
    };
    // A rule written on one line stays on one.
    if !inside.contains('\n') && !inside.trim().is_empty() {
        return match rule.declarations.last() {
            Some(last) => format!("{} {declaration}{}", ended(last), &text[last.end..]),
            None => format!("{} {declaration}{}", &text[..rule.close], &text[rule.close..]),
        };
    }
    let indent = rule.declarations.first().map_or_else(
        || format!("{}    ", indent_at(text, rule.selector_start)),
        |first| indent_at(text, first.start),
    );
    match rule.declarations.last() {
        Some(last) => format!("{}\n{indent}{declaration}{}", ended(last), &text[last.end..]),
        None => {
            // An empty rule: its declaration on a line of its own, its `}` on the line after.
            let close_line = line_start(text, rule.close);
            let closing = if text[close_line..rule.close].trim().is_empty() {
                close_line
            } else {
                rule.close
            };
            let before = text[..closing].trim_end_matches([' ', '\t']);
            let newline = if before.ends_with('\n') { "" } else { "\n" };
            let outdent = indent_at(text, rule.selector_start);
            format!("{before}{newline}{indent}{declaration}\n{outdent}{}", &text[rule.close..])
        }
    }
}

/// The spaces and tabs the line `at` is on begins with.
fn indent_at(text: &str, at: usize) -> String {
    let line = line_start(text, at);
    text[line..].chars().take_while(|letter| *letter == ' ' || *letter == '\t').collect()
}

/// `css` set no more by `rule`: its own declarations of it taken out, each with its line where it
/// is alone on it; a fixed-side shorthand that says it written out as its other sides.
fn unset(
    text: &str,
    rule: &SheetRule,
    css: &str,
    covers: &dyn Fn(&str) -> Option<Vec<String>>,
) -> Result<String, String> {
    // Every declaration to change, the last first, so what is before each stays where it was.
    let mut changes: Vec<(usize, usize, String)> = Vec::new();
    for declared in &rule.declarations {
        if declared.name == css {
            let (from, to) = whole_line(text, declared);
            changes.push((from, to, String::new()));
            continue;
        }
        let Some(longhands) = covers(&declared.name) else {
            continue;
        };
        if !longhands.iter().any(|longhand| longhand == css) {
            continue;
        }
        let Some(sides) = sides_of(&declared.name) else {
            return Err(format!(
                "{css} is said by {}: unset that, or set {css} after it",
                declared.name
            ));
        };
        let spread = parts_of(&declared.value)
            .and_then(|parts| spread(&parts, sides.len()))
            .ok_or_else(|| format!("{}'s value is not written as its sides", declared.name))?;
        let indent = indent_at(text, declared.start);
        let important = if declared.important { " !important" } else { "" };
        let written: Vec<String> = sides
            .iter()
            .zip(&spread)
            .filter(|(side, _)| **side != css)
            .map(|(side, value)| format!("{side}: {value}{important};"))
            .collect();
        changes.push((declared.start, declared.end, written.join(&format!("\n{indent}"))));
    }
    let mut written = text.to_owned();
    for (from, to, with) in changes.into_iter().rev() {
        written = replace(&written, from, to, &with);
    }
    Ok(written)
}

/// A declaration's text, and its line where nothing else is on it: from the line's start to after
/// its line break.
fn whole_line(text: &str, declared: &Declared) -> (usize, usize) {
    let line = line_start(text, declared.start);
    let rest = &text[declared.end..];
    let gap = rest.len() - rest.trim_start_matches([' ', '\t', '\r']).len();
    if text[line..declared.start].trim().is_empty() && rest[gap..].starts_with('\n') {
        (line, declared.end + gap + 1)
    } else {
        let after = declared.end + gap;
        (declared.start, after)
    }
}

/// How a property is edited: what its value is.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum PropertyKind {
    /// A length: a number in a unit, or `auto`; a corner's radius too, one length round it, which
    /// a sheet may give two, across and down (bevy_ui 0.20.1, `src/geometry.rs:1282-1287`).
    Length,
    /// A color.
    Color,
    /// One of the words it names.
    Keyword,
    /// A number.
    Number,
    /// Anything else, edited as its text: a shadow, a gradient, a font, a grid's tracks.
    Text,
}

/// A property a rule can set, as the Inspector lists it.
#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct Property {
    /// Its name.
    pub css: String,
    /// What its value is.
    pub kind: PropertyKind,
    /// The words a keyword can be, in the order its type has them.
    pub keywords: Vec<String>,
    /// What it is where nothing sets it, as CSS writes it.
    pub initial: String,
}

/// A property a rule sets, and what it sets it to: its own declaration's, or a shorthand's.
#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct RuleValue {
    /// The property's name.
    pub css: String,
    /// The declaration setting it: itself, or a shorthand.
    pub from: String,
    /// Its value as written; a shorthand's whole value, where it says it in no fixed place.
    pub text: String,
    /// Whether it is `!important`.
    pub important: bool,
    /// A length's unit - `px`, `%`, `vw`, `vh`, `vmin`, `vmax` or `auto` - where it is one.
    pub unit: Option<String>,
    /// A length's number, or a number's.
    pub number: Option<f32>,
    /// A color, in sRGB, red, green, blue and alpha, zero to one.
    pub color: Option<[f32; 4]>,
    /// A keyword, as CSS writes it.
    pub keyword: Option<String>,
}

/// What bevy_flair knows of its properties: their names, their shorthands and how each value is
/// read (bevy_flair_core 0.8.1, `src/registry.rs:577-720`; bevy_flair_css_parser 0.8.1,
/// `src/reflect.rs:30-56`).
struct Registries<'w> {
    css: &'w bevy_flair::core::CssPropertyRegistry,
    properties: &'w bevy_flair::core::PropertyRegistry,
    types: &'w bevy_ecs::reflect::AppTypeRegistry,
}

impl<'w> Registries<'w> {
    fn of(world: &'w bevy_ecs::world::World) -> Option<Self> {
        Some(Self {
            css: world.get_resource()?,
            properties: world.get_resource()?,
            types: world.get_resource()?,
        })
    }

    /// A property's name, by its id.
    fn css_name(&self, id: bevy_flair::core::ComponentPropertyId) -> Option<String> {
        let canonical = self.properties[id].canonical_name().clone();
        self.css.get_css_name_by_property_ref(canonical).map(|name| name.to_string())
    }

    /// The longhands a shorthand says; none for what is no shorthand.
    fn longhands(&self, shorthand: &str) -> Option<Vec<String>> {
        let ids = self.css.resolve_shorthand(shorthand, self.properties).ok()?;
        Some(ids.into_iter().filter_map(|id| self.css_name(id)).collect())
    }

    /// A longhand's value read as flair reads it; none for what is no longhand flair has a reader
    /// for, an error for what it does not read.
    fn read(&self, css: &str, value: &str) -> Option<Result<bevy_flair::core::PropertyValue, ()>> {
        let id = self.css.resolve_property(css, self.properties).ok()?;
        read_typed(&self.types.read(), self.properties[id].value_type_id(), value)
    }

    /// What a property's value is, and the words a keyword's can be.
    fn kind(&self, type_id: std::any::TypeId) -> (PropertyKind, Vec<String>) {
        use std::any::TypeId;
        if type_id == TypeId::of::<bevy_ui::Val>()
            || type_id == TypeId::of::<bevy_ui::CornerRadius>()
        {
            return (PropertyKind::Length, Vec::new());
        }
        if type_id == TypeId::of::<bevy_color::Color>() {
            return (PropertyKind::Color, Vec::new());
        }
        if type_id == TypeId::of::<f32>() {
            return (PropertyKind::Number, Vec::new());
        }
        let types = self.types.read();
        if let Some(bevy_reflect::TypeInfo::Enum(info)) =
            types.get(type_id).map(bevy_reflect::TypeRegistration::type_info)
            && info
                .iter()
                .all(|variant| matches!(variant, bevy_reflect::enums::VariantInfo::Unit(_)))
        {
            let words = info.iter().map(|variant| kebab(variant.name())).collect();
            return (PropertyKind::Keyword, words);
        }
        (PropertyKind::Text, Vec::new())
    }
}

/// A variant's name as CSS writes it: `FlexStart` as `flex-start`.
pub(super) fn kebab(name: &str) -> String {
    let mut words = String::new();
    for (at, letter) in name.chars().enumerate() {
        if letter.is_uppercase() && at > 0 {
            words.push('-');
        }
        words.extend(letter.to_lowercase());
    }
    words
}

/// What an element no rule sets shows, where it is not flair's initial value: the outline the engine
/// keeps beneath the rules, drawing nothing (`super::style`), where flair's is Bevy's default one;
/// no text shadow, where flair's is Bevy's default one, which an element has only once a rule gives
/// it one; and an aspect ratio of none written as CSS writes it.
const UNSET_SHOWN: [(&str, &str); 4] = [
    ("outline-width", "0px"),
    ("outline-color", "#00000000"),
    ("text-shadow", "none"),
    ("aspect-ratio", "auto"),
];

/// Every property a rule can set, in the order bevy_flair has them, with what each starts as.
pub fn properties(world: &bevy_ecs::world::World) -> Vec<Property> {
    let Some(registries) = Registries::of(world) else {
        return Vec::new();
    };
    let initial = registries.properties.create_initial_values_map();
    registries
        .properties
        .iter()
        .filter_map(|(id, property)| {
            let css = registries.css_name(id)?;
            let (kind, keywords) = registries.kind(property.value_type_id());
            let initial = UNSET_SHOWN.iter().find(|(name, _)| *name == css).map_or_else(
                || super::rules::written_reflect(initial[id].value_as_partial_reflect()),
                |(_, shown)| (*shown).to_owned(),
            );
            Some(Property { css, kind, keywords, initial })
        })
        .collect()
}

/// What the rule at `rule` among the sheet's rules sets, each property once, as it sets it last:
/// by its own declaration, or a shorthand's. A shorthand of fixed sides gives each side its part;
/// another gives each it says its whole value. Variables, and what flair does not know, are left
/// out.
pub fn values(world: &bevy_ecs::world::World, text: &str, rule: usize) -> Vec<RuleValue> {
    let (Some(registries), Some(found)) =
        (Registries::of(world), outline(text).into_iter().nth(rule))
    else {
        return Vec::new();
    };
    let mut set: Vec<RuleValue> = Vec::new();
    let mut put = |value: RuleValue| match set.iter_mut().find(|it| it.css == value.css) {
        Some(it) => *it = value,
        None => set.push(value),
    };
    for declared in &found.declarations {
        if declared.name.starts_with("--") {
            continue;
        }
        let typed = |css: &str, written: &str| {
            let mut value = RuleValue {
                css: css.to_owned(),
                from: declared.name.clone(),
                text: written.to_owned(),
                important: declared.important,
                unit: None,
                number: None,
                color: None,
                keyword: None,
            };
            if let Some(Ok(bevy_flair::core::PropertyValue::Value(read))) =
                registries.read(css, written)
            {
                typed_as(read.value_as_partial_reflect(), &mut value);
            }
            value
        };
        if registries.css.resolve_property(&declared.name, registries.properties).is_ok() {
            put(typed(&declared.name, &declared.value));
        } else if let Some(sides) = sides_of(&declared.name)
            && let Some(spread) =
                parts_of(&declared.value).and_then(|parts| spread(&parts, sides.len()))
        {
            for (side, part) in sides.iter().zip(&spread) {
                put(typed(side, part));
            }
        } else if let Some(longhands) = registries.longhands(&declared.name) {
            for longhand in longhands {
                put(typed(&longhand, &declared.value));
            }
        }
    }
    set
}

/// A value read by flair, given to `value` as what it is: a length's unit and number, a color, a
/// keyword or a number.
fn typed_as(read: &dyn bevy_reflect::PartialReflect, value: &mut RuleValue) {
    use bevy_color::ColorToComponents;
    use bevy_ui::Val;
    if let Some(length) = read.try_downcast_ref::<Val>() {
        let (unit, number) = match *length {
            Val::Auto => ("auto", 0.0),
            Val::Px(number) => ("px", number),
            Val::Percent(number) => ("%", number),
            Val::Vw(number) => ("vw", number),
            Val::Vh(number) => ("vh", number),
            Val::VMin(number) => ("vmin", number),
            Val::VMax(number) => ("vmax", number),
            Val::Em(number) => ("em", number),
            Val::Rem(number) => ("rem", number),
        };
        value.unit = Some(unit.to_owned());
        value.number = Some(number);
    } else if let Some(color) = read.try_downcast_ref::<bevy_color::Color>() {
        value.color = Some(bevy_color::Srgba::from(*color).to_f32_array());
    } else if let Some(number) = read.try_downcast_ref::<f32>() {
        value.number = Some(*number);
    } else if let bevy_reflect::ReflectRef::Enum(variant) = read.reflect_ref()
        && variant.field_len() == 0
    {
        value.keyword = Some(kebab(variant.variant_name()));
    }
}

/// Why `value` is no value of the property `css` flair reads, or none where it is one - or holds a
/// variable, read only as it is used, an `env()` of the safe area among them as a sheet is read so
/// (`super::logical::physical`) - or `css` is no property flair has a reader for.
pub fn value_problem(world: &bevy_ecs::world::World, css: &str, value: &str) -> Option<String> {
    if falls_back(value) {
        return Some(format!(
            "flair reads a variable with no fallback: \"{}\" is passed over",
            value.trim()
        ));
    }
    if value.contains("var(") || value.contains("env(") {
        return None;
    }
    match Registries::of(world)?.read(css, value.trim())? {
        Ok(_) => None,
        Err(()) => Some(format!("flair reads no {css} from \"{}\"", value.trim())),
    }
}

/// A value of the type `type_id` read as flair reads it, by the type's own reader; none for a type
/// flair has no reader of, an error for what it does not read, or reads only part of.
pub(crate) fn read_typed(
    types: &bevy_reflect::TypeRegistry,
    type_id: std::any::TypeId,
    value: &str,
) -> Option<Result<bevy_flair::core::PropertyValue, ()>> {
    use bevy_flair::parser::{ReflectParseCss, ReflectParseCssEnum};
    let read = types
        .get_type_data::<ReflectParseCss>(type_id)
        .map(|data| data.0)
        .or_else(|| types.get_type_data::<ReflectParseCssEnum>(type_id).map(|data| data.0))?;
    let mut input = ParserInput::new(value);
    let mut parser = Parser::new(&mut input);
    Some(match read(&mut parser) {
        Ok(read) if parser.is_exhausted() => Ok(read),
        _ => Err(()),
    })
}

/// Whether `value` gives a variable a fallback, `var(--x, 4px)`, which flair 0.8.1 does not read:
/// it passes the whole declaration over (bevy_flair_css_parser 0.8.1, `src/vars.rs:6-22`).
pub(crate) fn falls_back(value: &str) -> bool {
    let mut rest = value;
    while let Some(at) = rest.find("var(") {
        rest = &rest[at + 4..];
        let mut depth = 1u32;
        for letter in rest.chars() {
            match letter {
                '(' => depth += 1,
                ')' => {
                    depth -= 1;
                    if depth == 0 {
                        break;
                    }
                }
                ',' if depth == 1 => return true,
                _ => {}
            }
        }
    }
    false
}

/// A declaration's value as written, its `!important` and the spaces round it left off.
pub(crate) fn without_important(value: &str) -> &str {
    let trimmed = value.trim();
    let lower = trimmed.to_ascii_lowercase();
    match lower.strip_suffix("important").map(str::trim_end) {
        Some(before) if before.ends_with('!') => trimmed[..before.len() - 1].trim_end(),
        _ => trimmed,
    }
}

/// `text` with `what` done to it, the shorthands as bevy_flair has them; see [`edit`].
///
/// # Errors
///
/// As [`edit`].
pub fn edit_in(world: &bevy_ecs::world::World, text: &str, what: &Edit) -> Result<String, String> {
    let registries = Registries::of(world);
    let covers = |name: &str| {
        sides_of(name)
            .map(|sides| sides.iter().map(|&side| side.to_owned()).collect())
            .or_else(|| registries.as_ref()?.longhands(name))
    };
    edit(text, what, &covers)
}

#[cfg(test)]
mod tests;
