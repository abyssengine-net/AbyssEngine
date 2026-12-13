//! How replication's snapshots and a player's moves cross: packed in bits ([`abyss_net::bits`]),
//! each number in as few as it needs.
//!
//! # A snapshot
//!
//! | What | How |
//! | --- | --- |
//! | its number | a variable-length number |
//! | when the server compared, in milliseconds of its clock | a variable-length number |
//! | after which of its fixed steps it compared, 0 for none yet | a variable-length number |
//! | how many of the session's component keys it names | a variable-length number |
//! | how many entries | a variable-length number |
//! | each entry | its kind (2 bits), the entity's number less the entry before's, what the kind carries |
//!
//! The kinds, in order of their numbers from 0:
//!
//! - spawned: how a player has it (2 bits: built as a prefab's instance, placed in a scene, a part
//!   of another's copy, or built as a prefab's instance its owner's game spawned ahead); the
//!   prefab's identity, the key of the scene's path and of the place in it, or the number of the
//!   entity it is under and the key of the place under it (two 64-bit numbers); for one spawned
//!   ahead, which of its owner's spawns it was ([`Made`]: two variable-length numbers); every
//!   value it has;
//! - changed: values;
//! - removed: the component's place among the keys (a variable-length number);
//! - despawned: nothing more.
//!
//! Values are a bit for each key the snapshot names, set where there is a value of it, then each
//! value in the keys' order:
//!
//! - a [`Networked`](super::Networked): its owner (a variable-length number) and who moves it
//!   ([`NetMovement`](super::NetMovement), 2 bits); its number is the entity's;
//! - a Transform: its translation (three 32-bit floats); its rotation as its three smallest numbers,
//!   [`ROTATION_BITS`] bits each, after 2 bits naming the largest, which is taken as positive and
//!   made of the others; and whether its scale is one every way (1 bit), its three floats where not;
//! - a component of the game's: its length in bytes (a variable-length number), a bit for each byte
//!   saying whether it is not zero, and those that are not.
//!
//! The keys are the session's: [`NETWORKED_KEY`], [`TRANSFORM_KEY`], then each component the
//! server copies in the order it first did, told each player on the reliable channel
//! ([`super::KEYS`]). A snapshot naming more keys than a player was told is not read: it is read once
//! the keys come, as the server sends again what the player has not said it read.
//!
//! # A player's moves
//!
//! The newest snapshot it read (a variable-length number), whether moves follow (1 bit), and where
//! they do its clock in milliseconds (a variable-length number), how many, and each the copy's
//! number less the one before's and its Transform, as above.

use abyss_net::bits::{BitReader, BitWriter};
use bevy_math::{Quat, Vec3};

use super::{
    Carried, Kind, Made, NETWORKED_KEY, Origin, TRANSFORM_KEY, Values, transform_bytes,
    transform_of,
};
use crate::engine::Transform;

/// How many bits each of a rotation's three smallest numbers takes: about two thousandths of a
/// degree, finer than a screen shows.
pub const ROTATION_BITS: u32 = 15;

/// How many bits a [`NetMovement`](super::NetMovement) takes: room for four.
const MOVEMENT_BITS: u32 = 2;

/// The steps a rotation's number is taken to, an even count so that 0 is one of them exactly.
const ROTATION_STEPS: f32 = ((1u32 << ROTATION_BITS) - 2) as f32;

/// The kinds of an entry, as its 2 bits say.
const SPAWNED: u64 = 0;
const CHANGED: u64 = 1;
const REMOVED: u64 = 2;
const DESPAWNED: u64 = 3;

/// How a player has a spawned entry's entity, as its 2 bits say.
const PREFAB: u64 = 0;
const SCENE: u64 = 1;
const UNDER: u64 = 2;
const AHEAD: u64 = 3;

/// A snapshot read: its number, the server's time of it in seconds, the server's fixed step it is
/// of, and what it carries.
#[derive(Debug)]
pub(super) struct Snapshot {
    pub number: u64,
    pub time: f64,
    pub step: u64,
    pub carried: Vec<Carried>,
}

