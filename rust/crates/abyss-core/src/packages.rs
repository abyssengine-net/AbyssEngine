//! Packages: folders beside a project's own, each with its own `assets` and `shaders` folder, and
//! how a path names a file in one.
//!
//! # A path in a package
//!
//! A file of the project's own assets is named by its path under `assets`: `models/rock.glb`. A
//! package's file is named the same way under the package's `assets`, after the package's id and
//! `://`: `acme.physics://models/rock.glb`. A project shader is named by its path under `shaders`
//! (`glow.wgsl`, written `shaders/glow.wgsl` beside the assets, as a material file and a pack name
//! it), and a package's the same way after its id: `acme.physics://glow.wgsl`, written
//! `acme.physics://shaders/glow.wgsl`.
//!
//! # Which packages there are
//!
//! [`Packages`] is the world's table of them: an id and the folder holding its `assets` and
//! `shaders`. It changes as a package is added or removed while the world runs, so a package
//! installed in the editor is readable at once.
//!
//! One Bevy asset source serves them all. Bevy builds its asset sources once, when its asset
//! plugin is added, and cannot add one afterwards (bevy_asset 0.20.1, `src/lib.rs:576-642` and
//! `src/server/mod.rs:76`), so a Bevy source per package would be fixed when the world was
//! created. So the engine registers one, [`SOURCE`], whose reader looks the package up in the
//! table for each file read; a path is handed to Bevy as [`to_bevy`] writes it.

use std::collections::HashMap;
use std::path::{Path, PathBuf};
use std::sync::{Arc, RwLock};

use bevy_asset::AssetPath;
use bevy_asset::io::{
    AssetReader, AssetReaderError, AssetSourceBuilder, AssetSourceId, PathStream, Reader, VecReader,
};
use bevy_ecs::resource::Resource;

use crate::error::{AbyssError, AbyssResult};
use crate::pack::reader::SharedPacks;

/// What comes between a package's id and the path in it.
pub const SEPARATOR: &str = "://";

/// The name of the one asset source of Bevy's that every package's files are read through.
pub const SOURCE: &str = "packages";

/// What a game's shader is named by beside the assets, before its path in the `shaders` folder.
const SHADERS: &str = "shaders/";

/// Whether `id` is a package's id: two or more words joined by dots - a publisher's, then the
/// package's own, `acme.physics` - each of lowercase letters, digits and `-`, starting with a
/// letter.
///
/// The dot keeps an id from ever being one of the names Bevy keeps for its own sources,
/// `embedded` among them (bevy_asset 0.20.1, `src/lib.rs:364`), or [`SOURCE`].
pub fn is_id(id: &str) -> bool {
    let words: Vec<&str> = id.split('.').collect();
    words.len() >= 2
        && words.iter().all(|word| {
            word.starts_with(|c: char| c.is_ascii_lowercase())
                && word.chars().all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '-')
        })
}

/// The package a path names a file of, and the path in it: `("acme.physics", "models/rock.glb")`
/// for `acme.physics://models/rock.glb`; `None` for a path of the project's own.
pub fn split(path: &str) -> Option<(&str, &str)> {
    path.split_once(SEPARATOR)
}

/// The path `rest` in the package `package`, or in the project's own where `package` is `None`.
pub fn join(package: Option<&str>, rest: &str) -> String {
    match package {
        Some(package) => format!("{package}{SEPARATOR}{rest}"),
        None => rest.to_owned(),
    }
}

/// A path as Bevy's asset server is given it: one of the project's as it is, and one of a
/// package's in [`SOURCE`], under the package's id - `packages://acme.physics/models/rock.glb` -
/// with its label, if it has one, kept.
pub fn to_bevy(path: &str) -> String {
    match split(path) {
        Some((package, rest)) => format!("{SOURCE}{SEPARATOR}{package}/{rest}"),
        None => path.to_owned(),
    }
}

