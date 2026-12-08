//! A player's private settings - an account's sign-in, a token - kept so that only they can read
//! them: a game's `[Preferences(Protected = true)]` classes.
//!
//! # One key for a folder
//!
//! Each file is encrypted (`crate::encryption`) with a key of the player's folder's own: 32 random
//! bytes made the first time one is written. The platform keeps the key where it can keep it safe
//! (`super::vault`): only the player's account on that device opens it, so a protected file copied
//! elsewhere opens nowhere. Where it cannot - a Linux, a browser, and the folder an editor keeps a
//! game's data in as it plays it - the key is kept as it is in the player's folder, readable by
//! their account alone, and [`PlayerFolder::is_protected`] says so. A browser's page keeps that
//! file in its storage encrypted with a key of its own whose bytes no script can read, though a
//! script on the page could still use it (`dotnet/build/player-web/page/abyss-web.js`).
//!
//! A key a folder kept as it is is given to the platform once it keeps keys, as a Mac game signed
//! ad hoc and then by a team does: the player's files are not lost to it, and stay theirs alone.
//!
//! # A file that cannot be opened
//!
//! What was changed, or was kept with a key there is no longer (another device's, a key the
//! platform lost), is no file: it is read as none, said in the log, and written again with the key
//! there is.

use bevy_log::warn;

use super::{PlayerFolder, fs, vault};
use crate::encryption::{self, KEY, OVERHEAD};
use crate::error::AbyssResult;

/// The file in the player's folder a key is kept in where the platform keeps it there: as it is,
/// or wrapped by the platform. The engine's own; no game's file may be called it.
pub const KEY_FILE: &str = ".protected-key";

/// The first byte of [`KEY_FILE`]: the key as it is.
const AS_IT_IS: u8 = 0;

/// The first byte of [`KEY_FILE`]: the key wrapped by the platform.
const WRAPPED: u8 = 1;

/// Who keeps a folder's key.
#[derive(Debug, Default, Clone, PartialEq, Eq)]
pub(super) enum Keeper {
    /// The folder itself: an editor's, which keeps a game's data apart as it plays it.
    #[default]
    Folder,
    /// The platform, for a game on its own: by its company and its product.
    Platform(String),
}

/// A folder's key, once read or made, and whether the platform keeps it safe.
#[derive(Debug, Default)]
pub(super) struct Key {
    bytes: Option<[u8; KEY]>,
    safe: bool,
}

impl PlayerFolder {
    /// Encrypts `bytes` with the folder's key, made where it has none, and writes them as the file
    /// `name`, whole or not at all.
    ///
    /// # Errors
    ///
    /// As [`PlayerFolder::write`], and where no random bytes can be had for a key.
    pub fn write_protected(&mut self, name: &str, bytes: &[u8]) -> AbyssResult<()> {
        let key = self.key(true)?.ok_or_else(|| {
            crate::error::AbyssError::InvalidEncryption("no key was made for it".to_owned())
        })?;
        let mut sealed = vec![0; bytes.len() + OVERHEAD];
        encryption::encrypt(&key, bytes, &mut sealed)?;
        self.write_with(name, &sealed, true)
    }

    /// The file `name`, written by [`PlayerFolder::write_protected`], decrypted; `None` where there
    /// is none, or it cannot be opened (see the module's notes), kept until the next read.
    ///
    /// # Errors
    ///
    /// As [`PlayerFolder::read`].
    pub fn read_protected(&mut self, name: &str) -> AbyssResult<Option<&[u8]>> {
        let Some(sealed) = self.read(name)?.map(<[u8]>::to_vec) else {
            return Ok(None);
        };
        let Some(key) = self.key(false)? else {
            warn!("{name} cannot be opened: the key it was kept with is gone, so it is none");
            return Ok(None);
        };
        let mut opened = vec![0; sealed.len().saturating_sub(OVERHEAD)];
        if !encryption::decrypt(&key, &sealed, &mut opened)? {
            warn!(
                "{name} cannot be opened: it was changed, or kept with another key, so it is none"
            );
            return Ok(None);
        }
        self.read = opened;
        Ok(Some(&self.read))
    }

    /// Whether the platform keeps the key of the folder's protected files safe: true for a game on
    /// its own on Windows, macOS, iOS and Android; false on a Linux, in a browser and in an
    /// editor, where the key is kept in the folder. Makes the key, a game's, where it has none.
    ///
    /// # Errors
    ///
    /// As [`PlayerFolder::write_protected`].
    pub fn is_protected(&mut self) -> AbyssResult<bool> {
        if self.keeper == Keeper::Folder {
            return Ok(false);
        }
        self.key(true)?;
        Ok(self.key.safe)
    }

