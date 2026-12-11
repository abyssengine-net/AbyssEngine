//! Every file's stable id and current path: what a reference by id is resolved through.
//!
//! # Why the engine holds one
//!
//! A file's id is its sidecar's, which the editor's asset database reads; the engine never scans
//! a folder for sidecars. But a material file the engine reads names its images and its shader
//! by id as well as by path, so a moved or renamed one is still found, and a pack has no paths
//! worth keeping at all. So whoever has the database (the editor, a game reading its project)
//! gives the engine the ids it knows and their paths, and again when they change; a pack gives
//! its own.
//!
//! An id is sixteen bytes in the order its text reads: `b612f1ee...` is `0xb6, 0x12, ...`, so a
//! file dump shows the id its sidecar gives.
//!
//! Paths are as a material file writes them: under the asset root, `textures/stone.png`, and a
//! game's shaders under `shaders/`, `shaders/glow.wgsl`. Two paths differing only in case are one
//! path, as they are on the disk the editor runs on.

use bevy_platform::collections::HashMap;

use crate::error::{AbyssError, AbyssResult};

/// A file's stable identity: sixteen bytes in the order its text reads.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, PartialOrd, Ord, Default)]
pub struct FileId(pub [u8; 16]);

impl FileId {
    /// An identity from its text, thirty-two hexadecimal digits in either case; `None` for anything
    /// else.
    pub fn parse(text: &str) -> Option<Self> {
        let text = text.as_bytes();
        if text.len() != 32 {
            return None;
        }

        let mut bytes = [0u8; 16];
        for (byte, pair) in bytes.iter_mut().zip(text.as_chunks::<2>().0) {
            let pair = std::str::from_utf8(pair).ok()?;
            *byte = u8::from_str_radix(pair, 16).ok()?;
        }
        Some(Self(bytes))
    }

    /// Its text, thirty-two lower-case hexadecimal digits, as a sidecar writes it.
    pub fn text(&self) -> String {
        self.0.iter().map(|byte| format!("{byte:02x}")).collect()
    }
}

/// The identities the engine has been told and where each file is: both ways round.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct AssetIndex {
    paths: HashMap<FileId, String>,
    ids: HashMap<String, FileId>,
}

impl AssetIndex {
    /// An index from lines of an identity's text, a tab and a path: `b612...\tmodels/pyramid.gltf`.
    /// Empty lines are passed over.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] naming a line that is not an identity, a tab and a path.
    pub fn parse(text: &str) -> AbyssResult<Self> {
        let mut index = Self::default();
        for line in text.lines().filter(|line| !line.is_empty()) {
            let (id, path) = line
                .split_once('\t')
                .and_then(|(id, path)| Some((FileId::parse(id)?, path)))
                .filter(|(_, path)| !path.is_empty())
                .ok_or_else(|| {
                    AbyssError::InvalidAssetPath(format!(
                        "`{line}` is not a file's identity, a tab and its path"
                    ))
                })?;
            index.insert(id, path);
        }
        Ok(index)
    }

    /// Says the file `id` is at `path`.
    pub fn insert(&mut self, id: FileId, path: &str) {
        let path = path.replace('\\', "/");
        if let Some(was) = self.paths.insert(id, path.clone()) {
            self.ids.remove(&was.to_ascii_lowercase());
        }
        self.ids.insert(path.to_ascii_lowercase(), id);
    }

    /// Where the file `id` is, if the index knows it.
    pub fn path_of(&self, id: FileId) -> Option<&str> {
        self.paths.get(&id).map(String::as_str)
    }

    /// What a reference written as `written` and by the identity `id` names now: the file where the
    /// index says it is, the piece of it `written` names after `#` kept - `art/hero.ase#Sheet` once
    /// the file has moved, since the identity is the file's - or `written` where the index does not
    /// know the identity, or there is none.
    pub fn placed(&self, id: Option<FileId>, written: &str) -> String {
        match (id.and_then(|id| self.path_of(id)), written.split_once('#')) {
            (Some(file), Some((_, label))) => format!("{file}#{label}"),
            (Some(file), None) => file.to_owned(),
            (None, _) => written.to_owned(),
        }
    }

