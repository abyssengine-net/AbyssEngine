//! Numbers written in as few bits as they need, and read back: what a snapshot of a game's state is
//! packed with.
//!
//! A [`BitWriter`] packs values one after another with no gaps between them, each in the bits it is
//! given, low bits first, into bytes filled from their lowest bit; a [`BitReader`] reads them back
//! in the same order and the same widths. A number whose size varies, such as an entity's number
//! or a count, is written in groups of [`VARINT_GROUP`] bits, each followed by a bit saying whether
//! another group follows, so a small one takes a few bits and a large one no more than it must.

/// How many bits of a number each group of a variable-length number carries.
pub const VARINT_GROUP: u32 = 7;

/// Packs values into bits.
#[derive(Debug, Default, Clone)]
pub struct BitWriter {
    bytes: Vec<u8>,
    /// Bits written but not yet a whole byte, low first.
    pending: u64,
    /// How many of `pending` are written.
    count: u32,
}

impl BitWriter {
    /// A writer with nothing written.
    #[must_use]
    pub fn new() -> Self {
        Self::default()
    }

    /// Writes the low `bits` bits of `value`, 0 to 64 of them; any higher are left out.
    pub fn bits(&mut self, value: u64, bits: u32) {
        debug_assert!(bits <= 64);
        if bits == 0 {
            return;
        }
        let value = if bits == 64 { value } else { value & ((1 << bits) - 1) };
        // In two halves where the pending bits and these would not fit one u64.
        let room = 64 - self.count;
        if bits > room {
            self.pending |= value << self.count;
            self.count = 64;
            self.flush();
            let rest = value >> room;
            self.pending |= rest << self.count;
            self.count += bits - room;
        } else {
            if bits == 64 {
                self.pending = value;
            } else {
                self.pending |= value << self.count;
            }
            self.count += bits;
        }
        self.flush();
    }

    /// Writes `value` as one bit.
    pub fn bool(&mut self, value: bool) {
        self.bits(u64::from(value), 1);
    }

    /// Writes `value` in as many groups of [`VARINT_GROUP`] bits as it needs, at least one.
    pub fn varint(&mut self, mut value: u64) {
        loop {
            let group = value & ((1 << VARINT_GROUP) - 1);
            value >>= VARINT_GROUP;
            self.bits(group, VARINT_GROUP);
            self.bool(value != 0);
            if value == 0 {
                return;
            }
        }
    }

    /// Writes `value`'s 32 bits.
    pub fn f32(&mut self, value: f32) {
        self.bits(u64::from(value.to_bits()), 32);
    }

    /// Writes `bytes`, each in eight bits.
    pub fn bytes(&mut self, bytes: &[u8]) {
        for &byte in bytes {
            self.bits(u64::from(byte), 8);
        }
    }

    /// How many bits are written.
    #[must_use]
    pub fn len_bits(&self) -> usize {
        self.bytes.len() * 8 + self.count as usize
    }

    /// The bytes written, the last one filled with zeros past what was written.
    #[must_use]
    pub fn finish(mut self) -> Vec<u8> {
        while self.count > 0 {
            self.bytes.push(self.pending as u8);
            self.pending >>= 8;
            self.count = self.count.saturating_sub(8);
        }
        self.bytes
    }

    /// Moves each whole byte of `pending` to `bytes`.
    fn flush(&mut self) {
        while self.count >= 8 {
            self.bytes.push(self.pending as u8);
            self.pending >>= 8;
            self.count -= 8;
        }
    }
}

/// Reads back what a [`BitWriter`] packed, in the same order and widths; each read is nothing past
/// the end.
#[derive(Debug, Clone)]
pub struct BitReader<'a> {
    bytes: &'a [u8],
    /// The next bit to read, counted from the first byte's lowest.
    at: usize,
}

impl<'a> BitReader<'a> {
    /// A reader at the start of `bytes`.
    #[must_use]
    pub fn new(bytes: &'a [u8]) -> Self {
        Self { bytes, at: 0 }
    }

