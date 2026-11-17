//! A state's condition: a short expression over a game's own fields, which says whether the state
//! may play.
//!
//! ```text
//! !Movement.Grounded && Movement.VerticalSpeed < -2
//! ```
//!
//! # What one can say
//!
//! A field is a component's name and the field's, `Movement.Speed`; a field inside a struct goes on
//! with more names, `Transform.translation.y`. Beside fields there are numbers, `0.1` and `-2`,
//! and `true` and `false`. They are compared with `<`, `<=`, `>`, `>=`, `==` and `!=`, turned
//! round with `!`, made negative with `-`, joined with `&&` and `||`, and grouped with brackets —
//! with C#'s precedence, so `!` and `-` bind tightest, then the four comparisons of order, then
//! `==` and `!=`, then `&&`, then `||`. An empty condition always holds.
//!
//! A field is a number or it is true or false — `bool` is the second, every other field the
//! first — and the two are not mixed: `<` compares numbers, `!`, `&&` and `||` take what is true or
//! false, `==` takes two of a kind, and the whole is true or false. What breaks a rule is a mistake,
//! said with where it is, as is what cannot be read at all.
//!
//! # Parsed once, run every frame
//!
//! [`parse`] makes a [`Condition`] of the text, and [`Condition::check`] holds it to its fields'
//! kinds, which only a world knows. [`Condition::compile`] turns it into a [`Program`], a list of
//! steps a stack runs through, that names its fields by their place in a list, so a frame reads
//! each field by a number. A field that is not there when it is run — no entity carries its
//! component — makes the whole condition false.

use core::fmt;

/// A comparison between two values.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Compare {
    /// `<`
    Less,
    /// `<=`
    LessOrEqual,
    /// `>`
    Greater,
    /// `>=`
    GreaterOrEqual,
    /// `==`
    Equal,
    /// `!=`
    NotEqual,
}

impl Compare {
    fn text(self) -> &'static str {
        match self {
            Self::Less => "<",
            Self::LessOrEqual => "<=",
            Self::Greater => ">",
            Self::GreaterOrEqual => ">=",
            Self::Equal => "==",
            Self::NotEqual => "!=",
        }
    }

    fn holds(self, left: f64, right: f64) -> bool {
        match self {
            Self::Less => left < right,
            Self::LessOrEqual => left <= right,
            Self::Greater => left > right,
            Self::GreaterOrEqual => left >= right,
            Self::Equal => left == right,
            Self::NotEqual => left != right,
        }
    }
}

/// What a value is: a number, or true or false.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Kind {
    /// Any field but a `bool`, and every number.
    Number,
    /// A `bool`, `true`, `false`, and what a comparison gives.
    Bool,
}

impl Kind {
    fn said(self) -> &'static str {
        match self {
            Self::Number => "a number",
            Self::Bool => "true or false",
        }
    }
}

/// One part of a condition, and where it starts in the text, in bytes.
#[derive(Debug, Clone, PartialEq)]
pub struct Node {
    /// What it is.
    pub part: Part,
    /// Where it starts in the text, in bytes.
    pub at: usize,
}

/// What one part of a condition is.
#[derive(Debug, Clone, PartialEq)]
pub enum Part {
    /// A number written out.
    Number(f64),
    /// `true` or `false`.
    Bool(bool),
    /// A field, by its component's name and its own: `Movement.Speed`.
    Field(String),
    /// `!`
    Not(Box<Node>),
    /// `-`
    Negate(Box<Node>),
    /// `&&`
    And(Box<Node>, Box<Node>),
    /// `||`
    Or(Box<Node>, Box<Node>),
    /// One of the six comparisons.
    Compare(Compare, Box<Node>, Box<Node>),
}

/// A mistake in a condition: what it is, and where, in bytes into the text.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Mistake {
    /// What is wrong, as a person reads it.
    pub message: String,
    /// Where, in bytes into the text.
    pub at: usize,
}

impl fmt::Display for Mistake {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str(&self.message)
    }
}

/// A condition parsed: what it says, or nothing for one that always holds.
#[derive(Debug, Clone, PartialEq)]
pub struct Condition {
    root: Option<Node>,
}

