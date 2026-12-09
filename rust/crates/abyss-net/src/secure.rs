//! What keeps a connection's datagrams private and its own: each way sealed with a key of its own,
//! and a datagram someone sends again dropped.
//!
//! # Keys
//!
//! A connection has two keys, one each way, for ChaCha20-Poly1305 (RustCrypto's
//! `chacha20poly1305`), which encrypts what a datagram carries and signs it with its header, so a
//! datagram changed by a byte, or sealed with another key, is dropped unread. No other connection
//! has them: a server open to anyone agrees them with each player by X25519 (`x25519-dalek`), and
//! one that takes players with a connect token has them from the token ([`crate::token`]).
//!
//! # Nonces
//!
//! A sealed datagram's nonce is its number, which the side sealing it counts up from 0 for every
//! datagram it seals with that key, the handshake's and the game's alike: a nonce used twice with
//! one key gives away what both datagrams carry, and lets anyone sign a datagram of their own.
//!
//! # Datagrams sent again
//!
//! A side remembers the numbers of the newest [`REPLAY_WINDOW`] datagrams it opened, and drops one
//! it opened already or one older than those, so a datagram caught on the way and sent again is
//! not read twice.

use chacha20poly1305::aead::{AeadInPlace, KeyInit};
use chacha20poly1305::{ChaCha20Poly1305, Nonce, Tag};
use x25519_dalek::{PublicKey, StaticSecret};

/// A key: of a connection's way, of a server's connect tokens, of what X25519 agrees.
pub type Key = [u8; 32];

/// How long the tag that signs what is sealed is, in bytes.
pub const TAG: usize = 16;

/// The most bytes a sealed datagram's number takes. It takes as few as it needs, low first, and
/// the high four bits of its datagram's kind say how many: a few bytes saved on every datagram.
pub const SEQUENCE: usize = 8;

/// Where a datagram's kind is: after the two bytes that say it is the engine's (`link::MAGIC`).
const KIND_AT: usize = crate::link::MAGIC.len();

/// How many bytes `sequence` takes, low first: 1 to [`SEQUENCE`].
fn sequence_length(sequence: u64) -> usize {
    (SEQUENCE - sequence.leading_zeros() as usize / 8).max(1)
}

/// How many of the newest datagrams' numbers a side remembers having opened.
pub const REPLAY_WINDOW: usize = 256;

/// A slot of the window no number has filled yet.
const EMPTY: u64 = u64::MAX;

/// The cipher of `key`.
pub(crate) fn cipher(key: &Key) -> ChaCha20Poly1305 {
    ChaCha20Poly1305::new(chacha20poly1305::Key::from_slice(key))
}

/// The nonce of what is numbered `sequence`.
fn nonce(sequence: u64) -> Nonce {
    let mut bytes = [0u8; 12];
    bytes[4..].copy_from_slice(&sequence.to_be_bytes());
    *Nonce::from_slice(&bytes)
}

/// Encrypts `buffer` where it is, numbered `sequence` and signing `signed` with it; its tag, or
/// nothing for more bytes than the cipher takes.
pub(crate) fn seal(
    cipher: &ChaCha20Poly1305,
    sequence: u64,
    signed: &[u8],
    buffer: &mut [u8],
) -> Option<Tag> {
    cipher.encrypt_in_place_detached(&nonce(sequence), signed, buffer).ok()
}

/// Decrypts `buffer` where it is, numbered `sequence` and signing `signed` with it; false, and
/// `buffer` not to be read, where `tag` does not sign them: changed, or sealed with another key.
pub(crate) fn open(
    cipher: &ChaCha20Poly1305,
    sequence: u64,
    signed: &[u8],
    buffer: &mut [u8],
    tag: &[u8],
) -> bool {
    tag.len() == TAG
        && cipher
            .decrypt_in_place_detached(&nonce(sequence), signed, buffer, Tag::from_slice(tag))
            .is_ok()
}

/// `N` bytes drawn from `material` for `purpose`, which no other purpose draws: BLAKE3's key
/// derivation.
pub(crate) fn derive<const N: usize>(purpose: &str, material: &[&[u8]]) -> [u8; N] {
    let mut hasher = blake3::Hasher::new_derive_key(purpose);
    for part in material {
        hasher.update(part);
    }
    let mut out = [0u8; N];
    hasher.finalize_xof().fill(&mut out);
    out
}

