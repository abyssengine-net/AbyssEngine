//! The relay's link to its service, the engine's backend: a TCP port the service connects to, lines
//! of text each way. The relay asks whether it may carry a project's games, and says each game that
//! opens and closes and the bytes each project's games passed; the service answers each ask, and may
//! change an answer at any time.
//!
//! | Line | Sent by | Says |
//! | --- | --- | --- |
//! | `hello 1` | the relay, as the service connects | the link's version |
//! | `ask <project>` | the relay | whether it may carry the project's games |
//! | `opened <code> <project> <key>` | the relay | a game opened, its host given the key; each one open, as the service connects |
//! | `ready` | the relay, as the service connects | the games open and the asks unanswered are all said: a game the service had that was not said ended |
//! | `closed <code>` | the relay | the game ended |
//! | `usage <project> <bytes>` | the relay, about once a minute | the bytes the project's games passed since it last said |
//! | `allow <project>`, `unknown <project>`, `over <project>` | the service | its answer for a project |
//!
//! A project is written as its UUID is, a key as 32 hexadecimal digits, each line ended by `\n`. Only
//! the service may reach the port: what it is told gives each host's key away, and what it answers
//! decides whose games are carried.

use std::io::{self, ErrorKind, Read, Write};
use std::net::{SocketAddr, TcpListener, TcpStream};
use std::time::{Duration, Instant};

use abyss_net::relay::{Answer, Project, Relay, Report};

/// The link's version, said as the service connects.
pub const VERSION: u32 = 1;

/// The longest line the service may send: far more than an answer is.
const LONGEST_LINE: usize = 256;

/// How many bytes the relay holds unsent to a service before it takes the service as stuck.
const MOST_UNSENT: usize = 4 * 1024 * 1024;

/// The relay's side of its link to its service: the port the service connects to, and the
/// connection, the newest one taking the place of the one before.
#[derive(Debug)]
pub struct Service {
    listener: TcpListener,
    link: Option<Link>,
    last_usage: Instant,
    /// How often the usage is said.
    pub(crate) usage_every: Duration,
}

/// A service's connection: what it sent that is not a whole line yet, and what is unsent to it.
#[derive(Debug)]
struct Link {
    stream: TcpStream,
    heard: Vec<u8>,
    unsent: Vec<u8>,
}

impl Service {
    /// A service's port at `address`.
    ///
    /// # Errors
    ///
    /// The system's, where it will not give the address.
    pub fn bind(address: SocketAddr) -> io::Result<Self> {
        let listener = TcpListener::bind(address)?;
        listener.set_nonblocking(true)?;
        Ok(Self {
            listener,
            link: None,
            last_usage: Instant::now(),
            usage_every: Duration::from_secs(60),
        })
    }

    /// Where it listens.
    ///
    /// # Errors
    ///
    /// The system's.
    pub fn local_addr(&self) -> io::Result<SocketAddr> {
        self.listener.local_addr()
    }

    /// Whether a service is connected.
    #[must_use]
    pub fn connected(&self) -> bool {
        self.link.is_some()
    }

    /// Takes a service that connects, telling it the games open and asking it again what it was
    /// asked; tells it what `relay` reports, and its usage when it is due; hands the relay each
    /// answer that came. What happens while no service is connected is not told, but asked again
    /// and counted on until one is.
    pub fn pump(&mut self, relay: &mut Relay) {
        loop {
            match self.listener.accept() {
                Ok((stream, from)) => {
                    if stream.set_nonblocking(true).is_err() {
                        continue;
                    }
                    let _ = stream.set_nodelay(true);
                    let mut link = Link { stream, heard: Vec::new(), unsent: Vec::new() };
                    link.say(format_args!("hello {VERSION}"));
                    for opened in relay.open_games() {
                        link.report(opened);
                    }
                    for project in relay.unanswered() {
                        link.report(Report::Ask(project));
                    }
                    link.say(format_args!("ready"));
                    if self.link.replace(link).is_some() {
                        log::warn!("the service connected again, from {from}");
                    } else {
                        log::info!("the service connected from {from}");
                    }
                }
                Err(error) if error.kind() == ErrorKind::WouldBlock => break,
                Err(error) => {
                    log::warn!("the service's connection could not be taken: {error}");
                    break;
                }
            }
        }
        let Some(link) = &mut self.link else {
            relay.take_reports().for_each(drop);
            return;
        };
        for report in relay.take_reports() {
            link.report(report);
        }
        if self.last_usage.elapsed() >= self.usage_every {
            self.last_usage = Instant::now();
            for (project, bytes) in relay.take_usage() {
                link.say(format_args!("usage {project} {bytes}"));
            }
        }
        if !link.read(relay) || !link.flush() {
            self.link = None;
            log::warn!("the service's connection was lost");
        }
    }
}

impl Link {
    /// Holds `line` to send.
    fn say(&mut self, line: std::fmt::Arguments<'_>) {
        let _ = writeln!(self.unsent, "{line}");
    }

    fn report(&mut self, report: Report) {
        match report {
            Report::Ask(project) => self.say(format_args!("ask {project}")),
            Report::Opened { code, project, key } => {
                self.say(format_args!("opened {code} {project} {key}"));
            }
            Report::Closed(code) => self.say(format_args!("closed {code}")),
        }
    }

    /// Hands `relay` each answer that came; false where the connection closed, failed, or sent a
    /// line longer than any answer.
    fn read(&mut self, relay: &mut Relay) -> bool {
        let mut buffer = [0u8; 1024];
        loop {
            match self.stream.read(&mut buffer) {
                Ok(0) => return false,
                Ok(length) => self.heard.extend_from_slice(&buffer[..length]),
                Err(error) if error.kind() == ErrorKind::WouldBlock => break,
                Err(error) if error.kind() == ErrorKind::Interrupted => {}
                Err(_) => return false,
            }
        }
        while let Some(end) = self.heard.iter().position(|byte| *byte == b'\n') {
            let line: Vec<u8> = self.heard.drain(..=end).collect();
            if let Ok(line) = std::str::from_utf8(&line) {
                answered(line.trim_end(), relay);
            }
        }
        self.heard.len() <= LONGEST_LINE
    }

    /// Writes what is unsent, as much as the system takes now; false where the connection failed,
    /// or holds more unsent than it may.
    fn flush(&mut self) -> bool {
        while !self.unsent.is_empty() {
            match self.stream.write(&self.unsent) {
                Ok(0) => return false,
                Ok(written) => {
                    self.unsent.drain(..written);
                }
                Err(error) if error.kind() == ErrorKind::WouldBlock => break,
                Err(error) if error.kind() == ErrorKind::Interrupted => {}
                Err(_) => return false,
            }
        }
        self.unsent.len() <= MOST_UNSENT
    }
}

/// Hands `relay` the answer `line` gives; nothing for a line that is none.
fn answered(line: &str, relay: &mut Relay) {
    let mut words = line.split(' ');
    let answer = match words.next() {
        Some("allow") => Answer::Allowed,
        Some("unknown") => Answer::Unknown,
        Some("over") => Answer::OverAllowance,
        _ => return,
    };
    if let (Some(project), None) = (words.next().and_then(Project::parse), words.next()) {
        relay.answer(project, answer);
    }
}