/// One step of a [`Program`].
#[derive(Debug, Clone, Copy, PartialEq)]
enum Step {
    Number(f64),
    Field(u16),
    Not,
    Negate,
    And,
    Or,
    Compare(Compare),
}

/// A condition as a frame runs it: steps over a stack, and the fields it reads, each once, by the
/// number its steps name it by.
#[derive(Debug, Clone, PartialEq, Default)]
pub struct Program {
    steps: Vec<Step>,
    fields: Vec<String>,
}

/// The most fields one condition may read, and the deepest its brackets and `!`s may go.
const MOST_FIELDS: usize = 256;
const DEEPEST: usize = 64;

/// The most values a program holds at once: within each bracket, one waiting at each of the four
/// levels of precedence, and two at the innermost.
const STACK: usize = 4 * (DEEPEST + 1) + 2;

#[derive(Debug, Clone, Copy, PartialEq)]
enum Token<'a> {
    Number(f64),
    Name(&'a str),
    And,
    Or,
    Not,
    Minus,
    Open,
    Close,
    Compare(Compare),
}

/// Parses a condition; see the module's notes. An empty or blank one always holds.
///
/// # Errors
///
/// A [`Mistake`] for text that is not a condition: a character none can have, a number that is
/// not one, something missing or left over, a bracket not closed.
pub fn parse(text: &str) -> Result<Condition, Mistake> {
    let tokens = tokenize(text)?;
    if tokens.is_empty() {
        return Ok(Condition { root: None });
    }
    let mut parser = Parser { tokens: &tokens, next: 0, end: text.len(), depth: 0 };
    let root = parser.or()?;
    if let Some(&(token, at)) = parser.tokens.get(parser.next) {
        return Err(Mistake {
            message: format!(
                "{} is left over: join one condition to another with && or ||",
                shown(token)
            ),
            at,
        });
    }
    Ok(Condition { root: Some(root) })
}

fn tokenize(text: &str) -> Result<Vec<(Token<'_>, usize)>, Mistake> {
    let bytes = text.as_bytes();
    let mut out = Vec::new();
    let mut at = 0;
    while at < bytes.len() {
        let c = bytes[at];
        if c.is_ascii_whitespace() {
            at += 1;
            continue;
        }
        if c.is_ascii_digit() || (c == b'.' && bytes.get(at + 1).is_some_and(u8::is_ascii_digit)) {
            let start = at;
            while at < bytes.len() && (bytes[at].is_ascii_digit() || bytes[at] == b'.') {
                at += 1;
            }
            let written = &text[start..at];
            let value = written.parse::<f64>().map_err(|_| Mistake {
                message: format!("{written} is not a number"),
                at: start,
            })?;
            out.push((Token::Number(value), start));
            continue;
        }
        if c.is_ascii_alphabetic() || c == b'_' {
            let start = at;
            while at < bytes.len()
                && (bytes[at].is_ascii_alphanumeric() || bytes[at] == b'_' || bytes[at] == b'.')
            {
                at += 1;
            }
            let name = &text[start..at];
            if name.ends_with('.') || name.contains("..") {
                return Err(Mistake {
                    message: format!("{name} is not a field: a name follows each dot"),
                    at: start,
                });
            }
            out.push((Token::Name(name), start));
            continue;
        }
        let two = bytes.get(at..at + 2);
        let (token, length) = match (c, two) {
            (_, Some(b"&&")) => (Token::And, 2),
            (_, Some(b"||")) => (Token::Or, 2),
            (_, Some(b"<=")) => (Token::Compare(Compare::LessOrEqual), 2),
            (_, Some(b">=")) => (Token::Compare(Compare::GreaterOrEqual), 2),
            (_, Some(b"==")) => (Token::Compare(Compare::Equal), 2),
            (_, Some(b"!=")) => (Token::Compare(Compare::NotEqual), 2),
            (b'<', _) => (Token::Compare(Compare::Less), 1),
            (b'>', _) => (Token::Compare(Compare::Greater), 1),
            (b'!', _) => (Token::Not, 1),
            (b'-', _) => (Token::Minus, 1),
            (b'(', _) => (Token::Open, 1),
            (b')', _) => (Token::Close, 1),
            (b'&' | b'|' | b'=', _) => {
                let c = c as char;
                return Err(Mistake {
                    message: format!("{c} alone is not something a condition says: write {c}{c}"),
                    at,
                });
            }
            _ => {
                let shown = text[at..].chars().next().unwrap_or('?');
                return Err(Mistake {
                    message: format!("A condition cannot have {shown} in it"),
                    at,
                });
            }
        };
        out.push((token, at));
        at += length;
    }
    Ok(out)
}