/// A path Bevy's asset server holds, without its label, as the engine names it: the other way
/// from [`to_bevy`].
pub fn from_bevy(path: &AssetPath) -> String {
    let inside = path.path().to_string_lossy().replace('\\', "/");
    match path.source() {
        AssetSourceId::Name(source) if &**source == SOURCE => match inside.split_once('/') {
            Some((package, rest)) => join(Some(package), rest),
            None => inside,
        },
        _ => inside,
    }
}

/// What the shader at `shader` - its path in a `shaders` folder - is named by beside the assets:
/// `shaders/glow.wgsl` for `glow.wgsl`, `acme.physics://shaders/noise.wgsl` for
/// `acme.physics://noise.wgsl`.
pub fn shader_named(shader: &str) -> String {
    match split(shader) {
        Some((package, rest)) => join(Some(package), &format!("{SHADERS}{rest}")),
        None => format!("{SHADERS}{shader}"),
    }
}

/// The path in its `shaders` folder of the shader `name` names beside the assets - the other way
/// from [`shader_named`] - or `None` where `name` names no file of a `shaders` folder.
pub fn shader_in(name: &str) -> Option<String> {
    match split(name) {
        Some((package, rest)) => rest.strip_prefix(SHADERS).map(|rest| join(Some(package), rest)),
        None => name.strip_prefix(SHADERS).map(str::to_owned),
    }
}

/// The world's packages: each one's id and the folder its `assets` and `shaders` are in, shared
/// with the reader Bevy's asset server reads them through on its own threads.
#[derive(Resource, Clone, Default, Debug)]
pub struct Packages(Arc<RwLock<HashMap<String, PathBuf>>>);

impl Packages {
    /// Says the package `id` is the folder `folder`, in place of any folder it was.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPackage`] for an id that is not one; see [`is_id`].
    pub fn put(&self, id: &str, folder: PathBuf) -> AbyssResult<()> {
        if !is_id(id) {
            return Err(AbyssError::InvalidPackage(format!(
                "`{id}` is not a package's id: two or more words of lowercase letters, digits and \
                 `-` joined by dots, such as `acme.physics`"
            )));
        }
        if let Ok(mut held) = self.0.write() {
            held.insert(id.to_owned(), folder);
        }
        Ok(())
    }

    /// Takes the package `id` out; whether there was one.
    pub fn take_out(&self, id: &str) -> bool {
        self.0.write().is_ok_and(|mut held| held.remove(id).is_some())
    }

    /// The folder of the package `id`, if there is one.
    pub fn folder(&self, id: &str) -> Option<PathBuf> {
        self.0.read().ok()?.get(id).cloned()
    }

    /// Every package's id and folder, by id.
    pub fn all(&self) -> Vec<(String, PathBuf)> {
        let mut all: Vec<(String, PathBuf)> = self
            .0
            .read()
            .map(|held| held.iter().map(|(id, folder)| (id.clone(), folder.clone())).collect())
            .unwrap_or_default();
        all.sort();
        all
    }
}

/// Where the files a path names are on disk: the project's `assets` and `shaders` folders, and
/// each package's.
#[derive(Clone, Debug)]
pub struct Roots {
    /// The project's asset root.
    pub assets: PathBuf,
    /// The project's `shaders` folder.
    pub shaders: PathBuf,
    /// The packages, by id.
    pub packages: Packages,
}

impl Roots {
    /// The file the asset path `path` names: under the project's asset root, or under its
    /// package's `assets` folder. The path is checked as every load's is first.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path that leaves its folder, and
    /// [`AbyssError::InvalidPackage`] for one naming a package there is none of.
    pub fn asset_file(&self, path: &str) -> AbyssResult<PathBuf> {
        self.file(path, "assets", &self.assets)
    }

    /// The file the shader path `path` names: under the project's `shaders` folder, or under its
    /// package's.
    ///
    /// # Errors
    ///
    /// As [`asset_file`](Self::asset_file).
    pub fn shader_file(&self, path: &str) -> AbyssResult<PathBuf> {
        self.file(path, "shaders", &self.shaders)
    }

