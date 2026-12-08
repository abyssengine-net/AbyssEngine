//! A player's own data: what a game keeps for whoever plays it (their settings, rebound keys,
//! later their saves) in a folder of theirs, and the one place in the engine that knows where
//! that folder is and how a file is written there.
//!
//! # One place, for every platform
//!
//! A game asks for a file by name (`input.json`, `graphics.json`, `replays/level1.bin`), and
//! [`PlayerFolder`] says where it is: on Windows `%LOCALAPPDATA%\Company\Product`, on macOS
//! `~/Library/Application Support/Company/Product`, elsewhere `$XDG_DATA_HOME/Company/Product`
//! (`~/.local/share` where that is unset); see [`folder_for`]. A platform that stores a player's
//! data another way, a browser's storage or a console's, is one more implementation of this, and
//! nothing that saves a file changes.
//!
//! An editor keeps what a game it plays saves apart from what the built game saves, in the
//! project's own folder ([`PlayerFolder::use_folder`]), so trying a Controls screen in the editor
//! changes nothing a player of the built game has.
//!
//! # A file is never half written
//!
//! A file is written beside itself and moved over the old one once complete
//! ([`PlayerFolder::write`]), so a game that stops while saving leaves the previous file rather
//! than a mix of both. Moving over a file replaces it on every platform the standard library runs
//! on (`std::fs::rename`).
//!
//! # Protected files
//!
//! A player's private settings are written encrypted with a key the platform keeps safe where it
//! can ([`protected`]): [`PlayerFolder::write_protected`] and [`PlayerFolder::read_protected`].
//!
//! # What a name may be
//!
//! A path under the folder, its parts joined by `/`: never absolute, never `..`, and no part a
//! name a file cannot have on some platform. So a game's file name is the same everywhere, and
//! none reaches outside the folder.

use std::path::{Path, PathBuf};

// A disk's files, or in a browser the page's, which it keeps (see `crate::web`): the same calls.
#[cfg(target_arch = "wasm32")]
use crate::web as fs;
#[cfg(not(target_arch = "wasm32"))]
use std::fs;

use bevy_app::App;
use bevy_ecs::resource::Resource;

use crate::error::{AbyssError, AbyssResult};

/// Where a world keeps its player's data, and what it read last; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct PlayerFolder {
    folder: Option<PathBuf>,
    read: Vec<u8>,
    /// Who keeps the key of its protected files, and the key once had; see [`protected`].
    keeper: protected::Keeper,
    key: protected::Key,
}

pub mod protected;
mod vault;

/// Installs the folder, none yet, into every world.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<PlayerFolder>();
}

impl PlayerFolder {
    /// Keeps the player's data in `folder`, or nowhere: what an editor says of a game it plays.
    pub fn use_folder(&mut self, folder: Option<PathBuf>) {
        self.folder = folder;
        self.keeper = protected::Keeper::Folder;
        self.key = protected::Key::default();
    }

    /// Keeps the player's data where a game called `product`, made by `company`, keeps it on this
    /// platform; see [`folder_for`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPlayerData`] where this platform says nowhere.
    pub fn use_game(&mut self, company: &str, product: &str) -> AbyssResult<()> {
        let folder = folder_for(company, product).ok_or_else(|| {
            AbyssError::InvalidPlayerData(
                "this platform says nowhere for a player's data to be kept".to_owned(),
            )
        })?;
        self.folder = Some(folder);
        self.keeper = protected::Keeper::Platform(vault::service(company, product));
        self.key = protected::Key::default();
        Ok(())
    }

    /// The folder, if there is one.
    pub fn folder(&self) -> Option<&Path> {
        self.folder.as_deref()
    }

    /// Writes `bytes` as the file `name`, whole or not at all, making the folders it is in.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPlayerData`] for no folder, a name that is not one, or a file the
    /// platform will not write.
    pub fn write(&self, name: &str, bytes: &[u8]) -> AbyssResult<()> {
        self.write_with(name, bytes, false)
    }

    /// [`PlayerFolder::write`], the file readable by its owner alone where `private` and the
    /// platform says who owns a file.
    fn write_with(&self, name: &str, bytes: &[u8], private: bool) -> AbyssResult<()> {
        let path = self.path(name)?;
        let refused = |why: std::io::Error| {
            AbyssError::InvalidPlayerData(format!("{name} cannot be written: {why}"))
        };
        if let Some(parent) = path.parent() {
            fs::create_dir_all(parent).map_err(refused)?;
        }

        let mut writing = path.clone().into_os_string();
        writing.push(".writing");
        let writing = PathBuf::from(writing);
        {
            use std::io::Write;
            let mut file = fs::File::create(&writing).map_err(refused)?;
            if private {
                protected::private(&file).map_err(refused)?;
            }
            file.write_all(bytes).map_err(refused)?;
            file.sync_all().map_err(refused)?;
        }
        fs::rename(&writing, &path).map_err(refused)
    }