fn shown(token: Token<'_>) -> String {
    match token {
        Token::Number(value) => value.to_string(),
        Token::Name(name) => name.to_owned(),
        Token::And => "&&".to_owned(),
        Token::Or => "||".to_owned(),
        Token::Not => "!".to_owned(),
        Token::Minus => "-".to_owned(),
        Token::Open => "(".to_owned(),
        Token::Close => ")".to_owned(),
        Token::Compare(compare) => compare.text().to_owned(),
    }
}

struct Parser<'t, 'a> {
    tokens: &'t [(Token<'a>, usize)],
    next: usize,
    end: usize,
    depth: usize,
}

impl<'a> Parser<'_, 'a> {
    fn peek(&self) -> Option<Token<'a>> {
        self.tokens.get(self.next).map(|&(token, _)| token)
    }

    fn at(&self) -> usize {
        self.tokens.get(self.next).map_or(self.end, |&(_, at)| at)
    }

    fn deeper(&mut self) -> Result<(), Mistake> {
        self.depth += 1;
        if self.depth > DEEPEST {
            return Err(Mistake {
                message: format!("A condition goes no more than {DEEPEST} deep"),
                at: self.at(),
            });
        }
        Ok(())
    }

    fn or(&mut self) -> Result<Node, Mistake> {
        let mut left = self.and()?;
        while self.peek() == Some(Token::Or) {
            let at = left.at;
            self.next += 1;
            let right = self.and()?;
            left = Node { part: Part::Or(Box::new(left), Box::new(right)), at };
        }
        Ok(left)
    }

    fn and(&mut self) -> Result<Node, Mistake> {
        let mut left = self.equality()?;
        while self.peek() == Some(Token::And) {
            let at = left.at;
            self.next += 1;
            let right = self.equality()?;
            left = Node { part: Part::And(Box::new(left), Box::new(right)), at };
        }
        Ok(left)
    }

    fn equality(&mut self) -> Result<Node, Mistake> {
        let mut left = self.order()?;
        while let Some(Token::Compare(compare @ (Compare::Equal | Compare::NotEqual))) = self.peek()
        {
            let at = left.at;
            self.next += 1;
            let right = self.order()?;
            left = Node { part: Part::Compare(compare, Box::new(left), Box::new(right)), at };
        }
        Ok(left)
    }

    fn order(&mut self) -> Result<Node, Mistake> {
        let mut left = self.unary()?;
        while let Some(Token::Compare(
            compare @ (Compare::Less
            | Compare::LessOrEqual
            | Compare::Greater
            | Compare::GreaterOrEqual),
        )) = self.peek()
        {
            let at = left.at;
            self.next += 1;
            let right = self.unary()?;
            left = Node { part: Part::Compare(compare, Box::new(left), Box::new(right)), at };
        }
        Ok(left)
    }

    fn unary(&mut self) -> Result<Node, Mistake> {
        let at = self.at();
        match self.peek() {
            Some(Token::Not) => {
                self.next += 1;
                self.deeper()?;
                let inner = self.unary()?;
                self.depth -= 1;
                Ok(Node { part: Part::Not(Box::new(inner)), at })
            }
            Some(Token::Minus) => {
                self.next += 1;
                self.deeper()?;
                let inner = self.unary()?;
                self.depth -= 1;
                Ok(Node { part: Part::Negate(Box::new(inner)), at })
            }
            _ => self.value(),
        }
    }

    fn value(&mut self) -> Result<Node, Mistake> {
        let at = self.at();
        let Some(token) = self.peek() else {
            return Err(Mistake {
                message: "Something to compare is missing at the end".to_owned(),
                at,
            });
        };
        self.next += 1;
        match token {
            Token::Number(value) => Ok(Node { part: Part::Number(value), at }),
            Token::Name("true") => Ok(Node { part: Part::Bool(true), at }),
            Token::Name("false") => Ok(Node { part: Part::Bool(false), at }),
            Token::Name(name) if !name.contains('.') => Err(Mistake {
                message: format!(
                    "{name} is not a field: a field is a component's name and its own, as Movement.Speed"
                ),
                at,
            }),
            Token::Name(name) => Ok(Node { part: Part::Field(name.to_owned()), at }),
            Token::Open => {
                self.deeper()?;
                let inner = self.or()?;
                self.depth -= 1;
                if self.peek() != Some(Token::Close) {
                    return Err(Mistake {
                        message: "A bracket is opened here and never closed".to_owned(),
                        at,
                    });
                }
                self.next += 1;
                Ok(inner)
            }
            other => Err(Mistake { message: format!("{} cannot start a value", shown(other)), at }),
        }
    }
}