/// One side's sealing of a connection's way: its key's cipher, and the number of the next datagram
/// it seals.
pub(crate) struct Sealer {
    cipher: ChaCha20Poly1305,
    next: u64,
}

impl Sealer {
    pub(crate) fn new(key: &Key) -> Self {
        Self { cipher: cipher(key), next: 0 }
    }

    /// Seals `plaintext` onto `datagram`, whose kind is its third byte: its number, what it carries
    /// encrypted and the tag, which signs everything `datagram` held before as well, the number's
    /// length in the kind among it.
    pub(crate) fn seal_onto(&mut self, datagram: &mut Vec<u8>, plaintext: &[u8]) {
        let sequence = self.next;
        self.next += 1;
        let length = sequence_length(sequence);
        if let Some(kind) = datagram.get_mut(KIND_AT) {
            *kind = (*kind & 0x0F) | ((length as u8) << 4);
        }
        let signed = datagram.len();
        datagram.extend_from_slice(&sequence.to_le_bytes()[..length]);
        datagram.extend_from_slice(plaintext);
        let (head, rest) = datagram.split_at_mut(signed);
        match seal(&self.cipher, sequence, head, &mut rest[length..]) {
            Some(tag) => datagram.extend_from_slice(&tag),
            // Nothing the other side would open.
            None => datagram.clear(),
        }
    }
}

/// One side's opening of a connection's way: its key's cipher, and the numbers it opened lately.
pub(crate) struct Opener {
    cipher: ChaCha20Poly1305,
    newest: u64,
    opened: Box<[u64; REPLAY_WINDOW]>,
}

impl Opener {
    pub(crate) fn new(key: &Key) -> Self {
        Self { cipher: cipher(key), newest: 0, opened: Box::new([EMPTY; REPLAY_WINDOW]) }
    }

    /// What `datagram` carries, its first `signed` bytes signed but not sealed, opened into `into`;
    /// nothing for one cut short, changed, sealed with another key, or opened already.
    pub(crate) fn open<'a>(
        &mut self,
        datagram: &[u8],
        signed: usize,
        into: &'a mut Vec<u8>,
    ) -> Option<&'a [u8]> {
        let length = usize::from(*datagram.get(KIND_AT)? >> 4);
        if !(1..=SEQUENCE).contains(&length) {
            return None;
        }
        let rest = datagram.get(signed..)?;
        let sealed_len = rest.len().checked_sub(length + TAG)?;
        let mut number = [0u8; SEQUENCE];
        number[..length].copy_from_slice(&rest[..length]);
        let sequence = u64::from_le_bytes(number);
        if self.opened_already(sequence) {
            return None;
        }

        let (sealed, tag) = rest[length..].split_at(sealed_len);
        into.clear();
        into.extend_from_slice(sealed);
        if !open(&self.cipher, sequence, &datagram[..signed], into, tag) {
            return None;
        }

        // Only once it opened: a datagram anyone could make moves nothing.
        self.newest = self.newest.max(sequence);
        self.opened[sequence as usize % REPLAY_WINDOW] = sequence;
        Some(into)
    }

    fn opened_already(&self, sequence: u64) -> bool {
        if sequence.saturating_add(REPLAY_WINDOW as u64) <= self.newest {
            return true;
        }
        let slot = self.opened[sequence as usize % REPLAY_WINDOW];
        slot != EMPTY && slot >= sequence
    }
}

/// One side's part of agreeing a connection's keys by X25519: its secret, and what it tells the
/// other side.
pub(crate) struct Exchange {
    secret: StaticSecret,
    public: Key,
}

impl Exchange {
    pub(crate) fn new(secret: Key) -> Self {
        let secret = StaticSecret::from(secret);
        let public = PublicKey::from(&secret).to_bytes();
        Self { secret, public }
    }

    /// What it tells the other side.
    pub(crate) fn public(&self) -> &Key {
        &self.public
    }

    /// The connection's keys - the player's to the server, the server's to the player - agreed
    /// with the side that told `other`; `client` and `server` are what each side told. Nothing
    /// where `other` agrees nothing whatever the secret (a point of small order), as one made to
    /// learn the keys does.
    pub(crate) fn agree(&self, other: &Key, client: &Key, server: &Key) -> Option<(Key, Key)> {
        let shared = self.secret.diffie_hellman(&PublicKey::from(*other));
        if !shared.was_contributory() {
            return None;
        }
        let keys: [u8; 64] =
            derive("abyss-net 1 connection keys", &[shared.as_bytes(), client, server]);
        let (to_server, to_client) = keys.split_at(32);
        Some((to_server.try_into().ok()?, to_client.try_into().ok()?))
    }
}

