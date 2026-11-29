//! Numbers, dates and durations as each language writes them, from Unicode CLDR's formats (see
//! [`cldr`]): how a string's argument is written, by the kind of value it holds and the style its
//! placeholder asks for: `{gold}`, `{price:0.00}`, `{done:percent}`, `{fans:compact}`,
//! `{day:date long}`, `{day:time}`, `{left:duration}`, `{left:timer}`, `{seen:relative}`.
//!
//! # A value is text that says what it is
//!
//! A number comes as C# writes it with the invariant culture, `1234567.5` or `1E-07`, and is
//! rounded as text, half to even, so a `double` slightly off 9.5 is still written 9.50; a date as
//! the player's local time, `2026-12-31T15:45:30`; a duration as its seconds. Each is written in
//! the language the string was found in, so a string that falls back to English writes its
//! numbers as English does.
//!
//! # Digits
//!
//! A language writes numbers in its own digits where CLDR says it does (Bengali, Persian, Marathi,
//! Burmese and Nepali), and in Latin digits otherwise ([`Digits::Language`]); a game can make
//! every language write Latin digits, or each its own, Arabic ١٢٣ among them.

mod cldr;

use super::plural::{Category, Operands, Rules};

/// A language's number symbols and patterns in one set of digits, as CLDR gives them.
pub(super) struct Symbols {
    /// What stands between the whole number and its fraction: `.`, `,`, `٫`.
    pub decimal: &'static str,
    /// What stands between groups of digits: `,`, `.`, a narrow space.
    pub group: &'static str,
    /// What a negative number starts with, bidi marks included.
    pub minus: &'static str,
    /// The percent sign.
    pub percent: &'static str,
    /// Where the number and the percent sign go: `#,##0%`, `#,##0 %`, `%#,##0`.
    pub percent_pattern: &'static str,
    /// How many digits the group nearest the point holds; 0 for none.
    pub primary: u8,
    /// How many each group after it holds: 3, or 2 as Hindi's `12,34,567` has.
    pub secondary: u8,
}