    /// Every `shaders` folder: the project's, named from as it is, and each package's, named from
    /// after its id and [`SEPARATOR`].
    pub fn shader_folders(&self) -> Vec<(String, PathBuf)> {
        std::iter::once((String::new(), self.shaders.clone()))
            .chain(
                self.packages
                    .all()
                    .into_iter()
                    .map(|(id, folder)| (format!("{id}{SEPARATOR}"), folder.join("shaders"))),
            )
            .collect()
    }

    fn file(&self, path: &str, kind: &str, own: &Path) -> AbyssResult<PathBuf> {
        crate::asset::validate_path(path)?;
        match split(path) {
            None => Ok(own.join(path)),
            Some((package, rest)) => {
                let folder = self.packages.folder(package).ok_or_else(|| {
                    AbyssError::InvalidPackage(format!(
                        "`{path}` is in the package `{package}`, which this project does not have"
                    ))
                })?;
                Ok(folder.join(kind).join(rest))
            }
        }
    }
}

/// The reader of [`SOURCE`]: a path's first folder is the package's id, the rest its path under
/// the package's `assets` - read out of a pack mounted first, by the name the engine gives it,
/// then from the folder.
struct PackageReader {
    packages: Packages,
    packs: SharedPacks,
}

impl PackageReader {
    /// The package and the path in it that `path`, as Bevy hands it to the reader, names.
    fn split(path: &Path) -> Option<(String, String)> {
        let path = path.to_string_lossy().replace('\\', "/");
        let (package, rest) = path.split_once('/')?;
        Some((package.to_owned(), rest.to_owned()))
    }

    fn file(&self, path: &Path) -> Result<PathBuf, AssetReaderError> {
        let missing = || AssetReaderError::NotFound(path.to_path_buf());
        let (package, rest) = Self::split(path).ok_or_else(missing)?;
        crate::asset::validate_path(&rest).map_err(|_| missing())?;
        let folder = self.packages.folder(&package).ok_or_else(missing)?;
        Ok(folder.join("assets").join(rest))
    }
}

impl AssetReader for PackageReader {
    /// A stylesheet is read with its logical properties physical ones, and its right-to-left twin
    /// from the same file (`crate::ui::logical`); its sounds as its own text, as the engine's
    /// loader reads them (`crate::ui::sound`); an image a sheet names as nothing, as the engine's
    /// loader reads it (`crate::ui::sheet_image`); anything else as it is. A game built without
    /// the interface has no stylesheet.
    async fn read<'a>(&'a self, path: &'a Path) -> Result<Box<dyn Reader + 'a>, AssetReaderError> {
        #[cfg(feature = "ui")]
        if crate::ui::sheet_image::reads_as_nothing(path) {
            return Ok(Box::new(VecReader::new(Vec::new())));
        }
        #[cfg(feature = "ui")]
        let (file, sheet) = match crate::ui::logical::sheet_file(path) {
            Some((file, right_to_left)) => (file, Some(right_to_left)),
            None => (crate::ui::sound::sheet_of(path).unwrap_or_else(|| path.to_path_buf()), None),
        };
        #[cfg(not(feature = "ui"))]
        let file = path.to_path_buf();
        let bytes = self.bytes(&file).map_err(|error| match error {
            AssetReaderError::NotFound(_) => AssetReaderError::NotFound(path.to_path_buf()),
            other => other,
        })?;
        #[cfg(feature = "ui")]
        let bytes = match sheet {
            Some(right_to_left) => {
                // As the engine names it: `acme.demo://ui/menu.css` for `acme.demo/ui/menu.css`.
                let named = Self::split(&file)
                    .map_or_else(String::new, |(package, rest)| join(Some(&package), &rest));
                crate::ui::logical::physical_bytes(bytes, right_to_left, &named)
            }
            None => bytes,
        };
        Ok(Box::new(VecReader::new(bytes)))
    }