/// The session's component keys: the two every entity may have, then `copied`, those the server
/// copies, in the order it first did.
pub(super) fn dictionary(copied: &[u64]) -> Vec<u64> {
    [NETWORKED_KEY, TRANSFORM_KEY].into_iter().chain(copied.iter().copied()).collect()
}

/// Snapshot `number`, of the server's time `time` in seconds and after its fixed step `step`,
/// carrying `carried`, its values named by `keys`.
pub(super) fn snapshot(
    number: u64,
    time: f64,
    step: u64,
    keys: &[u64],
    carried: &[Carried],
) -> Vec<u8> {
    let mut order: Vec<&Carried> = carried.iter().collect();
    order.sort_by_key(|carried| carried.id());

    let mut writer = BitWriter::new();
    writer.varint(number);
    writer.varint((time * 1000.0).round().max(0.0) as u64);
    writer.varint(step);
    writer.varint(keys.len() as u64);
    writer.varint(order.len() as u64);
    let mut before = 0;
    for carried in order {
        put_entry(&mut writer, keys, carried, before);
        before = carried.id();
    }
    writer.finish()
}

/// Writes `carried` as an entry, its entity's number less `before`.
fn put_entry(writer: &mut BitWriter, keys: &[u64], carried: &Carried, before: u64) {
    let kind = match carried {
        Carried::Spawned(..) => SPAWNED,
        Carried::Changed(..) => CHANGED,
        Carried::Removed(..) => REMOVED,
        Carried::Despawned(..) => DESPAWNED,
    };
    writer.bits(kind, 2);
    writer.varint(carried.id() - before);
    match carried {
        Carried::Spawned(_, origin, values) => {
            let ahead = origin.ahead.filter(|_| origin.kind == Kind::Prefab);
            writer.bits(
                match origin.kind {
                    Kind::Prefab if ahead.is_some() => AHEAD,
                    Kind::Prefab => PREFAB,
                    Kind::Scene => SCENE,
                    Kind::Under => UNDER,
                },
                2,
            );
            writer.bits(origin.key[0], 64);
            writer.bits(origin.key[1], 64);
            if let Some(made) = ahead {
                writer.varint(made.step);
                writer.varint(u64::from(made.nth));
            }
            put_values(writer, keys, values);
        }
        Carried::Changed(_, values) => put_values(writer, keys, values),
        Carried::Removed(_, key) => {
            writer.varint(keys.iter().position(|has| has == key).unwrap_or(keys.len()) as u64);
        }
        Carried::Despawned(_) => {}
    }
}

/// How many bits `carried` takes in a snapshot whose values are named by `keys`, the entity's
/// number taken whole: at least what it takes.
pub(super) fn cost(keys: &[u64], carried: &Carried) -> usize {
    let mut writer = BitWriter::new();
    put_entry(&mut writer, keys, carried, 0);
    writer.len_bits()
}

/// The snapshot `bytes` are, its values named by `keys`; nothing for one that names more keys than
/// there are, or that is cut short.
pub(super) fn snapshot_of(bytes: &[u8], keys: &[u64]) -> Option<Snapshot> {
    let mut reader = BitReader::new(bytes);
    let number = reader.varint()?;
    let time = reader.varint()? as f64 / 1000.0;
    let step = reader.varint()?;
    let named = usize::try_from(reader.varint()?).ok()?;
    let keys = keys.get(..named)?;
    let count = reader.varint()?;
    let mut carried = Vec::with_capacity(count.min(1024) as usize);
    let mut before = 0u64;
    for _ in 0..count {
        let kind = reader.bits(2)?;
        let id = before.checked_add(reader.varint()?)?;
        before = id;
        carried.push(match kind {
            SPAWNED => {
                let how = reader.bits(2)?;
                let kind = match how {
                    SCENE => Kind::Scene,
                    UNDER => Kind::Under,
                    _ => Kind::Prefab,
                };
                let mut origin = Origin::of(kind, [reader.bits(64)?, reader.bits(64)?]);
                if how == AHEAD {
                    let step = reader.varint()?;
                    let nth = u32::try_from(reader.varint()?).ok()?;
                    origin.ahead = Some(Made { step, nth });
                }
                Carried::Spawned(id, origin, take_values(&mut reader, keys, id)?)
            }
            CHANGED => Carried::Changed(id, take_values(&mut reader, keys, id)?),
            REMOVED => Carried::Removed(id, *keys.get(usize::try_from(reader.varint()?).ok()?)?),
            _ => Carried::Despawned(id),
        });
    }
    Some(Snapshot { number, time, step, carried })
}