    /// The next `bits` bits, 0 to 64 of them, as the low bits of a number.
    pub fn bits(&mut self, bits: u32) -> Option<u64> {
        debug_assert!(bits <= 64);
        if self.at + bits as usize > self.bytes.len() * 8 {
            return None;
        }
        let mut value = 0u64;
        let mut read = 0;
        while read < bits {
            let byte = self.bytes[self.at / 8];
            let offset = (self.at % 8) as u32;
            let take = (8 - offset).min(bits - read);
            let part = (u64::from(byte) >> offset) & ((1 << take) - 1);
            value |= part << read;
            read += take;
            self.at += take as usize;
        }
        Some(value)
    }

    /// The next bit.
    pub fn bool(&mut self) -> Option<bool> {
        Some(self.bits(1)? != 0)
    }

    /// The next variable-length number; nothing for one longer than 64 bits.
    pub fn varint(&mut self) -> Option<u64> {
        let mut value = 0u64;
        let mut shift = 0;
        loop {
            let group = self.bits(VARINT_GROUP)?;
            // A group past the 64th bit, or one whose bits run past it, is no number of 64 bits.
            if shift >= 64 || (shift + VARINT_GROUP > 64 && group >> (64 - shift) != 0) {
                return None;
            }
            value |= group << shift;
            shift += VARINT_GROUP;
            if !self.bool()? {
                return Some(value);
            }
        }
    }

    /// The next 32 bits as an `f32`.
    pub fn f32(&mut self) -> Option<f32> {
        Some(f32::from_bits(self.bits(32)? as u32))
    }

    /// The next `count` bytes.
    pub fn bytes(&mut self, count: usize) -> Option<Vec<u8>> {
        if self.at + count * 8 > self.bytes.len() * 8 {
            return None;
        }
        (0..count).map(|_| self.bits(8).map(|byte| byte as u8)).collect()
    }

    /// How many bits are left; the last byte's padding among them.
    #[must_use]
    pub fn remaining_bits(&self) -> usize {
        self.bytes.len() * 8 - self.at
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// What is written in any widths is read back the same, across bytes and across the writer's
    /// own 64 bits; a number takes as few groups as it needs.
    #[test]
    fn what_is_written_is_read_back() {
        let mut writer = BitWriter::new();
        writer.bool(true);
        writer.bits(5, 3);
        writer.bits(u64::MAX, 64);
        writer.bits(0x1234_5678_9ABC, 47);
        writer.varint(0);
        writer.varint(127);
        writer.varint(128);
        writer.varint(u64::MAX);
        writer.f32(-1.5);
        writer.bytes(b"hi");
        writer.bits(0, 0);
        let bits = writer.len_bits();
        assert_eq!(bits, 1 + 3 + 64 + 47 + 8 + 8 + 16 + 80 + 32 + 16);
        let bytes = writer.finish();
        assert_eq!(bytes.len(), bits.div_ceil(8));

        let mut reader = BitReader::new(&bytes);
        assert_eq!(reader.bool(), Some(true));
        assert_eq!(reader.bits(3), Some(5));
        assert_eq!(reader.bits(64), Some(u64::MAX));
        assert_eq!(reader.bits(47), Some(0x1234_5678_9ABC));
        assert_eq!(reader.varint(), Some(0));
        assert_eq!(reader.varint(), Some(127));
        assert_eq!(reader.varint(), Some(128));
        assert_eq!(reader.varint(), Some(u64::MAX));
        assert_eq!(reader.f32(), Some(-1.5));
        assert_eq!(reader.bytes(2).as_deref(), Some(&b"hi"[..]));
        assert!(reader.remaining_bits() < 8);
        assert_eq!(reader.bits(8), None);
    }

    /// Reading past the end is nothing, and so is a number of more than 64 bits.
    #[test]
    fn what_is_not_there_is_nothing() {
        assert_eq!(BitReader::new(&[]).bool(), None);
        assert_eq!(BitReader::new(&[0xFF]).varint(), None);
        assert_eq!(BitReader::new(&[1]).bytes(2), None);
        let mut long = BitWriter::new();
        for _ in 0..10 {
            long.bits(0x7F, 7);
            long.bool(true);
        }
        long.bits(1, 8);
        assert_eq!(BitReader::new(&long.finish()).varint(), None);
    }
}