    /// None: a package's file has no `.meta` of Bevy's, as the project's have none.
    async fn read_meta<'a>(
        &'a self,
        path: &'a Path,
    ) -> Result<Box<dyn Reader + 'a>, AssetReaderError> {
        Err(AssetReaderError::NotFound(path.to_path_buf()))
    }

    /// None: nothing loads a package's folder whole.
    async fn read_directory<'a>(
        &'a self,
        path: &'a Path,
    ) -> Result<Box<PathStream>, AssetReaderError> {
        Err(AssetReaderError::NotFound(path.to_path_buf()))
    }

    async fn is_directory<'a>(&'a self, path: &'a Path) -> Result<bool, AssetReaderError> {
        Ok(self.file(path)?.is_dir())
    }
}

impl PackageReader {
    /// The whole of the file at `path`, from a pack mounted or the package's folder.
    fn bytes(&self, path: &Path) -> Result<Vec<u8>, AssetReaderError> {
        if let Some((package, rest)) = Self::split(path) {
            match self.packs.raw(&join(Some(&package), &rest)) {
                Some(Ok(bytes)) => return Ok(bytes),
                Some(Err(broken)) => {
                    return Err(AssetReaderError::Io(Arc::new(std::io::Error::other(
                        broken.to_string(),
                    ))));
                }
                None => {}
            }
        }

        let file = self.file(path)?;
        match std::fs::read(&file) {
            Ok(bytes) => Ok(bytes),
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => {
                Err(AssetReaderError::NotFound(path.to_path_buf()))
            }
            Err(error) => Err(AssetReaderError::Io(Arc::new(error))),
        }
    }
}