/// A player's moves: its clock in seconds, and each copy's number and Transform.
pub(super) type Moved = (f64, Vec<(u64, Transform)>);

/// A player's moves for the server: the newest snapshot it `read`, and where it moves copies, its
/// clock in seconds and each copy's number and Transform.
pub(super) fn moves(read: u64, moved: Option<(f64, &[(u64, Transform)])>) -> Vec<u8> {
    let mut writer = BitWriter::new();
    writer.varint(read);
    writer.bool(moved.is_some());
    if let Some((clock, moved)) = moved {
        writer.varint((clock * 1000.0).round().max(0.0) as u64);
        writer.varint(moved.len() as u64);
        let mut before = 0;
        for (id, transform) in moved {
            writer.varint(id.wrapping_sub(before));
            before = *id;
            put_transform(&mut writer, transform);
        }
    }
    writer.finish()
}

/// What a player's moves `bytes` say: the snapshot it read, and its clock and moves where there are
/// any; nothing for bytes cut short.
pub(super) fn moves_of(bytes: &[u8]) -> Option<(u64, Option<Moved>)> {
    let mut reader = BitReader::new(bytes);
    let read = reader.varint()?;
    if !reader.bool()? {
        return Some((read, None));
    }
    let clock = reader.varint()? as f64 / 1000.0;
    let count = reader.varint()?;
    let mut moved = Vec::with_capacity(count.min(1024) as usize);
    let mut before = 0u64;
    for _ in 0..count {
        let id = before.wrapping_add(reader.varint()?);
        before = id;
        moved.push((id, take_transform(&mut reader)?));
    }
    Some((read, Some((clock, moved))))
}

fn put_values(writer: &mut BitWriter, keys: &[u64], values: &Values) {
    let mut present: Vec<(usize, &[u8])> = values
        .iter()
        .filter_map(|(key, bytes)| Some((keys.iter().position(|has| has == key)?, &bytes[..])))
        .collect();
    present.sort_by_key(|(at, _)| *at);
    for at in 0..keys.len() {
        writer.bool(present.iter().any(|(has, _)| *has == at));
    }
    for (at, bytes) in present {
        match keys[at] {
            NETWORKED_KEY => {
                let owner = bytes
                    .get(8..16)
                    .map_or(0, |owner| u64::from_le_bytes(owner.try_into().unwrap_or_default()));
                writer.varint(owner);
                writer.bits(u64::from(bytes.get(16).copied().unwrap_or(0)), MOVEMENT_BITS);
            }
            TRANSFORM_KEY => {
                let transform = transform_of(bytes).unwrap_or_default();
                put_transform(writer, &transform);
            }
            _ => {
                writer.varint(bytes.len() as u64);
                for &byte in bytes {
                    writer.bool(byte != 0);
                }
                for &byte in bytes.iter().filter(|&&byte| byte != 0) {
                    writer.bits(u64::from(byte), 8);
                }
            }
        }
    }
}

fn take_values(reader: &mut BitReader<'_>, keys: &[u64], id: u64) -> Option<Values> {
    let mut present = Vec::new();
    for &key in keys {
        if reader.bool()? {
            present.push(key);
        }
    }
    let mut values = Vec::with_capacity(present.len());
    for key in present {
        let bytes = match key {
            NETWORKED_KEY => {
                let owner = reader.varint()?;
                let movement = reader.bits(MOVEMENT_BITS)? as u8;
                let mut bytes = Vec::with_capacity(17);
                bytes.extend_from_slice(&id.to_le_bytes());
                bytes.extend_from_slice(&owner.to_le_bytes());
                bytes.push(movement);
                bytes
            }
            TRANSFORM_KEY => transform_bytes(&take_transform(reader)?),
            _ => {
                let length = usize::try_from(reader.varint()?).ok()?;
                if length > reader.remaining_bits() {
                    return None;
                }
                let mut nonzero = Vec::with_capacity(length);
                for _ in 0..length {
                    nonzero.push(reader.bool()?);
                }
                let mut bytes = Vec::with_capacity(length);
                for is in nonzero {
                    bytes.push(if is { reader.bits(8)? as u8 } else { 0 });
                }
                bytes
            }
        };
        values.push((key, bytes));
    }
    Some(values)
}

