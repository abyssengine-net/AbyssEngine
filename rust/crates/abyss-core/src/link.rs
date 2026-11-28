//! A web page a game opens: in the system's browser on a desktop, and in a new tab where the game
//! plays in a browser - an About screen's link to a site, a store page, a survey.
//!
//! **Web pages only.** A link is opened only where it is `http` or `https`, names a site, and holds
//! no space or control character, so a game cannot start another program through one, as a `file:`
//! link or a scheme a program registered would.
//!
//! **Handed on, not waited for.** What opens it is the platform's:
//! - Windows: `ShellExecuteW` with the `open` verb, on a thread of its own, since starting a browser
//!   can take longer than a frame; one it fails to open is said in the log.
//! - macOS: `open`, and elsewhere on Unix `xdg-open`, each the desktop's way to open a link with
//!   the browser the person picked.
//! - A browser: the page's `abyssOpenLink`, which opens a new tab, and where the browser refuses a
//!   tab no click or key asked for, opens it on the player's next click or key, which a page is
//!   always let do (`dotnet/build/player-web/page/abyss-web.js`).

use crate::error::{AbyssError, AbyssResult};

/// Opens `url`, a web page's link, as the module's notes say.
///
/// # Errors
///
/// [`AbyssError::InvalidLink`] for what is not a web page's link, saying why, and on the web for a
/// page that has no way to open one.
pub fn open(url: &str) -> AbyssResult<()> {
    hand_on(checked(url)?)
}

/// `url` where it is a web page's link; see the module's notes.
fn checked(url: &str) -> AbyssResult<&str> {
    if url.is_empty() {
        return Err(AbyssError::InvalidLink("an empty link opens nothing".to_owned()));
    }

    if url.chars().any(|c| c.is_whitespace() || c.is_control()) {
        return Err(AbyssError::InvalidLink(format!(
            "'{}' holds a space or a control character, which no link does",
            url.escape_debug()
        )));
    }

    let lower = url.to_ascii_lowercase();
    let Some(rest) = ["https://", "http://"].iter().find_map(|scheme| lower.strip_prefix(scheme))
    else {
        return Err(AbyssError::InvalidLink(format!(
            "'{url}' is not a web page's link: only http and https links are opened, so that a game \
             cannot start another program through one"
        )));
    };

    if rest.split(['/', '?', '#']).next().is_none_or(str::is_empty) {
        return Err(AbyssError::InvalidLink(format!("'{url}' names no site after its scheme")));
    }

    Ok(url)
}

#[cfg(test)]
thread_local! {
    /// What a test's links were handed on as, in place of a browser opened for each.
    static OPENED: std::cell::RefCell<Vec<String>> = const { std::cell::RefCell::new(Vec::new()) };
}

#[cfg(test)]
fn hand_on(url: &str) -> AbyssResult<()> {
    OPENED.with(|opened| opened.borrow_mut().push(url.to_owned()));
    Ok(())
}

#[cfg(all(not(test), target_os = "windows"))]
fn hand_on(url: &str) -> AbyssResult<()> {
    use windows_sys::Win32::UI::Shell::ShellExecuteW;
    use windows_sys::Win32::UI::WindowsAndMessaging::SW_SHOWNORMAL;

    let link: Vec<u16> = url.encode_utf16().chain(std::iter::once(0)).collect();
    let said = url.to_owned();
    std::thread::Builder::new()
        .name("abyss link".to_owned())
        .spawn(move || {
            let verb: Vec<u16> = "open".encode_utf16().chain(std::iter::once(0)).collect();
            // SAFETY: the verb and the link are null-terminated and outlive the call; no window
            // owns what opens, and the parameters and folder are none.
            let done = unsafe {
                ShellExecuteW(
                    0,
                    verb.as_ptr(),
                    link.as_ptr(),
                    core::ptr::null(),
                    core::ptr::null(),
                    SW_SHOWNORMAL,
                )
            };
            // What it gives back is above 32 where it opened the link.
            if done <= 32 {
                bevy_log::warn!("{said} could not be opened: Windows said {done}");
            }
        })
        .map(|_| ())
        .map_err(|why| AbyssError::InvalidLink(format!("{url} could not be opened: {why}")))
}

#[cfg(all(not(test), unix, not(target_arch = "wasm32")))]
fn hand_on(url: &str) -> AbyssResult<()> {
    let opener = if cfg!(target_os = "macos") { "open" } else { "xdg-open" };
    let link = url.to_owned();
    std::thread::Builder::new()
        .name("abyss link".to_owned())
        .spawn(move || match std::process::Command::new(opener).arg(&link).status() {
            Ok(status) if status.success() => {}
            Ok(status) => {
                bevy_log::warn!("{link} could not be opened: {opener} ended with {status}")
            }
            Err(why) => {
                bevy_log::warn!("{link} could not be opened: {opener} did not start: {why}")
            }
        })
        .map(|_| ())
        .map_err(|why| AbyssError::InvalidLink(format!("{url} could not be opened: {why}")))
}

#[cfg(all(not(test), target_arch = "wasm32"))]
fn hand_on(url: &str) -> AbyssResult<()> {
    page::open_link(url).map_err(|_| {
        AbyssError::InvalidLink(
            "this page cannot open links: its abyss-web.js is older than the engine".to_owned(),
        )
    })
}

#[cfg(all(not(test), target_arch = "wasm32"))]
mod page {
    use wasm_bindgen::prelude::{JsValue, wasm_bindgen};

    #[wasm_bindgen]
    extern "C" {
        /// The page's way to open a link in a new tab; see the module's notes.
        #[wasm_bindgen(catch, js_name = abyssOpenLink)]
        pub fn open_link(url: &str) -> Result<(), JsValue>;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn opened() -> Vec<String> {
        OPENED.with(|opened| std::mem::take(&mut *opened.borrow_mut()))
    }

    fn refused(url: &str) -> String {
        match open(url) {
            Err(AbyssError::InvalidLink(why)) => why,
            other => panic!("{url} was not refused: {other:?}"),
        }
    }

    /// A web page's link is handed on as it was given, whatever case its scheme is in.
    #[test]
    fn a_web_pages_link_is_opened() {
        for url in [
            "https://abyssengine.net",
            "http://localhost:8791/",
            "HTTPS://Abyssengine.net/store?x=1#top",
        ] {
            open(url).unwrap();
        }
        assert_eq!(
            opened(),
            [
                "https://abyssengine.net",
                "http://localhost:8791/",
                "HTTPS://Abyssengine.net/store?x=1#top"
            ]
        );
    }

    /// What is not a web page's link is refused, saying why, and nothing is opened.
    #[test]
    fn what_is_no_web_pages_link_is_refused() {
        assert!(refused("").contains("empty"));
        assert!(refused("file:///C:/Windows/notepad.exe").contains("only http and https"));
        assert!(refused("javascript:alert(1)").contains("only http and https"));
        assert!(refused("steam://run/10").contains("only http and https"));
        assert!(refused("abyssengine.net").contains("only http and https"));
        assert!(refused("https://").contains("names no site"));
        assert!(refused("https:///path").contains("names no site"));
        assert!(refused("https://abyss engine.net").contains("space or a control character"));
        assert!(refused("https://abyssengine.net/\n").contains("space or a control character"));
        assert!(opened().is_empty());
    }
}
