//! The profile's records, as the host takes them: each a kind (u8), its body's length in bytes
//! (u32) and its body, numbers little-endian. A record names what it times by number; the names are
//! told once, in a names record before the first record that uses them, and a new session (each
//! time recording starts) forgets them. The host's own records are written by the host, in the same
//! form with names of their own, and passed on as they are.

use std::collections::{HashMap, VecDeque};

use crate::error::{AbyssError, AbyssResult};

/// How many records wait for the host before the oldest are let go: a few seconds of frames
/// nobody took. Names and the start of the session stay, as every record after them needs them.
pub const KEPT: usize = 4096;

/// The bytes before each record's body: its kind and its body's length.
pub const HEADER: usize = 5;

/// What each record is: its first byte.
pub mod kind {
    /// A session starts: everything told before is let go, names with it. Body: the session's
    /// number (u32).
    pub const STARTED: u8 = 1;
    /// Names the engine's records give by number. Body: the first one's number (u32), how many
    /// (u32), then each as its length in bytes (u16) and its UTF-8.
    pub const NAMES: u8 = 2;
    /// A frame of the main thread's, once the next has started. Body: its number (u64), when it
    /// started from the session's start, how long it took, how long the host's frame took and its
    /// fixed steps together (u64 nanoseconds each), how many fixed steps (u32); its main schedules
    /// (u16 count, then each name and nanoseconds, u32 and u64); then Bevy's systems that ran in it
    /// (u32 count, then each its name, the schedule it ran under (a main schedule's name, or
    /// `EXTRACT`'s), the nanoseconds its runs took and of those its own, without systems it ran on
    /// the same thread, and how many runs: u32, u32, u64, u64, u32).
    pub const FRAME: u8 = 3;
    /// The render thread's drawing of a frame, once finished. Body: the frame it draws (u64), when
    /// it started and how long it took (u64 nanoseconds each); its parts (u8 count, then each name
    /// and nanoseconds, u32 and u64); then the render world's systems that ran in it (u32 count,
    /// then each its name, the part it ran in, nanoseconds, its own nanoseconds and runs: u32, u8,
    /// u64, u64, u32).
    pub const RENDER: u8 = 4;
    /// Names the host's records give by number, as [`NAMES`] for the engine's. Written by the host.
    pub const HOST_NAMES: u8 = 5;
    /// The host's side of a frame. Written by the host.
    pub const HOST: u8 = 6;
    /// What the device the world draws with can tell of the GPU, once it is known, at the start of
    /// each session. Body: flags (u8: 1 its time is read, 2 what each pass drew is counted), and
    /// the name of its backend (u32), such as Vulkan.
    pub const GPU_ABOUT: u8 = 7;
    /// The GPU's time over the drawing of a frame, measured a few frames after, while the host asks
    /// for it. Body: the frame drawn (u64, as [`RENDER`]'s), then its spans (u16 count), each after
    /// any it is in: the span it is in (u16 place among them, `u16::MAX` none), its name and its
    /// detail (u32 each, `u32::MAX` none), flags (u8: 1 a camera's, which its passes are in, named
    /// for what it is and its detail the camera's name; 2 its triangles are counted), its GPU time
    /// in nanoseconds and the triangles it drew (u64 each).
    pub const GPU: u8 = 8;
}

/// What [`super::take`] took: how many bytes it wrote, and how long the next record left is, zero
/// where none is left. A next record longer than the space given needs more to be taken at all.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct Taken {
    /// How many bytes were written.
    pub written: usize,
    /// How long the next record left is, header and all; zero where none is.
    pub next: usize,
}

/// A record's body as it is written.
#[derive(Default)]
pub(crate) struct Body(Vec<u8>);

impl Body {
    pub(crate) fn u8(&mut self, value: u8) {
        self.0.push(value);
    }

    pub(crate) fn u16(&mut self, value: u16) {
        self.0.extend_from_slice(&value.to_le_bytes());
    }

    pub(crate) fn u32(&mut self, value: u32) {
        self.0.extend_from_slice(&value.to_le_bytes());
    }

    pub(crate) fn u64(&mut self, value: u64) {
        self.0.extend_from_slice(&value.to_le_bytes());
    }
}

/// A record waiting for the host: its kind, and its bytes, header and all.
pub(super) struct Record {
    kind: u8,
    bytes: Vec<u8>,
}

