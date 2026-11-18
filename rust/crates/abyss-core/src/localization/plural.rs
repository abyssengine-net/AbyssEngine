//! Which plural form a number takes in a language: Unicode CLDR's cardinal rules (UTS #35, Part 3,
//! *Language Plural Rules*), kept in [`cldr`] and read here.
//!
//! A number is taken as it is written, `5`, `1.50` or `1.2c6`, since the written form decides: in
//! English "1 coin" but "1.0 coins". From it come the rules' operands (`n`, `i`, `v`, `w`, `f`, `t`
//! and the compact exponent `c`, which CLDR's data also calls `e`), and a language's conditions are
//! tried in order, the first that holds naming the category; Other is what none matched.

mod cldr;

/// The forms a string can have for a number, as CLDR names them; Other is every language's.
#[repr(u8)]
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub enum Category {
    /// Arabic's and Welsh's form for none, Latvian's for 0, 10 and 11 to 19.
    Zero = 0,
    /// The form for one, and in some languages for what ends in one: Russian 21.
    One = 1,
    /// A form for two, as Arabic, Hebrew and Welsh have.
    Two = 2,
    /// A form for a few, as Russian's 2 to 4, Polish's and Czech's.
    Few = 3,
    /// A form for many, as Russian's 5 to 20 and Arabic's 11 to 99.
    Many = 4,
    /// Every language's form for what no other matched; Japanese's only one.
    Other = 5,
}

impl Category {
    /// Every category, in CLDR's order.
    pub const ALL: [Category; 6] = [
        Category::Zero,
        Category::One,
        Category::Two,
        Category::Few,
        Category::Many,
        Category::Other,
    ];

    /// Its name as CLDR and a string table write it: `one`, `few`.
    pub fn name(self) -> &'static str {
        match self {
            Category::Zero => "zero",
            Category::One => "one",
            Category::Two => "two",
            Category::Few => "few",
            Category::Many => "many",
            Category::Other => "other",
        }
    }

    /// The category of a name as [`Self::name`] writes it.
    pub fn named(name: &str) -> Option<Category> {
        Category::ALL.into_iter().find(|category| category.name() == name)
    }

    /// The category numbered as `repr(u8)` numbers it.
    pub fn from_index(index: u8) -> Option<Category> {
        Category::ALL.get(usize::from(index)).copied()
    }
}

/// How many decimal digits of a number's parts are kept: the rules compare against small numbers and
/// take remainders by powers of ten no larger than this, so the last digits are all they need.
const KEPT: u64 = 1_000_000_000_000_000_000;

/// A part of a number as the rules read it: its last eighteen digits, and whether there were more.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
struct Digits {
    low: u64,
    longer: bool,
}

impl Digits {
    fn of(text: &str) -> Digits {
        let start = text.len().saturating_sub(18);
        let longer = text[..start].bytes().any(|digit| digit != b'0');
        let low =
            text[start..].bytes().fold(0u64, |value, digit| value * 10 + u64::from(digit - b'0'));
        Digits { low, longer }
    }
}

/// A number as the rules see it, taken from how it is written.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
pub struct Operands {
    /// `i`: its integer digits.
    integer: Digits,
    /// `f`: its visible fraction digits, as a whole number.
    fraction: Digits,
    /// `t`: those digits with the trailing zeros left out, as a whole number.
    trimmed: Digits,
    /// `v`: how many fraction digits are visible.
    visible: u32,
    /// `w`: how many are visible but trailing zeros.
    visible_trimmed: u32,
    /// `c` and `e`: the compact exponent, as `1.2c6` writes it.
    exponent: u32,
}

impl Operands {
    /// The operands of a number as text writes it: an optional sign, digits, optionally a point and
    /// more digits, and optionally `c` or `e` and an exponent, which moves the point as CLDR's
    /// samples do (`1.2c6` is 1200000). None for anything else.
    pub fn of_text(text: &str) -> Option<Operands> {
        let text = text.trim();
        let text = text.strip_prefix(['-', '+']).unwrap_or(text);
        let (number, exponent) = match text.find(['c', 'e']) {
            Some(at) => (&text[..at], text[at + 1..].parse::<u32>().ok()?),
            None => (text, 0),
        };
        let (whole, fraction) = number.split_once('.').unwrap_or((number, ""));
        let digit = |part: &str| part.bytes().all(|byte| byte.is_ascii_digit());
        if whole.is_empty()
            || !digit(whole)
            || !digit(fraction)
            || (number.contains('.') && fraction.is_empty())
        {
            return None;
        }

        // The exponent moves the point right, past the fraction's digits and into zeros after them.
        let digits: String = [whole, fraction].concat();
        let point = whole.len() + exponent as usize;
        let (whole, fraction) = if point >= digits.len() {
            (format!("{digits}{}", "0".repeat(point - digits.len())), String::new())
        } else {
            (digits[..point].to_owned(), digits[point..].to_owned())
        };
        let trimmed = fraction.trim_end_matches('0');

        Some(Operands {
            integer: Digits::of(&whole),
            fraction: Digits::of(&fraction),
            trimmed: Digits::of(trimmed),
            visible: fraction.len() as u32,
            visible_trimmed: trimmed.len() as u32,
            exponent,
        })
    }