/// [`SOURCE`], reading the packages `packages` holds and the packs `packs` mounts.
pub fn source(packages: Packages, packs: SharedPacks) -> AssetSourceBuilder {
    AssetSourceBuilder::new(move || {
        Box::new(PackageReader { packages: packages.clone(), packs: packs.clone() })
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// An id is two or more words of lowercase letters, digits and `-` joined by dots, each
    /// starting with a letter; nothing else is one, Bevy's own source names among them.
    #[test]
    fn an_id_is_dotted_lowercase_words() {
        for id in ["acme.physics", "acme.physics-extras", "a1.b2.c3", "studio.ui-kit2"] {
            assert!(is_id(id), "{id}");
        }
        for id in [
            "",
            "acme",
            "embedded",
            "packages",
            "Acme.physics",
            "acme..physics",
            ".acme",
            "acme.",
            "acme.1physics",
            "acme.phys_ics",
            "acme physics.x",
            "acme.-x",
        ] {
            assert!(!is_id(id), "{id}");
        }
    }

    /// A path in a package is split at its first `://`, joined the same way, and handed to Bevy in
    /// the one source under the package's id, label kept; Bevy's path read back is the engine's.
    #[test]
    fn a_package_s_path_is_split_joined_and_handed_to_bevy() {
        assert_eq!(
            split("acme.physics://models/rock.glb"),
            Some(("acme.physics", "models/rock.glb"))
        );
        assert_eq!(split("models/rock.glb"), None);
        assert_eq!(join(Some("acme.physics"), "models/rock.glb"), "acme.physics://models/rock.glb");
        assert_eq!(join(None, "models/rock.glb"), "models/rock.glb");

        assert_eq!(
            to_bevy("acme.physics://models/rock.glb#Textures/Bark"),
            "packages://acme.physics/models/rock.glb#Textures/Bark"
        );
        assert_eq!(to_bevy("ui/menu.css"), "ui/menu.css");

        let bevy = AssetPath::parse("packages://acme.physics/ui/menu.css#[2]");
        assert_eq!(from_bevy(&bevy), "acme.physics://ui/menu.css");
        assert_eq!(from_bevy(&AssetPath::parse("ui/menu.css#[0]")), "ui/menu.css");
        assert_eq!(from_bevy(&AssetPath::parse("other://ui/menu.css")), "ui/menu.css");
    }

    /// A shader is named beside the assets after its `shaders` folder, the game's or a package's,
    /// and back; what names no file of a `shaders` folder is none.
    #[test]
    fn a_shader_is_named_after_its_shaders_folder() {
        assert_eq!(shader_named("glow.wgsl"), "shaders/glow.wgsl");
        assert_eq!(
            shader_named("acme.physics://fx/noise.wgsl"),
            "acme.physics://shaders/fx/noise.wgsl"
        );
        assert_eq!(shader_in("shaders/glow.wgsl").as_deref(), Some("glow.wgsl"));
        assert_eq!(
            shader_in("acme.physics://shaders/fx/noise.wgsl").as_deref(),
            Some("acme.physics://fx/noise.wgsl")
        );
        assert_eq!(shader_in("textures/glow.png"), None);
        assert_eq!(shader_in("acme.physics://textures/glow.png"), None);
    }

    /// The table holds each package's folder by id, a second put replacing the first, refuses an id
    /// that is not one, and says whether a package was there to take out; every file is found
    /// under the project's folders or its package's, a path leaving its folder or naming a package
    /// there is none of refused.
    #[test]
    fn packages_are_put_in_taken_out_and_their_files_found() {
        let packages = Packages::default();
        packages.put("acme.physics", PathBuf::from("first")).unwrap();
        packages.put("acme.physics", PathBuf::from("pkg")).unwrap();
        packages.put("acme.math", PathBuf::from("math")).unwrap();
        assert!(matches!(
            packages.put("acme", PathBuf::from("x")),
            Err(AbyssError::InvalidPackage(_))
        ));
        assert_eq!(
            packages.all(),
            [
                ("acme.math".to_owned(), PathBuf::from("math")),
                ("acme.physics".to_owned(), PathBuf::from("pkg"))
            ]
        );

        let roots = Roots {
            assets: PathBuf::from("game/assets"),
            shaders: PathBuf::from("game/shaders"),
            packages: packages.clone(),
        };
        assert_eq!(
            roots.asset_file("models/rock.glb").unwrap(),
            Path::new("game/assets").join("models/rock.glb")
        );
        assert_eq!(
            roots.asset_file("acme.physics://models/rock.glb").unwrap(),
            Path::new("pkg").join("assets").join("models/rock.glb")
        );
        assert_eq!(
            roots.shader_file("glow.wgsl").unwrap(),
            Path::new("game/shaders").join("glow.wgsl")
        );
        assert_eq!(
            roots.shader_file("acme.physics://noise.wgsl").unwrap(),
            Path::new("pkg").join("shaders").join("noise.wgsl")
        );
        assert_eq!(
            roots.shader_folders(),
            [
                (String::new(), PathBuf::from("game/shaders")),
                ("acme.math://".to_owned(), Path::new("math").join("shaders")),
                ("acme.physics://".to_owned(), Path::new("pkg").join("shaders")),
            ]
        );
        assert!(matches!(
            roots.asset_file("acme.other://x.png"),
            Err(AbyssError::InvalidPackage(_))
        ));
        assert!(matches!(
            roots.asset_file("acme.physics://../x.png"),
            Err(AbyssError::InvalidAssetPath(_))
        ));
        assert!(matches!(roots.asset_file("Acme://x.png"), Err(AbyssError::InvalidAssetPath(_))));
        assert!(matches!(
            roots.asset_file("acme.physics://acme.math://x.png"),
            Err(AbyssError::InvalidAssetPath(_))
        ));

        assert!(packages.take_out("acme.physics"));
        assert!(!packages.take_out("acme.physics"));
        assert_eq!(packages.folder("acme.physics"), None);
        assert!(matches!(
            roots.asset_file("acme.physics://models/rock.glb"),
            Err(AbyssError::InvalidPackage(_))
        ));
    }
}
