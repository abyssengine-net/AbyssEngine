//! Which of an Android app's APKs holds the game's pack.
//!
//! An app installed from an App Bundle, as Google Play installs one, is split into APKs in one
//! folder: `base.apk`, which holds the base module's assets and with them the game's pack, and a
//! split for each configuration the phone needs, `split_config.arm64_v8a.apk` holding the native
//! libraries for its processor among them. The player finds an APK by the library its code was
//! loaded from, which on such an install is that split, holding no assets. An APK installed whole,
//! as Build And Run installs one, is `base.apk` too.

use std::path::{Path, PathBuf};

/// The APK holding the game's assets, given `found`, the APK the player's library was loaded
/// from: the `base.apk` beside it where `found` is a split of the app, else `found` itself.
pub(crate) fn holding_assets(found: &Path) -> PathBuf {
    let split = found
        .file_name()
        .and_then(|name| name.to_str())
        .is_some_and(|name| name.starts_with("split_") && name.ends_with(".apk"));
    match found.parent() {
        Some(folder) if split => folder.join("base.apk"),
        _ => found.to_path_buf(),
    }
}

#[cfg(test)]
mod tests {
    use std::path::{Path, PathBuf};

    use super::holding_assets;

    /// A split's library is answered with the base APK beside it, which holds the pack; an APK
    /// installed whole is its own answer.
    #[test]
    fn a_split_s_assets_are_in_the_base_apk_beside_it() {
        let folder = "/data/app/~~FEX8==/net.nullsoftware.iaptests-Su5b==";
        assert_eq!(
            holding_assets(Path::new(&format!("{folder}/split_config.arm64_v8a.apk"))),
            PathBuf::from(format!("{folder}/base.apk"))
        );
        assert_eq!(
            holding_assets(Path::new(&format!("{folder}/base.apk"))),
            PathBuf::from(format!("{folder}/base.apk"))
        );
        assert_eq!(holding_assets(Path::new("game.apk")), PathBuf::from("game.apk"));
    }
}