    /// The operands of a whole number.
    pub fn of_integer(number: i64) -> Operands {
        Operands {
            integer: Digits {
                low: number.unsigned_abs() % KEPT,
                longer: number.unsigned_abs() >= KEPT,
            },
            ..Operands::default()
        }
    }
}

/// An operand a relation reads.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Operand {
    N,
    I,
    V,
    W,
    F,
    T,
    C,
}

/// One comparison of a condition: an operand, perhaps its remainder by a number, in or not in a
/// list of ranges.
#[derive(Clone, Debug, PartialEq, Eq)]
struct Relation {
    operand: Operand,
    modulo: Option<u64>,
    negated: bool,
    ranges: Vec<(u64, u64)>,
}

impl Relation {
    fn holds(&self, number: &Operands) -> bool {
        let digits = |digits: Digits| {
            // A remainder by a power of ten no larger than what is kept is read from the kept digits
            // alone; anything else of a longer number matches nothing.
            match self.modulo {
                Some(by) if KEPT.is_multiple_of(by) => Some(digits.low % by),
                Some(by) if !digits.longer => Some(digits.low % by),
                None if !digits.longer => Some(digits.low),
                _ => None,
            }
        };
        let small = |value: u64| Some(self.modulo.map_or(value, |by| value % by));
        let value = match self.operand {
            // n is a whole number only where nothing but zeros follows the point; otherwise it is
            // in no list of whole numbers.
            Operand::N if number.trimmed.low != 0 || number.trimmed.longer => None,
            Operand::N | Operand::I => digits(number.integer),
            Operand::F => digits(number.fraction),
            Operand::T => digits(number.trimmed),
            Operand::V => small(u64::from(number.visible)),
            Operand::W => small(u64::from(number.visible_trimmed)),
            Operand::C => small(u64::from(number.exponent)),
        };
        let within = value.is_some_and(|value| {
            self.ranges.iter().any(|&(low, high)| low <= value && value <= high)
        });
        within != self.negated
    }
}

/// A condition: relations joined by `and`, those joined by `or`.
#[derive(Clone, Debug, PartialEq, Eq, Default)]
struct Condition {
    any: Vec<Vec<Relation>>,
}

impl Condition {
    fn holds(&self, number: &Operands) -> bool {
        self.any.iter().any(|all| all.iter().all(|relation| relation.holds(number)))
    }

    /// Reads a condition as CLDR writes one, its samples left off: `v = 0 and i % 10 = 2..4`.
    fn parse(text: &str) -> Result<Condition, String> {
        let mut words = Words::of(text)?;
        let mut any = vec![Vec::new()];
        loop {
            let operand = match words.next() {
                Some(Word::Name(name)) => match name {
                    "n" => Operand::N,
                    "i" => Operand::I,
                    "v" => Operand::V,
                    "w" => Operand::W,
                    "f" => Operand::F,
                    "t" => Operand::T,
                    "c" | "e" => Operand::C,
                    _ => return Err(format!("{name} is no operand")),
                },
                other => return Err(format!("an operand was expected, not {other:?}")),
            };
            let mut next = words.next();
            let mut modulo = None;
            if matches!(next, Some(Word::Name("mod") | Word::Percent)) {
                modulo = match words.next() {
                    Some(Word::Number(by)) if by > 0 => Some(by),
                    other => return Err(format!("a remainder by {other:?}")),
                };
                next = words.next();
            }
            let negated = match next {
                Some(Word::Equal) => false,
                Some(Word::NotEqual) => true,
                other => return Err(format!("= or != was expected, not {other:?}")),
            };
            let mut ranges = Vec::new();
            loop {
                let Some(Word::Number(low)) = words.next() else {
                    return Err("a number was expected".to_owned());
                };
                let high = if words.peek() == Some(&Word::To) {
                    words.next();
                    match words.next() {
                        Some(Word::Number(high)) if high >= low => high,
                        other => return Err(format!("a range ends at {other:?}")),
                    }
                } else {
                    low
                };
                ranges.push((low, high));
                if words.peek() != Some(&Word::Comma) {
                    break;
                }
                words.next();
            }
            any.last_mut().expect("one group at least").push(Relation {
                operand,
                modulo,
                negated,
                ranges,
            });

            match words.next() {
                None => break,
                Some(Word::Name("and")) => {}
                Some(Word::Name("or")) => any.push(Vec::new()),
                other => return Err(format!("and or or was expected, not {other:?}")),
            }
        }
        Ok(Condition { any })
    }
}