impl Condition {
    /// Whether it always holds: it says nothing.
    pub fn always(&self) -> bool {
        self.root.is_none()
    }

    /// Each field it reads, as written, in the order it reads them, once each.
    pub fn fields(&self) -> Vec<String> {
        let mut out = Vec::new();
        if let Some(root) = &self.root {
            collect(root, &mut out);
        }
        out
    }

    /// Holds it to its fields' kinds, each said by `kind_of` — or why there is no such field.
    ///
    /// # Errors
    ///
    /// A [`Mistake`] for a field `kind_of` refuses, said as it says it, or for a value of the wrong
    /// kind: a number where something true or false goes, or the other way round.
    pub fn check(
        &self,
        kind_of: &mut dyn FnMut(&str) -> Result<Kind, String>,
    ) -> Result<(), Mistake> {
        let Some(root) = &self.root else {
            return Ok(());
        };
        match kind(root, kind_of)? {
            Kind::Bool => Ok(()),
            Kind::Number => Err(Mistake {
                message: "A condition is true or false, and this is a number: compare it with something, as Movement.Speed > 0.1".to_owned(),
                at: root.at,
            }),
        }
    }

    /// The steps a frame runs. Check it first: a condition of the wrong kinds runs, but says
    /// nothing sensible.
    ///
    /// # Errors
    ///
    /// A [`Mistake`] for one that reads more fields than a program can name.
    pub fn compile(&self) -> Result<Program, Mistake> {
        let mut program = Program::default();
        if let Some(root) = &self.root {
            emit(root, &mut program)?;
        }
        Ok(program)
    }
}

fn collect(node: &Node, out: &mut Vec<String>) {
    match &node.part {
        Part::Field(name) => {
            if !out.contains(name) {
                out.push(name.clone());
            }
        }
        Part::Not(inner) | Part::Negate(inner) => collect(inner, out),
        Part::And(left, right) | Part::Or(left, right) | Part::Compare(_, left, right) => {
            collect(left, out);
            collect(right, out);
        }
        Part::Number(_) | Part::Bool(_) => {}
    }
}

fn kind(
    node: &Node,
    kind_of: &mut dyn FnMut(&str) -> Result<Kind, String>,
) -> Result<Kind, Mistake> {
    let wanting = |node: &Node, want: Kind, got: Kind, what: &str| -> Result<(), Mistake> {
        if want == got {
            return Ok(());
        }
        Err(Mistake {
            message: format!("{what} takes {}, and this is {}", want.said(), got.said()),
            at: node.at,
        })
    };
    match &node.part {
        Part::Number(_) => Ok(Kind::Number),
        Part::Bool(_) => Ok(Kind::Bool),
        Part::Field(name) => kind_of(name).map_err(|message| Mistake { message, at: node.at }),
        Part::Not(inner) => {
            let got = kind(inner, kind_of)?;
            wanting(inner, Kind::Bool, got, "!")?;
            Ok(Kind::Bool)
        }
        Part::Negate(inner) => {
            let got = kind(inner, kind_of)?;
            wanting(inner, Kind::Number, got, "-")?;
            Ok(Kind::Number)
        }
        Part::And(left, right) | Part::Or(left, right) => {
            let what = if matches!(node.part, Part::And(..)) { "&&" } else { "||" };
            let got = kind(left, kind_of)?;
            wanting(left, Kind::Bool, got, what)?;
            let got = kind(right, kind_of)?;
            wanting(right, Kind::Bool, got, what)?;
            Ok(Kind::Bool)
        }
        Part::Compare(compare, left, right) => {
            let first = kind(left, kind_of)?;
            let second = kind(right, kind_of)?;
            match compare {
                Compare::Equal | Compare::NotEqual => {
                    if first != second {
                        return Err(Mistake {
                            message: format!(
                                "{} compares two of a kind, and this is {} against {}",
                                compare.text(),
                                first.said(),
                                second.said()
                            ),
                            at: node.at,
                        });
                    }
                }
                _ => {
                    wanting(left, Kind::Number, first, compare.text())?;
                    wanting(right, Kind::Number, second, compare.text())?;
                }
            }
            Ok(Kind::Bool)
        }
    }
}