/// A language's formats, as CLDR gives them.
pub(super) struct Formats {
    /// The language, as CLDR names it: `en`, `pt`, `zh-Hans`.
    pub code: &'static str,
    /// Its symbols in Latin digits.
    pub latin: Symbols,
    /// Its own digits, `٠١٢٣٤٥٦٧٨٩`, and its symbols in them, where it has digits of its own.
    pub native: Option<(&'static str, Symbols)>,
    /// Whether it writes its own digits unless told otherwise.
    pub native_default: bool,
    /// How many digits a number has beyond a group before it is grouped: 1, or 2 where `1234` is
    /// written whole.
    pub min_grouping: u8,
    /// Compact numbers: each power of ten's pattern for each plural category, `(3, One, "0K")`.
    pub compact: &'static [(u8, u8, &'static str)],
    /// The months' names, as a date writes them: `December`, `декабря`.
    pub months: [&'static str; 12],
    /// The months' short names: `Dec`, `дек.`.
    pub months_short: [&'static str; 12],
    /// The weekdays' names, Sunday first, as a date writes them.
    pub days: [&'static str; 7],
    /// The weekdays' names as they stand alone, Sunday first: what `cccc` writes.
    pub days_alone: [&'static str; 7],
    /// What a time before noon is marked with in a 12-hour clock.
    pub am: &'static str,
    /// What a time after noon is marked with.
    pub pm: &'static str,
    /// The era a year is in: `AD`.
    pub era: &'static str,
    /// The date patterns, short to full: `M/d/yy` ... `EEEE, MMMM d, y`.
    pub dates: [&'static str; 4],
    /// The time patterns, short and with seconds: `h:mm a`, `h:mm:ss a`.
    pub times: [&'static str; 2],
    /// The duration units - days, hours, minutes, seconds - each with a pattern for each plural
    /// category, `{0} hr`; empty for a category it has not.
    pub units: [[&'static str; 6]; 4],
    /// How two units are written together: `{0}, {1}`.
    pub unit_pair: &'static str,
    /// A timer with hours: `h:mm:ss`.
    pub hms: &'static str,
    /// A timer without: `m:ss`.
    pub ms: &'static str,
    /// Relative times, long and then short, by unit: seconds, minutes, hours, days, weeks, months,
    /// years.
    pub relative: [[Relative; 7]; 2],
    /// Whether the language is written right to left.
    pub right_to_left: bool,
}

/// A unit's relative times, as CLDR gives them.
pub(super) struct Relative {
    /// What it says before now, for each plural category, `{0} days ago`; empty for a category it
    /// has not.
    pub past: [&'static str; 6],
    /// What it says after now, `in {0} days`.
    pub future: [&'static str; 6],
    /// Its words for the last, this and the next, where it has them: `yesterday`, `today`,
    /// `tomorrow`; empty where it has none.
    pub words: [&'static str; 3],
}

/// Which digits numbers are written in.
#[repr(u32)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum Digits {
    /// Each language's own where CLDR says it writes them, Latin ones otherwise.
    #[default]
    Language = 0,
    /// Latin digits, 0 to 9, in every language.
    Latin = 1,
    /// Each language's own where it has some: Arabic ١٢٣, Hindi १२३.
    Native = 2,
}

impl Digits {
    /// The digits a number names, or None.
    pub fn from_u32(value: u32) -> Option<Self> {
        Some(match value {
            0 => Self::Language,
            1 => Self::Latin,
            2 => Self::Native,
            _ => return None,
        })
    }
}

/// What kind of value a string's argument holds, which says how it is written.
#[repr(u8)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Hash)]
pub enum Kind {
    /// Text, written as it is.
    #[default]
    Text = 0,
    /// A number, as C# writes one with no culture's: `1234567.5`.
    Number = 1,
    /// A date and time of day, the player's own: `2026-12-31T15:45:30`.
    Date = 2,
    /// A length of time, in seconds: `7530`.
    Duration = 3,
}

impl Kind {
    /// The kind a number names, or None.
    pub fn from_u8(value: u8) -> Option<Self> {
        Some(match value {
            0 => Self::Text,
            1 => Self::Number,
            2 => Self::Date,
            3 => Self::Duration,
            _ => return None,
        })
    }
}

/// The formats of the language `code`: its own, else its shorter code's (`pt-BR` is `pt`), else
/// English's.
pub(super) fn formats(code: &str) -> &'static Formats {
    let mut code = code;
    loop {
        if let Ok(at) = cldr::FORMATS.binary_search_by(|formats| formats.code.cmp(code)) {
            return &cldr::FORMATS[at];
        }
        match code.rfind('-') {
            Some(at) => code = &code[..at],
            None => break,
        }
    }
    let english = cldr::FORMATS.binary_search_by(|formats| formats.code.cmp("en")).unwrap_or(0);
    &cldr::FORMATS[english]
}

/// Whether the language `code` is written right to left: Arabic, Hebrew, Persian, Urdu.
pub fn right_to_left(code: &str) -> bool {
    formats(code).right_to_left
}

/// An argument's value as the language `code` writes it in `digits`, by its kind and the style its
/// place asks for; None for a style its kind has not, or a value that is not of its kind.
pub fn value(code: &str, kind: Kind, value: &str, style: &str, digits: Digits) -> Option<String> {
    let style = style.trim();
    match kind {
        Kind::Text => style.is_empty().then(|| value.to_owned()),
        Kind::Number => number(code, value, style, digits),
        Kind::Date => date(code, value, style, digits),
        Kind::Duration => duration(code, value, style, digits),
    }
}

/// The symbols and digits a language writes numbers in, as `digits` says.
fn symbols(formats: &'static Formats, digits: Digits) -> (&'static Symbols, Option<&'static str>) {
    let native = matches!(digits, Digits::Native)
        || (matches!(digits, Digits::Language) && formats.native_default);
    match (native, &formats.native) {
        (true, Some((own, symbols))) => (symbols, Some(own)),
        _ => (&formats.latin, None),
    }
}

/// `text` with its Latin digits written in `own`, where there are some.
fn in_digits(text: &str, own: Option<&str>) -> String {
    let Some(own) = own else {
        return text.to_owned();
    };
    let own: Vec<char> = own.chars().collect();
    text.chars()
        .map(|c| match c.to_digit(10) {
            Some(digit) if c.is_ascii_digit() && own.len() == 10 => own[digit as usize],
            _ => c,
        })
        .collect()
}

/// A number as text: its digits and how many of them are before its point.
#[derive(Clone, Debug, PartialEq, Eq)]
struct Decimal {
    negative: bool,
    /// Its digits, 0 to 9, the first not 0 unless it is 0.
    digits: Vec<u8>,
    /// How many of them are before the point: more than there are for a number ending in zeros,
    /// less than one for one below 0.1.
    point: i32,
    /// How many digits it was written with after its point, its trailing zeros among them: `1.50`
    /// has 2, as the plural rules count them.
    places: usize,
}

impl Decimal {
    /// A number as C# writes one with no culture's, `-1234.5`, `1E-07`, `5E+20`; None for what is
    /// none, infinities and NaN among them.
    fn read(text: &str) -> Option<Self> {
        let text = text.trim();
        let (negative, text) = match text.strip_prefix('-') {
            Some(rest) => (true, rest),
            None => (false, text.strip_prefix('+').unwrap_or(text)),
        };
        let (mantissa, exponent) = match text.find(['e', 'E']) {
            Some(at) => (&text[..at], text[at + 1..].parse::<i32>().ok()?),
            None => (text, 0),
        };
        let (whole, fraction) = mantissa.split_once('.').unwrap_or((mantissa, ""));
        if (whole.is_empty() && fraction.is_empty())
            || !whole.bytes().chain(fraction.bytes()).all(|b| b.is_ascii_digit())
        {
            return None;
        }
        let mut digits: Vec<u8> = whole.bytes().chain(fraction.bytes()).map(|b| b - b'0').collect();
        let mut point = whole.len() as i32 + exponent;
        let places = (digits.len() as i32 - point).max(0) as usize;
        while digits.len() > 1 && digits[0] == 0 {
            digits.remove(0);
            point -= 1;
        }
        if digits.iter().all(|&d| d == 0) {
            digits = vec![0];
            point = 1;
        }
        Some(Self { negative, digits, point, places })
    }

    /// Whether it is zero.
    fn is_zero(&self) -> bool {
        self.digits.iter().all(|&d| d == 0)
    }

    /// It rounded to at most `places` digits after its point, half to even.
    fn round(&self, places: i32) -> Self {
        let kept = self.point + places;
        if kept >= self.digits.len() as i32 {
            return self.clone();
        }
        if kept < 0 {
            return Self { negative: self.negative, digits: vec![0], point: 1, places: 0 };
        }
        let kept = kept as usize;
        let mut digits = self.digits[..kept].to_vec();
        let first = self.digits[kept];
        let beyond = self.digits[kept + 1..].iter().any(|&d| d != 0);
        let last_odd = digits.last().is_some_and(|&d| d % 2 == 1);
        let up = first > 5 || (first == 5 && (beyond || last_odd));
        let mut point = self.point;
        if up {
            let mut at = digits.len();
            loop {
                if at == 0 {
                    digits.insert(0, 1);
                    point += 1;
                    break;
                }
                at -= 1;
                if digits[at] == 9 {
                    digits[at] = 0;
                } else {
                    digits[at] += 1;
                    break;
                }
            }
        }
        if digits.is_empty() || digits.iter().all(|&d| d == 0) {
            return Self { negative: self.negative, digits: vec![0], point: 1, places: 0 };
        }
        Self { negative: self.negative, digits, point, places: places.max(0) as usize }
    }

    /// It times ten to the `power`.
    fn shifted(&self, power: i32) -> Self {
        if self.is_zero() {
            return self.clone();
        }
        Self { point: self.point + power, ..self.clone() }
    }

    /// Its whole part's digits, `0` for none.
    fn whole(&self) -> String {
        if self.point <= 0 {
            return "0".to_owned();
        }
        let mut whole: String =
            self.digits.iter().take(self.point as usize).map(|&d| (b'0' + d) as char).collect();
        for _ in self.digits.len() as i32..self.point {
            whole.push('0');
        }
        whole
    }

    /// Its fraction's digits, at least `min` of them, trailing zeros past those left off.
    fn fraction(&self, min: usize) -> String {
        let mut fraction = String::new();
        for _ in self.point..0 {
            fraction.push('0');
        }
        fraction.extend(
            self.digits.iter().skip(self.point.max(0) as usize).map(|&d| (b'0' + d) as char),
        );
        while fraction.len() > min && fraction.ends_with('0') {
            fraction.pop();
        }
        while fraction.len() < min {
            fraction.push('0');
        }
        fraction
    }

    /// How many digits its whole part has.
    fn whole_digits(&self) -> i32 {
        self.point.max(1)
    }

    /// It as the plural rules read a number, its fraction as it is written.
    fn plural_text(&self, min: usize) -> String {
        let fraction = self.fraction(min);
        if fraction.is_empty() { self.whole() } else { format!("{}.{fraction}", self.whole()) }
    }
}

/// A whole number's digits grouped as `symbols` group them, `min_grouping` digits beyond a group
/// before the first group is made.
fn grouped(whole: &str, symbols: &Symbols, min_grouping: u8) -> String {
    let primary = symbols.primary as usize;
    if primary == 0 || whole.len() < primary + min_grouping.max(1) as usize {
        return whole.to_owned();
    }
    let secondary = (symbols.secondary as usize).max(1);
    let mut groups: Vec<&str> = Vec::new();
    let mut end = whole.len();
    groups.push(&whole[end - primary..end]);
    end -= primary;
    while end > 0 {
        let start = end.saturating_sub(secondary);
        groups.push(&whole[start..end]);
        end = start;
    }
    groups.reverse();
    groups.join(symbols.group)
}

/// A number written with its digits grouped and at least `min` and at most `max` digits after its
/// point, in Latin digits, without its sign.
fn written(
    number: &Decimal,
    min: usize,
    max: Option<usize>,
    formats: &Formats,
    symbols: &Symbols,
) -> String {
    written_grouping(number, min, max, formats.min_grouping, symbols)
}

/// As [`written`], grouped only past `min_grouping` digits beyond a group.
fn written_grouping(
    number: &Decimal,
    min: usize,
    max: Option<usize>,
    min_grouping: u8,
    symbols: &Symbols,
) -> String {
    let rounded = match max {
        Some(max) => number.round(max as i32),
        None => number.clone(),
    };
    let whole = grouped(&rounded.whole(), symbols, min_grouping);
    let fraction = rounded.fraction(min);
    if fraction.is_empty() { whole } else { format!("{whole}{}{fraction}", symbols.decimal) }
}

/// How many digits a pattern such as `0.00` or `0.0#` asks for after the point: at least, at most.
fn places(pattern: &str) -> Option<(usize, usize)> {
    let (whole, fraction) = pattern.split_once('.').unwrap_or((pattern, ""));
    if whole.is_empty() || !whole.chars().all(|c| matches!(c, '0' | '#' | ',')) {
        return None;
    }
    if !fraction.chars().all(|c| matches!(c, '0' | '#'))
        || fraction.trim_start_matches('0').contains('0')
    {
        return None;
    }
    let min = fraction.chars().filter(|&c| c == '0').count();
    Some((min, fraction.len()))
}

/// A number as the language `code` writes it, as `style` asks: grouped, with the fraction it has
/// (none), with the places a pattern says (`0.00`), as a percent (`percent`, `percent 0.0`), or
/// compact (`compact`). None for a style that is none of these, or what is no number.
pub fn number(code: &str, text: &str, style: &str, digits: Digits) -> Option<String> {
    let number = Decimal::read(text)?;
    let formats = formats(code);
    let (symbols, own) = symbols(formats, digits);
    let sign = |written: String, number: &Decimal| {
        if number.negative && !number.is_zero() {
            format!("{}{written}", symbols.minus)
        } else {
            written
        }
    };

    let (head, rest) = style
        .split_once(char::is_whitespace)
        .map_or((style, ""), |(head, rest)| (head, rest.trim()));
    let made = match head {
        "" => sign(written(&number, number.places, None, formats, symbols), &number),
        "percent" => {
            let (min, max) = if rest.is_empty() { (0, 0) } else { places(rest)? };
            let percent = number.shifted(2);
            let rounded = percent.round(max as i32);
            let body = written(&rounded, min, Some(max), formats, symbols);
            sign(percented(symbols, &body), &rounded)
        }
        "compact" if rest.is_empty() => compact(code, &number, formats, symbols),
        _ if rest.is_empty() => {
            let (min, max) = places(head)?;
            let rounded = number.round(max as i32);
            sign(written(&rounded, min, Some(max), formats, symbols), &rounded)
        }
        _ => return None,
    };
    Some(in_digits(&made, own))
}

/// A percent's number in its language's percent pattern, its sign the language's.
fn percented(symbols: &Symbols, body: &str) -> String {
    let pattern = symbols.percent_pattern.split(';').next().unwrap_or("#,##0%");
    let start = pattern.find(['#', '0']).unwrap_or(0);
    let end = pattern.rfind(['#', '0']).map_or(start, |at| at + 1);
    format!(
        "{}{body}{}",
        pattern[..start].replace('%', symbols.percent),
        pattern[end..].replace('%', symbols.percent)
    )
}

/// A pattern's literal text, its quotes taken away: `0 m'.'` is `0 m.`.
fn unquoted(text: &str) -> String {
    let mut out = String::new();
    let mut chars = text.chars().peekable();
    while let Some(c) = chars.next() {
        if c == '\'' {
            if chars.peek() == Some(&'\'') {
                chars.next();
                out.push('\'');
            }
            continue;
        }
        out.push(c);
    }
    out
}

/// A number compact, `1.2M`, `1,2 млн`, `123万`: its first two significant digits, or its whole
/// part where it has more, in the pattern of its power of ten and the plural category of what is
/// shown; as it is, rounded alike, below the first pattern.
fn compact(code: &str, number: &Decimal, formats: &Formats, symbols: &Symbols) -> String {
    let power = number.point - 1;
    let patterns: Vec<&(u8, u8, &str)> =
        formats.compact.iter().filter(|(at, _, _)| *at as i32 == power).collect();
    // A pattern of zeros alone, as German's for thousands, says the number is written whole.
    let zeros = patterns
        .first()
        .filter(|(_, _, pattern)| !pattern.trim_matches('0').is_empty())
        .map_or(0, |(_, _, pattern)| pattern.chars().filter(|&c| c == '0').count() as i32);
    let compacted = if patterns.is_empty() || zeros == 0 {
        number.clone()
    } else {
        number.shifted(-(power - zeros + 1))
    };
    let places = if compacted.whole_digits() >= 2 { 0 } else { 1 };
    let shown = compacted.round(places);
    // Grouped from five digits, as CLDR's compact numbers are: 1234 whole.
    let body =
        written_grouping(&shown, 0, Some(places as usize), formats.min_grouping.max(2), symbols);
    let signed = |text: String| {
        if number.negative && !shown.is_zero() { format!("{}{text}", symbols.minus) } else { text }
    };
    if patterns.is_empty() || zeros == 0 {
        return signed(body);
    }
    let exponent = power - zeros + 1;
    let category = Operands::of_text(&format!("{}c{exponent}", shown.plural_text(0)))
        .map_or(Category::Other, |operands| Rules::of(code).select(&operands));
    let pattern = patterns
        .iter()
        .find(|(_, at, _)| *at == category as u8)
        .or_else(|| patterns.iter().find(|(_, at, _)| *at == Category::Other as u8))
        .map_or("0", |(_, _, pattern)| pattern);
    let start = pattern.find('0').unwrap_or(0);
    let end = pattern.rfind('0').map_or(start, |at| at + 1);
    signed(format!("{}{body}{}", unquoted(&pattern[..start]), unquoted(&pattern[end..])))
}

/// A date and time of day: year, month, day, hour, minute, second, and its weekday, Sunday 0.
struct Moment {
    year: i32,
    month: u32,
    day: u32,
    hour: u32,
    minute: u32,
    second: u32,
    weekday: usize,
}

impl Moment {
    /// A date as `2026-12-31T15:45:30`, its seconds and its time of day each left off or not.
    fn read(text: &str) -> Option<Self> {
        let (date, time) = text.trim().split_once(['T', ' ']).unwrap_or((text.trim(), "00:00:00"));
        let mut parts = date.splitn(3, '-');
        let year: i32 = parts.next()?.parse().ok()?;
        let month: u32 = parts.next()?.parse().ok()?;
        let day: u32 = parts.next()?.parse().ok()?;
        let mut clock = time.split(':');
        let hour: u32 = clock.next()?.parse().ok()?;
        let minute: u32 = clock.next().unwrap_or("0").parse().ok()?;
        let second: u32 = clock.next().unwrap_or("0").split('.').next()?.parse().ok()?;
        if !(1..=12).contains(&month)
            || !(1..=31).contains(&day)
            || hour > 23
            || minute > 59
            || second > 60
        {
            return None;
        }
        // Sakamoto's: the weekday of a Gregorian date.
        const OFFSETS: [i32; 12] = [0, 3, 2, 5, 0, 3, 5, 1, 4, 6, 2, 4];
        let y = if month < 3 { year - 1 } else { year };
        let weekday = (y + y.div_euclid(4) - y.div_euclid(100)
            + y.div_euclid(400)
            + OFFSETS[month as usize - 1]
            + day as i32)
            .rem_euclid(7) as usize;
        Some(Self { year, month, day, hour, minute, second, weekday })
    }
}

/// A date or a time as the language `code` writes it: `date` (as `date medium`), `date short`,
/// `date long`, `date full`, `time` (as `time short`), `time medium`, with seconds; no style is
/// `date`. None for another style, or what is no date.
pub fn date(code: &str, text: &str, style: &str, digits: Digits) -> Option<String> {
    let moment = Moment::read(text)?;
    let formats = formats(code);
    let (_, own) = symbols(formats, digits);
    let pattern = match style.split_whitespace().collect::<Vec<_>>().as_slice() {
        [] | ["date"] | ["date", "medium"] => formats.dates[1],
        ["date", "short"] => formats.dates[0],
        ["date", "long"] => formats.dates[2],
        ["date", "full"] => formats.dates[3],
        ["time"] | ["time", "short"] => formats.times[0],
        ["time", "medium"] => formats.times[1],
        _ => return None,
    };
    Some(dated(pattern, &moment, formats, own))
}

/// A moment written as a CLDR date pattern says: each run of a letter a field, quoted text as it
/// is.
fn dated(pattern: &str, moment: &Moment, formats: &Formats, own: Option<&str>) -> String {
    let number = |value: u32, width: usize| in_digits(&format!("{value:0width$}"), own);
    let mut out = String::new();
    let chars: Vec<char> = pattern.chars().collect();
    let mut at = 0;
    while at < chars.len() {
        let c = chars[at];
        if c == '\'' {
            if chars.get(at + 1) == Some(&'\'') {
                out.push('\'');
                at += 2;
                continue;
            }
            at += 1;
            while at < chars.len() && chars[at] != '\'' {
                out.push(chars[at]);
                at += 1;
            }
            at += 1;
            continue;
        }
        if !c.is_ascii_alphabetic() {
            out.push(c);
            at += 1;
            continue;
        }
        let mut run = 1;
        while chars.get(at + run) == Some(&c) {
            run += 1;
        }
        at += run;
        let twelve = if moment.hour.is_multiple_of(12) { 12 } else { moment.hour % 12 };
        match c {
            'G' => out.push_str(formats.era),
            'y' | 'Y' | 'u' => {
                out.push_str(&match run {
                    2 => number(moment.year.rem_euclid(100) as u32, 2),
                    _ => in_digits(&format!("{:0width$}", moment.year, width = run), own),
                });
            }
            'M' | 'L' => out.push_str(&match run {
                1 | 2 => number(moment.month, run),
                3 => formats.months_short[moment.month as usize - 1].to_owned(),
                _ => formats.months[moment.month as usize - 1].to_owned(),
            }),
            'd' => out.push_str(&number(moment.day, run)),
            'E' | 'e' => out.push_str(formats.days[moment.weekday]),
            'c' => out.push_str(formats.days_alone[moment.weekday]),
            'h' => out.push_str(&number(twelve, run)),
            'K' => out.push_str(&number(moment.hour % 12, run)),
            'H' => out.push_str(&number(moment.hour, run)),
            'k' => out.push_str(&number(if moment.hour == 0 { 24 } else { moment.hour }, run)),
            'm' => out.push_str(&number(moment.minute, run)),
            's' => out.push_str(&number(moment.second, run)),
            'a' | 'b' | 'B' => out.push_str(if moment.hour < 12 { formats.am } else { formats.pm }),
            _ => {}
        }
    }
    out
}

/// A length of time as the language `code` writes it: `duration`, or no style, its two largest
/// units of days, hours, minutes and seconds, `2 hr, 5 min`; `timer`, `2:05:30`, or `5:30` under an
/// hour. None for another style, or what is no number of seconds.
pub fn duration(code: &str, text: &str, style: &str, digits: Digits) -> Option<String> {
    let seconds: f64 = text.trim().parse().ok().filter(|seconds: &f64| seconds.is_finite())?;
    match style {
        "relative" => return Some(relative(code, seconds, false, digits)),
        "relative-short" => return Some(relative(code, seconds, true, digits)),
        _ => {}
    }
    let formats = formats(code);
    let (symbols, own) = symbols(formats, digits);
    let negative = seconds < 0.0 && seconds.abs() >= 1.0;
    let total = seconds.abs().floor() as u64;
    let made = match style {
        "" | "duration" => {
            let parts = [total / 86_400, total / 3_600 % 24, total / 60 % 60, total % 60];
            let first = parts.iter().position(|&part| part > 0).unwrap_or(3);
            let mut shown: Vec<String> = Vec::new();
            for (unit, &count) in parts.iter().enumerate().skip(first).take(2) {
                if count == 0 && !shown.is_empty() {
                    continue;
                }
                let category = Operands::of_text(&count.to_string())
                    .map_or(Category::Other, |operands| Rules::of(code).select(&operands));
                let patterns = &formats.units[unit];
                let pattern = Some(patterns[category as usize])
                    .filter(|p| !p.is_empty())
                    .unwrap_or(patterns[Category::Other as usize]);
                let count = grouped(&count.to_string(), symbols, formats.min_grouping);
                shown.push(pattern.replace("{0}", &count));
            }
            match shown.as_slice() {
                [one] => one.clone(),
                [first, second] => formats.unit_pair.replace("{0}", first).replace("{1}", second),
                _ => String::new(),
            }
        }
        "timer" => {
            let (hours, minutes, seconds) = (total / 3_600, total / 60 % 60, total % 60);
            let pattern = if hours > 0 { formats.hms } else { formats.ms };
            let mut out = String::new();
            let chars: Vec<char> = pattern.chars().collect();
            let mut at = 0;
            while at < chars.len() {
                let c = chars[at];
                let mut run = 1;
                while chars.get(at + run) == Some(&c) {
                    run += 1;
                }
                at += run;
                // Each field as wide as its pattern's letters, or wider: 125 hours are `125:00:00`.
                match c {
                    'h' | 'H' | 'k' | 'K' => out.push_str(&format!("{hours:0run$}")),
                    'm' => out.push_str(&format!("{minutes:0run$}")),
                    's' => out.push_str(&format!("{seconds:0run$}")),
                    '\'' => {}
                    _ => out.extend(std::iter::repeat_n(c, run)),
                }
            }
            out
        }
        _ => return None,
    };
    let made = in_digits(&made, own);
    Some(if negative { format!("{}{made}", symbols.minus) } else { made })
}

/// How many seconds each unit a relative time is written in is: a second, a minute, an hour, a day,
/// a week, a month and a year, the month and the year the Gregorian calendar's on average.
const RELATIVE_UNITS: [f64; 7] =
    [1.0, 60.0, 3_600.0, 86_400.0, 604_800.0, 2_629_746.0, 31_556_952.0];

/// A length of time from now as the language `code` writes it, before now where `seconds` is
/// negative: `5 minutes ago`, `in 3 hours`, and where `short`, `5 min. ago`. It is in the largest
/// unit it is one or more of, rounded; and where it is the last, this or the next of that unit and
/// the language has a word for it, the word: `yesterday`, `now`, `next month`.
pub fn relative(code: &str, seconds: f64, short: bool, digits: Digits) -> String {
    let formats = formats(code);
    let length = seconds.abs();
    let mut unit = RELATIVE_UNITS.iter().rposition(|&size| length >= size).unwrap_or(0);
    let mut count = (length / RELATIVE_UNITS[unit]).round();
    // Rounded up to the next unit's size, it is one of that: 59.6 seconds a minute.
    while unit + 1 < RELATIVE_UNITS.len()
        && count * RELATIVE_UNITS[unit] >= RELATIVE_UNITS[unit + 1]
    {
        unit += 1;
        count = (length / RELATIVE_UNITS[unit]).round();
    }
    let past = seconds < 0.0;
    let table = &formats.relative[usize::from(short)][unit];
    let word = match (count as u64, past) {
        (0, _) => table.words[1],
        (1, true) => table.words[0],
        (1, false) => table.words[2],
        _ => "",
    };
    if !word.is_empty() {
        return word.to_owned();
    }
    let count = count as u64;
    let category = Operands::of_text(&count.to_string())
        .map_or(Category::Other, |operands| Rules::of(code).select(&operands));
    let patterns = if past { &table.past } else { &table.future };
    let pattern = Some(patterns[category as usize])
        .filter(|pattern| !pattern.is_empty())
        .unwrap_or(patterns[Category::Other as usize]);
    let (symbols, own) = symbols(formats, digits);
    in_digits(
        &pattern.replace("{0}", &grouped(&count.to_string(), symbols, formats.min_grouping)),
        own,
    )
}

#[cfg(test)]
mod tests;