/// The records the host wrote, if all of them are whole records of its kinds.
pub(super) fn host_records(mut bytes: &[u8]) -> AbyssResult<Vec<Record>> {
    let invalid = |why: String| Err(AbyssError::InvalidProfile(why));
    let mut records = Vec::new();
    while let Some((&kind, rest)) = bytes.split_first() {
        if !matches!(kind, kind::HOST_NAMES | kind::HOST) {
            return invalid(format!("a record of kind {kind}, which is not one of the host's"));
        }
        let Some((length, rest)) = rest.split_first_chunk::<4>() else {
            return invalid("a record's length cut short".into());
        };
        let length = u32::from_le_bytes(*length) as usize;
        if rest.len() < length {
            return invalid(format!("a record of {length} bytes with {} left", rest.len()));
        }
        let (body, rest) = rest.split_at(length);
        records.push(Record::new(kind, body));
        bytes = rest;
    }
    Ok(records)
}

impl Record {
    fn new(kind: u8, body: &[u8]) -> Self {
        let mut bytes = Vec::with_capacity(HEADER + body.len());
        bytes.push(kind);
        bytes.extend_from_slice(&(body.len() as u32).to_le_bytes());
        bytes.extend_from_slice(body);
        Self { kind, bytes }
    }

    /// Whether every record after it may need it: the session's start, names, and what the GPU can
    /// tell.
    fn needed(&self) -> bool {
        matches!(self.kind, kind::STARTED | kind::NAMES | kind::HOST_NAMES | kind::GPU_ABOUT)
    }
}

/// The records told and not taken, and the engine's names given so far this session.
#[derive(Default)]
pub(super) struct Stream {
    records: VecDeque<Record>,
    names: HashMap<String, u32>,
    /// Names given a number and not told yet, the first of them numbered `names.len() - fresh.len()`.
    fresh: Vec<String>,
}

impl Stream {
    /// Starts session `session`: what was waiting is let go, and the names with it.
    pub(super) fn restart(&mut self, session: u32) {
        self.records.clear();
        self.names.clear();
        self.fresh.clear();
        self.records.push_back(Record::new(kind::STARTED, &session.to_le_bytes()));
    }

    /// `name`'s number, given it the first time; told before the next record.
    pub(super) fn name(&mut self, name: &str) -> u32 {
        if let Some(&number) = self.names.get(name) {
            return number;
        }
        let number = self.names.len() as u32;
        self.names.insert(name.to_owned(), number);
        self.fresh.push(name.to_owned());
        number
    }

    /// Tells a record of the engine's, the names it gives told first.
    pub(super) fn push(&mut self, kind: u8, body: &Body) {
        self.tell_names();
        self.keep(Record::new(kind, &body.0));
    }

    /// Passes on records the host wrote, read by [`host_records`].
    pub(super) fn push_host(&mut self, records: Vec<Record>) {
        for record in records {
            self.keep(record);
        }
    }

    /// Takes as many whole records as fit in `into`, oldest first.
    pub(super) fn take(&mut self, into: &mut [u8]) -> Taken {
        let mut written = 0;
        while let Some(record) = self.records.front() {
            let length = record.bytes.len();
            if written + length > into.len() {
                return Taken { written, next: length };
            }
            into[written..written + length].copy_from_slice(&record.bytes);
            written += length;
            self.records.pop_front();
        }
        Taken { written, next: 0 }
    }

    fn tell_names(&mut self) {
        if self.fresh.is_empty() {
            return;
        }
        let mut body = Body::default();
        body.u32((self.names.len() - self.fresh.len()) as u32);
        body.u32(self.fresh.len() as u32);
        for name in self.fresh.drain(..) {
            // A name past what a u16 counts is cut at a character's edge; none of Bevy's is near.
            let mut end = name.len().min(usize::from(u16::MAX));
            while !name.is_char_boundary(end) {
                end -= 1;
            }
            body.u16(end as u16);
            body.0.extend_from_slice(&name.as_bytes()[..end]);
        }
        self.keep(Record::new(kind::NAMES, &body.0));
    }

    /// Keeps a record, letting go of the oldest one every later record can do without once more
    /// than [`KEPT`] wait.
    fn keep(&mut self, record: Record) {
        self.records.push_back(record);
        if self.records.len() > KEPT
            && let Some(oldest) = self.records.iter().position(|record| !record.needed())
        {
            self.records.remove(oldest);
        }
    }
}