fn emit(node: &Node, program: &mut Program) -> Result<(), Mistake> {
    match &node.part {
        Part::Number(value) => program.steps.push(Step::Number(*value)),
        Part::Bool(value) => program.steps.push(Step::Number(if *value { 1.0 } else { 0.0 })),
        Part::Field(name) => {
            let slot = match program.fields.iter().position(|field| field == name) {
                Some(slot) => slot,
                None => {
                    if program.fields.len() >= MOST_FIELDS {
                        return Err(Mistake {
                            message: format!("A condition reads no more than {MOST_FIELDS} fields"),
                            at: node.at,
                        });
                    }
                    program.fields.push(name.clone());
                    program.fields.len() - 1
                }
            };
            program.steps.push(Step::Field(slot as u16));
        }
        Part::Not(inner) => {
            emit(inner, program)?;
            program.steps.push(Step::Not);
        }
        Part::Negate(inner) => {
            emit(inner, program)?;
            program.steps.push(Step::Negate);
        }
        Part::And(left, right) => {
            emit(left, program)?;
            emit(right, program)?;
            program.steps.push(Step::And);
        }
        Part::Or(left, right) => {
            emit(left, program)?;
            emit(right, program)?;
            program.steps.push(Step::Or);
        }
        Part::Compare(compare, left, right) => {
            emit(left, program)?;
            emit(right, program)?;
            program.steps.push(Step::Compare(*compare));
        }
    }
    Ok(())
}

impl Program {
    /// The fields it reads, by the numbers its steps name them by.
    pub fn fields(&self) -> &[String] {
        &self.fields
    }

    /// Whether it always holds: it has no steps.
    pub fn always(&self) -> bool {
        self.steps.is_empty()
    }

    /// Runs it, reading each field it names by its number with `read` — true or false as 1 and 0
    /// — or false at once for a field `read` cannot read.
    pub fn holds(&self, read: &mut dyn FnMut(usize) -> Option<f64>) -> bool {
        if self.steps.is_empty() {
            return true;
        }
        let mut stack = [0.0f64; STACK];
        let mut top = 0usize;
        for step in &self.steps {
            match *step {
                Step::Number(value) => {
                    if top == stack.len() {
                        return false;
                    }
                    stack[top] = value;
                    top += 1;
                }
                Step::Field(slot) => {
                    let Some(value) = read(usize::from(slot)) else {
                        return false;
                    };
                    if top == stack.len() {
                        return false;
                    }
                    stack[top] = value;
                    top += 1;
                }
                Step::Not | Step::Negate => {
                    let Some(value) = top.checked_sub(1).map(|at| &mut stack[at]) else {
                        return false;
                    };
                    *value = if matches!(step, Step::Not) { truth(*value == 0.0) } else { -*value };
                }
                Step::And | Step::Or | Step::Compare(_) => {
                    if top < 2 {
                        return false;
                    }
                    let (left, right) = (stack[top - 2], stack[top - 1]);
                    top -= 1;
                    stack[top - 1] = match *step {
                        Step::And => truth(left != 0.0 && right != 0.0),
                        Step::Or => truth(left != 0.0 || right != 0.0),
                        Step::Compare(compare) => truth(compare.holds(left, right)),
                        _ => unreachable!(),
                    };
                }
            }
        }
        top == 1 && stack[0] != 0.0
    }
}

fn truth(value: bool) -> f64 {
    if value { 1.0 } else { 0.0 }
}

#[cfg(test)]
mod tests;