    /// The identity of the file at `path`, if the index knows it.
    pub fn id_of(&self, path: &str) -> Option<FileId> {
        self.ids.get(&path.replace('\\', "/").to_ascii_lowercase()).copied()
    }

    /// How many files it knows.
    pub fn len(&self) -> usize {
        self.paths.len()
    }

    /// Whether it knows none.
    pub fn is_empty(&self) -> bool {
        self.paths.is_empty()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const PYRAMID: &str = "b612f1ee9f5e49a0b04e2e28e9f37485";

    /// An identity is its text's bytes in order, and says itself as its sidecar does.
    #[test]
    fn an_identity_is_its_text_s_bytes_in_order() {
        let id = FileId::parse(PYRAMID).unwrap();
        assert_eq!(id.0[..3], [0xb6, 0x12, 0xf1]);
        assert_eq!(id.text(), PYRAMID);
        assert_eq!(FileId::parse(&PYRAMID.to_uppercase()), Some(id));

        for not in ["", "b612", "zz12f1ee9f5e49a0b04e2e28e9f37485", &format!("{PYRAMID}0")] {
            assert_eq!(FileId::parse(not), None, "{not}");
        }
    }

    /// A reference by identity is placed where the index says its file is, the piece of the file it
    /// names kept; as written where the index does not know it, or it has none.
    #[test]
    fn a_reference_keeps_the_piece_of_its_file_it_names() {
        let index = AssetIndex::parse(&format!("{PYRAMID}\tart/moved/hero.ase\n")).unwrap();
        let id = FileId::parse(PYRAMID);
        assert_eq!(index.placed(id, "art/hero.ase#Sheet"), "art/moved/hero.ase#Sheet");
        assert_eq!(index.placed(id, "art/hero.ase"), "art/moved/hero.ase");
        assert_eq!(index.placed(None, "art/hero.ase#Sheet"), "art/hero.ase#Sheet");
        let unknown = FileId::parse("6d33cf113bfc4cd183855291b38be3c0");
        assert_eq!(index.placed(unknown, "art/hero.ase#Run"), "art/hero.ase#Run");
    }

    /// An index finds a path by identity and an identity by path, whatever the path's case; a file
    /// said again at another path is there and no longer at the first.
    #[test]
    fn an_index_finds_both_ways_and_follows_a_move() {
        let mut index = AssetIndex::parse(&format!(
            "{PYRAMID}\tModels/Pyramid.gltf\n\n6d33cf113bfc4cd183855291b38be3c0\tshaders/glow.wgsl\n"
        ))
        .unwrap();
        let id = FileId::parse(PYRAMID).unwrap();

        assert_eq!(index.len(), 2);
        assert_eq!(index.path_of(id), Some("Models/Pyramid.gltf"), "as it was said");
        assert_eq!(index.id_of("models\\PYRAMID.gltf"), Some(id), "found whatever its case");

        index.insert(id, "models/spire.gltf");
        assert_eq!(index.path_of(id), Some("models/spire.gltf"));
        assert_eq!(index.id_of("Models/Pyramid.gltf"), None);
        assert_eq!(index.id_of("models/spire.gltf"), Some(id));
    }

    /// A line that is not an identity, a tab and a path is refused, naming it.
    #[test]
    fn a_line_that_is_not_an_entry_is_refused() {
        for line in [
            "nothing",
            &format!("{PYRAMID} models/a.gltf"),
            &format!("{PYRAMID}\t"),
            "b612\tmodels/a.gltf",
        ] {
            match AssetIndex::parse(line) {
                Err(AbyssError::InvalidAssetPath(why)) => assert!(why.contains(line), "{why}"),
                other => panic!("{line:?} refused, not {other:?}"),
            }
        }
    }
}