    /// The file `name`, or `None` where there is none, kept until the next read.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPlayerData`] for no folder, a name that is not one, or a file the
    /// platform will not read.
    pub fn read(&mut self, name: &str) -> AbyssResult<Option<&[u8]>> {
        let path = self.path(name)?;
        match fs::read(&path) {
            Ok(bytes) => {
                self.read = bytes;
                Ok(Some(&self.read))
            }
            Err(why) if why.kind() == std::io::ErrorKind::NotFound => Ok(None),
            Err(why) => Err(AbyssError::InvalidPlayerData(format!("{name} cannot be read: {why}"))),
        }
    }

    /// Deletes the file `name`, returning whether there was one.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPlayerData`] for no folder, a name that is not one, or a file the
    /// platform will not delete.
    pub fn delete(&self, name: &str) -> AbyssResult<bool> {
        let path = self.path(name)?;
        match fs::remove_file(&path) {
            Ok(()) => Ok(true),
            Err(why) if why.kind() == std::io::ErrorKind::NotFound => Ok(false),
            Err(why) => {
                Err(AbyssError::InvalidPlayerData(format!("{name} cannot be deleted: {why}")))
            }
        }
    }

    /// Where the file `name` is.
    fn path(&self, name: &str) -> AbyssResult<PathBuf> {
        let Some(folder) = &self.folder else {
            return Err(AbyssError::InvalidPlayerData(format!(
                "{name} has nowhere to be: no folder for the player's data was said"
            )));
        };
        Ok(folder.join(checked(name)?))
    }
}

/// `name` as a path under the folder, or why it is none; see the module's notes.
fn checked(name: &str) -> AbyssResult<PathBuf> {
    let refused = |why: &str| {
        Err(AbyssError::InvalidPlayerData(format!("{name:?} is no player file: {why}")))
    };
    if name.is_empty() {
        return refused("it is empty");
    }
    let mut path = PathBuf::new();
    for part in name.split('/') {
        if part.is_empty() || part == "." || part == ".." {
            return refused("a part of it is empty, . or ..");
        }
        if part.chars().any(|c| c.is_control() || "<>:\"\\|?*".contains(c)) {
            return refused("a part of it has a character a file's name cannot");
        }
        if part.ends_with('.') || part.ends_with(' ') {
            return refused("a part of it ends with a dot or a space");
        }
        path.push(part);
    }
    Ok(path)
}

/// Where a game called `product`, made by `company`, keeps its players' data on this platform -
/// the company's folder left out where it says none - or `None` where the platform says nowhere.
/// A character a folder's name cannot have is written `_`.
pub fn folder_for(company: &str, product: &str) -> Option<PathBuf> {
    let base = base_folder()?;
    let mut folder = base;
    let company = sanitized(company);
    if !company.is_empty() {
        folder.push(company);
    }
    let product = sanitized(product);
    folder.push(if product.is_empty() { "Game".to_owned() } else { product });
    Some(folder)
}

/// The folder a browser keeps a game's data for its player in: the folder of the page's disk the
/// page keeps (see `crate::web`).
#[cfg(target_arch = "wasm32")]
fn base_folder() -> Option<PathBuf> {
    Some(PathBuf::from(crate::web::DATA))
}

/// The folder Android keeps a game's data in: the app's own, its internal storage, which only it
/// reads and which goes with it.
#[cfg(target_os = "android")]
fn base_folder() -> Option<PathBuf> {
    bevy_android::ANDROID_APP.get().and_then(|app| app.internal_data_path())
}

/// The folder this platform keeps applications' data for a user in.
#[cfg(not(any(target_arch = "wasm32", target_os = "android")))]
fn base_folder() -> Option<PathBuf> {
    base_on(std::env::consts::OS, |name| std::env::var_os(name))
}

/// The folder the platform `os`, as [`std::env::consts::OS`] names it, keeps applications' data for
/// a user in, its environment's variables as `var` reads them; `None` where they say none.
///
/// iOS's is the app's own container, its `HOME`, under `Library/Application Support`, as a Mac
/// user's is: iOS's sandbox lets an app write in its container's `Library`, `Documents` and `tmp`
/// alone, and refuses a `.local` folder as `Operation not permitted`.
#[cfg(any(test, not(any(target_arch = "wasm32", target_os = "android"))))]
fn base_on(os: &str, var: impl Fn(&str) -> Option<std::ffi::OsString>) -> Option<PathBuf> {
    let from = |name: &str| var(name).filter(|value| !value.is_empty()).map(PathBuf::from);
    match os {
        "windows" => from("LOCALAPPDATA"),
        "macos" | "ios" => {
            from("HOME").map(|home| home.join("Library").join("Application Support"))
        }
        _ => from("XDG_DATA_HOME")
            .or_else(|| from("HOME").map(|home| home.join(".local").join("share"))),
    }
}

/// `name` with what a folder's name cannot have written `_`, and the dots and spaces it cannot end
/// with taken off.
fn sanitized(name: &str) -> String {
    let written: String = name
        .trim()
        .chars()
        .map(|c| if c.is_control() || "<>:\"/\\|?*".contains(c) { '_' } else { c })
        .collect();
    written.trim_end_matches(['.', ' ']).to_owned()
}

#[cfg(test)]
mod tests;
