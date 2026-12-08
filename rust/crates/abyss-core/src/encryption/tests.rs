//! Data encrypted and decrypted: read back as it was, refused where it was changed or the key is
//! another, and read by later versions as this one wrote it.

use super::*;

fn key(first: u8) -> Vec<u8> {
    (0..KEY as u8).map(|at| first.wrapping_add(at)).collect()
}

fn encrypted(key: &[u8], data: &[u8]) -> Vec<u8> {
    let mut out = vec![0; data.len() + OVERHEAD];
    encrypt(key, data, &mut out).unwrap();
    out
}

/// What `decrypt` gives back: the data, or none where it refuses it.
fn decrypted(key: &[u8], encrypted: &[u8]) -> Option<Vec<u8>> {
    let mut out = vec![0xaa; encrypted.len().saturating_sub(OVERHEAD)];
    let opened = decrypt(key, encrypted, &mut out).unwrap();
    if !opened {
        assert!(out.iter().all(|&byte| byte == 0), "what is refused leaves nothing of it");
    }
    opened.then_some(out)
}

/// Data of any length, none included, is read back as it was with the key it was encrypted with,
/// [`OVERHEAD`] bytes longer encrypted, and none of it in the clear.
#[test]
fn data_is_read_back_as_it_was_with_its_key() {
    let key = key(1);
    for length in [0, 1, 15, 16, 17, 64, 1000, 70_000] {
        let data: Vec<u8> = (0..length).map(|at| (at * 7 % 251) as u8).collect();
        let sealed = encrypted(&key, &data);
        assert_eq!(sealed.len(), length + OVERHEAD);
        assert_eq!(sealed[0], FORMAT);
        if length >= 16 {
            assert!(!sealed.windows(16).any(|window| window == &data[..16]), "not in the clear");
        }
        assert_eq!(decrypted(&key, &sealed), Some(data), "{length} bytes");
    }
}

/// The same data encrypted twice is written two ways, each nonce drawn afresh, and both are read.
#[test]
fn the_same_data_encrypts_differently_each_time() {
    let key = key(1);
    let first = encrypted(&key, b"gold: 120");
    let second = encrypted(&key, b"gold: 120");
    assert_ne!(first, second);
    assert_eq!(decrypted(&key, &first).as_deref(), Some(&b"gold: 120"[..]));
    assert_eq!(decrypted(&key, &second).as_deref(), Some(&b"gold: 120"[..]));
}

/// A change to any byte - its format, its nonce, the data or its tag - is refused, as is data cut
/// short or grown, and data decrypted with another key.
#[test]
fn data_changed_or_of_another_key_is_refused() {
    let key = key(1);
    let sealed = encrypted(&key, b"level 7, 3 lives");
    for at in 0..sealed.len() {
        let mut changed = sealed.clone();
        changed[at] ^= 0x01;
        assert_eq!(decrypted(&key, &changed), None, "byte {at} changed");
    }
    assert_eq!(decrypted(&key, &sealed[..sealed.len() - 1]), None, "cut short");
    assert_eq!(decrypted(&key, &[sealed.as_slice(), &[0]].concat()), None, "grown");
    assert_eq!(decrypted(&key, &sealed[..OVERHEAD - 1]), None, "shorter than any");
    assert_eq!(decrypted(&key, &[]), None, "nothing");
    assert_eq!(decrypted(&self::key(2), &sealed), None, "another key");
}

/// A key not [`KEY`] bytes long, and a place to write to of the wrong length, are errors, not
/// data refused.
#[test]
fn a_wrong_key_or_place_is_an_error() {
    let mut out = vec![0; 4 + OVERHEAD];
    for wrong in [&key(1)[..31], &[], &[0; 33]] {
        assert!(matches!(encrypt(wrong, b"data", &mut out), Err(AbyssError::InvalidEncryption(_))));
        assert!(matches!(decrypt(wrong, &out, &mut [0; 4]), Err(AbyssError::InvalidEncryption(_))));
    }
    let key = key(1);
    assert!(matches!(
        encrypt(&key, b"data", &mut [0; 4 + OVERHEAD - 1]),
        Err(AbyssError::InvalidEncryption(_))
    ));
    let sealed = encrypted(&key, b"data");
    assert!(matches!(decrypt(&key, &sealed, &mut [0; 5]), Err(AbyssError::InvalidEncryption(_))));
    assert!(matches!(decrypt(&key, &[1; 8], &mut [0; 1]), Err(AbyssError::InvalidEncryption(_))));
}

/// Data the first format wrote - this one - is read by this version and every later one: a save a
/// player kept opens after the game moves to a newer engine. Encrypted again with its nonce, it is
/// written byte for byte as it was.
#[test]
fn what_the_first_format_wrote_is_read() {
    let key: Vec<u8> = (0..KEY as u8).collect();
    let nonce: [u8; NONCE] = core::array::from_fn(|at| 0x40 + at as u8);
    let data = b"A save made by the first format.";
    let kept = "01404142434445464748494a4b4c4d4e4f505152535455565795197611a685597bee90e29ecde545e6fa\
                df8da27a2b20ee4a579237646557bec88a4d7d6a9d9d5f5904d21b4ab1ea70";
    let kept: Vec<u8> = (0..kept.len())
        .step_by(2)
        .map(|at| u8::from_str_radix(&kept[at..at + 2], 16).unwrap())
        .collect();
    assert_eq!(decrypted(&key, &kept).as_deref(), Some(&data[..]));

    let mut again = vec![0; data.len() + OVERHEAD];
    encrypt_with(&key, &nonce, data, &mut again).unwrap();
    assert_eq!(again, kept);
}

/// The platform's random bytes: never the same twice, and not left as they were.
#[test]
fn random_bytes_differ_each_time() {
    let (mut first, mut second) = ([0u8; 32], [0u8; 32]);
    fill_random(&mut first).unwrap();
    fill_random(&mut second).unwrap();
    assert_ne!(first, second);
    assert_ne!(first, [0; 32]);
    fill_random(&mut []).unwrap();
}