    /// The folder's key: kept by the platform, or in the folder; made where there is none and
    /// `make`, and kept as safe as the platform keeps it.
    fn key(&mut self, make: bool) -> AbyssResult<Option<[u8; KEY]>> {
        if let Some(bytes) = self.key.bytes {
            return Ok(Some(bytes));
        }
        let service = match &self.keeper {
            Keeper::Platform(service) => Some(service.clone()),
            Keeper::Folder => None,
        };

        if let Some(service) = &service {
            match vault::kept(service) {
                Ok(Some(key)) => return Ok(Some(self.hold(key, true))),
                Ok(None) => {}
                Err(why) => warn!("the platform's key of the player's protected files: {why}"),
            }
        }
        if let Some(kept) = self.read(KEY_FILE)?.map(<[u8]>::to_vec) {
            match kept.split_first() {
                Some((&AS_IT_IS, key)) if key.len() == KEY => {
                    let mut bytes = [0; KEY];
                    bytes.copy_from_slice(key);
                    let safe = self.give_to_platform(service.as_deref(), &bytes)?;
                    return Ok(Some(self.hold(bytes, safe)));
                }
                Some((&WRAPPED, wrapped)) if service.is_some() => match vault::unwrap(wrapped) {
                    Ok(key) => return Ok(Some(self.hold(key, true))),
                    Err(why) => warn!(
                        "the key of the player's protected files cannot be had, so they are none: {why}"
                    ),
                },
                _ => warn!("{KEY_FILE} holds no key, so the player's protected files are none"),
            }
        }
        if !make {
            return Ok(None);
        }

        let mut key = [0; KEY];
        encryption::fill_random(&mut key)?;
        let safe = match service.as_deref().map(|service| vault::keep(service, &key)) {
            Some(Ok(vault::Kept::InStore)) => true,
            Some(Ok(vault::Kept::Wrapped(wrapped))) => {
                self.write_with(KEY_FILE, &[&[WRAPPED][..], &wrapped].concat(), true)?;
                true
            }
            Some(Ok(vault::Kept::Nowhere)) | None => false,
            Some(Err(why)) => {
                warn!(
                    "the platform will not keep the key of the player's protected files, so it is kept in their folder: {why}"
                );
                false
            }
        };
        if !safe {
            self.write_with(KEY_FILE, &[&[AS_IT_IS][..], &key].concat(), true)?;
        }
        Ok(Some(self.hold(key, safe)))
    }

    /// Gives the platform a key kept as it is in the folder, where it keeps keys now - a Mac game
    /// signed ad hoc, then by a team, as an update can be - so the folder no longer holds it in the
    /// clear; whether it keeps it.
    fn give_to_platform(&mut self, service: Option<&str>, key: &[u8; KEY]) -> AbyssResult<bool> {
        match service.map(|service| vault::keep(service, key)) {
            Some(Ok(vault::Kept::InStore)) => {
                // The store gives the key back before the folder is read, so a file left over
                // where it cannot be deleted is passed over.
                let _ = self.delete(KEY_FILE);
                Ok(true)
            }
            Some(Ok(vault::Kept::Wrapped(wrapped))) => {
                self.write_with(KEY_FILE, &[&[WRAPPED][..], &wrapped].concat(), true)?;
                Ok(true)
            }
            Some(Ok(vault::Kept::Nowhere)) | None => Ok(false),
            Some(Err(why)) => {
                warn!(
                    "the platform will not keep the key of the player's protected files, so it stays in their folder: {why}"
                );
                Ok(false)
            }
        }
    }

    /// Holds `key` as the folder's, `safe` where the platform keeps it.
    fn hold(&mut self, key: [u8; KEY], safe: bool) -> [u8; KEY] {
        self.key = Key { bytes: Some(key), safe };
        key
    }
}

/// Makes `file`, as yet empty, readable and writable by its owner alone where the platform says
/// who owns a file.
pub(super) fn private(file: &fs::File) -> std::io::Result<()> {
    #[cfg(unix)]
    {
        use std::os::unix::fs::PermissionsExt;
        file.set_permissions(std::fs::Permissions::from_mode(0o600))?;
    }
    #[cfg(not(unix))]
    let _ = file;
    Ok(())
}

#[cfg(test)]
mod tests;