/// A word of a condition.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Word<'a> {
    Name(&'a str),
    Number(u64),
    Percent,
    Equal,
    NotEqual,
    To,
    Comma,
}

/// A condition's words, in order.
struct Words<'a> {
    words: std::iter::Peekable<std::vec::IntoIter<Word<'a>>>,
}

impl<'a> Words<'a> {
    fn of(text: &'a str) -> Result<Words<'a>, String> {
        let mut words = Vec::new();
        let bytes = text.as_bytes();
        let mut at = 0;
        while at < bytes.len() {
            let start = at;
            match bytes[at] {
                b' ' | b'\t' => at += 1,
                b'%' => {
                    words.push(Word::Percent);
                    at += 1;
                }
                b'=' => {
                    words.push(Word::Equal);
                    at += 1;
                }
                b',' => {
                    words.push(Word::Comma);
                    at += 1;
                }
                b'!' if bytes.get(at + 1) == Some(&b'=') => {
                    words.push(Word::NotEqual);
                    at += 2;
                }
                b'.' if bytes.get(at + 1) == Some(&b'.') => {
                    words.push(Word::To);
                    at += 2;
                }
                b'0'..=b'9' => {
                    while at < bytes.len() && bytes[at].is_ascii_digit() {
                        at += 1;
                    }
                    let number = text[start..at]
                        .parse()
                        .map_err(|_| format!("{} is too large", &text[start..at]))?;
                    words.push(Word::Number(number));
                }
                b'a'..=b'z' => {
                    while at < bytes.len() && bytes[at].is_ascii_lowercase() {
                        at += 1;
                    }
                    words.push(Word::Name(&text[start..at]));
                }
                other => return Err(format!("{:?} cannot be read", other as char)),
            }
        }
        Ok(Words { words: words.into_iter().peekable() })
    }

    fn next(&mut self) -> Option<Word<'a>> {
        self.words.next()
    }

    fn peek(&mut self) -> Option<&Word<'a>> {
        self.words.peek()
    }
}

/// A language's plural rules, read once.
#[derive(Clone, Debug, PartialEq, Eq, Default)]
pub struct Rules {
    conditions: Vec<(Category, Condition)>,
}

impl Rules {
    /// The rules of the language a code names, as BCP 47 writes it (`ru`, `pt-PT`, `pt-BR`, `zh-Hans`):
    /// the code's own where CLDR has them, else those of the code with its last part taken off, in
    /// turn; for a language CLDR does not know, every number is Other.
    pub fn of(language: &str) -> Rules {
        let mut code = language.replace('_', "-");
        loop {
            let found = cldr::CARDINAL.iter().find(|(name, _)| name.eq_ignore_ascii_case(&code));
            if let Some((_, conditions)) = found {
                let conditions = conditions
                    .iter()
                    .map(|&(category, text)| {
                        let condition = Condition::parse(text)
                            .unwrap_or_else(|why| panic!("CLDR's rule {text:?}: {why}"));
                        (category, condition)
                    })
                    .collect();
                return Rules { conditions };
            }
            match code.rfind('-') {
                Some(at) => code.truncate(at),
                None => return Rules::default(),
            }
        }
    }

    /// The categories the language has, in CLDR's order, Other last.
    pub fn categories(&self) -> Vec<Category> {
        let mut categories: Vec<Category> =
            self.conditions.iter().map(|&(category, _)| category).collect();
        categories.push(Category::Other);
        categories
    }

    /// The category a number takes.
    pub fn select(&self, number: &Operands) -> Category {
        self.conditions
            .iter()
            .find(|(_, condition)| condition.holds(number))
            .map_or(Category::Other, |&(category, _)| category)
    }
}

#[cfg(test)]
mod tests;