fn put_transform(writer: &mut BitWriter, transform: &Transform) {
    for number in transform.translation.to_array() {
        writer.f32(number);
    }
    put_rotation(writer, transform.rotation);
    let one = transform.scale == Vec3::ONE;
    writer.bool(one);
    if !one {
        for number in transform.scale.to_array() {
            writer.f32(number);
        }
    }
}

fn take_transform(reader: &mut BitReader<'_>) -> Option<Transform> {
    let translation = Vec3::new(reader.f32()?, reader.f32()?, reader.f32()?);
    let rotation = take_rotation(reader)?;
    let scale = if reader.bool()? {
        Vec3::ONE
    } else {
        Vec3::new(reader.f32()?, reader.f32()?, reader.f32()?)
    };
    Some(Transform { translation, rotation, scale })
}

/// A rotation as its three smallest numbers: each no more than one over the square root of two
/// whatever the rotation, as the largest is at least a half. The largest is left out, made of the
/// others as a unit rotation's four numbers square to one; the rotation turned the other way round
/// if it was negative, which is the same rotation.
fn put_rotation(writer: &mut BitWriter, rotation: Quat) {
    let rotation = if rotation.is_finite() && rotation.length_squared() > 0.0 {
        rotation.normalize()
    } else {
        Quat::IDENTITY
    };
    let numbers = rotation.to_array();
    let largest =
        (0..4).max_by(|&a, &b| numbers[a].abs().total_cmp(&numbers[b].abs())).unwrap_or(3);
    let sign = if numbers[largest] < 0.0 { -1.0 } else { 1.0 };
    writer.bits(largest as u64, 2);
    for (at, number) in numbers.into_iter().enumerate() {
        if at != largest {
            let along = (number * sign * std::f32::consts::FRAC_1_SQRT_2.recip() * 0.5 + 0.5)
                .clamp(0.0, 1.0);
            writer.bits((along * ROTATION_STEPS).round() as u64, ROTATION_BITS);
        }
    }
}

fn take_rotation(reader: &mut BitReader<'_>) -> Option<Quat> {
    let largest = reader.bits(2)? as usize;
    let mut numbers = [0.0f32; 4];
    let mut squares = 0.0;
    for (at, number) in numbers.iter_mut().enumerate() {
        if at != largest {
            let step = reader.bits(ROTATION_BITS)? as f32;
            *number = (step / ROTATION_STEPS * 2.0 - 1.0) * std::f32::consts::FRAC_1_SQRT_2;
            squares += *number * *number;
        }
    }
    numbers[largest] = (1.0 - squares).max(0.0).sqrt();
    Some(Quat::from_array(numbers).normalize())
}

#[cfg(test)]
mod tests {
    use super::*;

    fn turned(transform: Transform) -> Transform {
        let mut writer = BitWriter::new();
        put_transform(&mut writer, &transform);
        let bytes = writer.finish();
        take_transform(&mut BitReader::new(&bytes)).unwrap()
    }

    /// The angle from `a` to `b` in degrees, from how far apart their numbers are: two unit
    /// rotations `t` apart differ by 2 sin(t / 4). `Quat::angle_between` takes the acos of their
    /// dot product in f32, where a dot a float step or two below one already reads as 0.04 to
    /// 0.06 degrees, whichever way the platform rounds it.
    fn degrees_between(a: Quat, b: Quat) -> f64 {
        let (a, b) = (a.as_dquat(), b.as_dquat());
        let b = if a.dot(b) < 0.0 { -b } else { b };
        (4.0 * ((a - b).length() / 2.0).min(1.0).asin()).to_degrees()
    }