// Their keys and secrets are left out of what a log could show.
impl std::fmt::Debug for Sealer {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("Sealer").field("next", &self.next).finish_non_exhaustive()
    }
}

impl std::fmt::Debug for Opener {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("Opener").field("newest", &self.newest).finish_non_exhaustive()
    }
}

impl std::fmt::Debug for Exchange {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("Exchange").field("public", &self.public).finish_non_exhaustive()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A datagram of the engine's of kind 4, carrying `plaintext` sealed.
    fn sealed(sealer: &mut Sealer, plaintext: &[u8]) -> Vec<u8> {
        let mut datagram = b"AB\x04".to_vec();
        sealer.seal_onto(&mut datagram, plaintext);
        datagram
    }

    /// What is sealed opens with the same key, once; changed by a byte, or with another key, it
    /// does not.
    #[test]
    fn what_is_sealed_opens_once_with_its_key_alone() {
        let mut sealer = Sealer::new(&[1; 32]);
        let mut opener = Opener::new(&[1; 32]);
        let mut into = Vec::new();

        let datagram = sealed(&mut sealer, b"hello");
        assert!(!datagram.windows(5).any(|bytes| bytes == b"hello"));
        assert_eq!(opener.open(&datagram, 3, &mut into), Some(&b"hello"[..]));
        assert_eq!(opener.open(&datagram, 3, &mut into), None, "opened already");

        let datagram = sealed(&mut sealer, b"again");
        for at in 0..datagram.len() {
            let mut changed = datagram.clone();
            changed[at] ^= 1;
            assert_eq!(opener.open(&changed, 3, &mut into), None, "byte {at} changed");
        }
        assert_eq!(Opener::new(&[2; 32]).open(&datagram, 3, &mut into), None);
        assert_eq!(opener.open(&datagram[..datagram.len() - 1], 3, &mut into), None);
        assert_eq!(opener.open(&datagram, 3, &mut into), Some(&b"again"[..]));
    }

    /// A number takes as few bytes as it needs: one up to 255, eight for the largest.
    #[test]
    fn a_number_takes_the_bytes_it_needs() {
        assert_eq!(sequence_length(0), 1);
        assert_eq!(sequence_length(255), 1);
        assert_eq!(sequence_length(256), 2);
        assert_eq!(sequence_length(u64::MAX), 8);
        let mut sealer = Sealer::new(&[1; 32]);
        assert_eq!(sealed(&mut sealer, b"").len(), 3 + 1 + TAG);
        assert_eq!(sealed(&mut sealer, b"")[2], 0x14);
    }

    /// Datagrams open in any order within the window; one older than the window does not.
    #[test]
    fn datagrams_open_out_of_order_within_the_window() {
        let mut sealer = Sealer::new(&[3; 32]);
        let mut opener = Opener::new(&[3; 32]);
        let mut into = Vec::new();

        let datagrams: Vec<Vec<u8>> =
            (0..300u32).map(|n| sealed(&mut sealer, &n.to_be_bytes())).collect();
        assert!(opener.open(&datagrams[10], 3, &mut into).is_some());
        assert!(opener.open(&datagrams[3], 3, &mut into).is_some());
        assert!(opener.open(&datagrams[299], 3, &mut into).is_some());
        assert!(opener.open(&datagrams[44], 3, &mut into).is_some(), "within the window");
        assert!(opener.open(&datagrams[43], 3, &mut into).is_none(), "older than the window");
        assert!(opener.open(&datagrams[10], 3, &mut into).is_none(), "opened already");
    }

    /// Two sides agree the same keys, each from its own secret and the other's public part; and a
    /// public part of small order agrees nothing.
    #[test]
    fn two_sides_agree_the_same_keys() {
        let client = Exchange::new([5; 32]);
        let server = Exchange::new([6; 32]);
        let (c, s) = (*client.public(), *server.public());

        let agreed = client.agree(&s, &c, &s).unwrap();
        assert_eq!(server.agree(&c, &c, &s), Some(agreed));
        assert_ne!(agreed.0, agreed.1);
        assert_ne!(Exchange::new([7; 32]).agree(&s, &c, &s), Some(agreed));
        assert_eq!(server.agree(&[0; 32], &c, &s), None);
    }
}