    /// A Transform crosses with its translation and scale as they are and its rotation within a
    /// hundredth of a degree, an unturned one unturned; in 18 bytes where its scale is one.
    #[test]
    fn a_transform_crosses_small_and_near_enough() {
        let unturned = Transform::from_xyz(1.5, -2.0, 1e6);
        assert_eq!(turned(unturned), unturned);
        let mut writer = BitWriter::new();
        put_transform(&mut writer, &unturned);
        assert_eq!(writer.finish().len(), 18);

        // The last two with their largest number negative, which turns them the other way round.
        let negated = -Quat::from_rotation_y(0.5);
        let backwards = Quat::from_axis_angle(Vec3::X, -3.0);
        for rotation in [negated, backwards] {
            let off =
                degrees_between(turned(Transform::from_rotation(rotation)).rotation, rotation);
            assert!(off < 0.01, "{off} degrees off");
        }
        for (axis, angle) in
            [(Vec3::Y, 0.5), (Vec3::new(1.0, 2.0, -3.0).normalize(), -2.9), (Vec3::X, 3.0)]
        {
            let rotation = Quat::from_axis_angle(axis, angle);
            let transform =
                Transform { translation: Vec3::ZERO, rotation, scale: Vec3::new(2.0, 1.0, 0.5) };
            let crossed = turned(transform);
            assert_eq!(crossed.scale, transform.scale);
            let off = degrees_between(crossed.rotation, rotation);
            assert!(off < 0.01, "{off} degrees off");
        }
        assert_eq!(turned(Transform::from_rotation(-Quat::IDENTITY)).rotation, Quat::IDENTITY);
    }

    /// A snapshot is read back as it was written, each entity's values by the keys it names, one
    /// spawned ahead with which of its owner's spawns it was; one naming more keys than the player
    /// has is not read.
    #[test]
    fn a_snapshot_is_read_as_it_was_written() {
        let keys = dictionary(&[0xBEEF]);
        let place = Origin::of(Kind::Under, [7, u64::MAX]);
        let thrown = Origin {
            kind: Kind::Prefab,
            key: [3, 4],
            ahead: Some(Made { step: 1 << 40, nth: u32::MAX }),
        };
        let transform = Transform::from_xyz(1.0, 2.0, 3.0);
        let networked = [9u64.to_le_bytes(), 4u64.to_le_bytes()].concat();
        let carried = vec![
            Carried::Despawned(30),
            Carried::Spawned(
                9,
                place,
                vec![
                    (NETWORKED_KEY, [&networked[..], &[1]].concat()),
                    (TRANSFORM_KEY, transform_bytes(&transform)),
                    (0xBEEF, vec![0, 5, 0, 0, 200]),
                ],
            ),
            Carried::Changed(12, vec![(0xBEEF, vec![1, 0, 0, 0, 0])]),
            Carried::Removed(12, 0xBEEF),
            Carried::Spawned(40, thrown, vec![(TRANSFORM_KEY, transform_bytes(&transform))]),
        ];
        let bytes = snapshot(3, 12.345, 640, &keys, &carried);
        let read = snapshot_of(&bytes, &keys).unwrap();
        assert_eq!((read.number, read.time, read.step), (3, 12.345, 640));
        let mut sorted = carried.clone();
        sorted.sort_by_key(Carried::id);
        assert_eq!(read.carried, sorted);

        assert!(snapshot_of(&bytes, &keys[..2]).is_none());
        let despawned = snapshot(4, 0.0, 0, &keys, &[Carried::Despawned(5)]);
        assert!(snapshot_of(&despawned, &keys).is_some());
        assert!(snapshot_of(&despawned, &keys[..2]).is_none(), "read with keys it was not told");
        assert!(snapshot_of(&bytes[..bytes.len() - 2], &keys).is_none());
    }

    /// A player's moves are read back as they were written; a player that moves nothing says only
    /// which snapshot it read.
    #[test]
    fn moves_are_read_as_they_were_written() {
        let moved =
            [(4, Transform::from_xyz(1.0, 0.0, 0.0)), (9, Transform::from_xyz(0.0, 2.0, 0.0))];
        let bytes = moves(17, Some((1.25, &moved)));
        assert_eq!(moves_of(&bytes), Some((17, Some((1.25, moved.to_vec())))));
        assert_eq!(moves_of(&moves(3, None)), Some((3, None)));
        assert_eq!(moves(3, None).len(), 2);
    }
}
