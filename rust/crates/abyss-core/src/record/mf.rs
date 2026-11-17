//! Media Foundation's functions, loaded from Windows' own folder as a video is first made rather
//! than imported: a Windows without them — an N edition short of the Media Feature Pack — has no
//! `mfplat.dll`, and an engine that imported it would not load there at all. What is called through
//! them, the encoders' interfaces, are COM's, reached through the objects these make.

use core::ffi::c_void;
use std::sync::OnceLock;

use windows::Win32::Foundation::HMODULE;
use windows::Win32::Media::MediaFoundation::{
    IMFAttributes, IMFMediaBuffer, IMFMediaType, IMFSample, IMFSinkWriter,
};
use windows::Win32::System::LibraryLoader::{
    GetProcAddress, LOAD_LIBRARY_SEARCH_SYSTEM32, LoadLibraryExW,
};
use windows::core::{HRESULT, Interface, PCSTR, PCWSTR};

use crate::error::{AbyssError, AbyssResult};

type Startup = unsafe extern "system" fn(u32, u32) -> HRESULT;
type Shutdown = unsafe extern "system" fn() -> HRESULT;
type CreateAttributes = unsafe extern "system" fn(*mut *mut c_void, u32) -> HRESULT;
type CreateOne = unsafe extern "system" fn(*mut *mut c_void) -> HRESULT;
type CreateMemoryBuffer = unsafe extern "system" fn(u32, *mut *mut c_void) -> HRESULT;
type CreateSinkWriter =
    unsafe extern "system" fn(PCWSTR, *mut c_void, *mut c_void, *mut *mut c_void) -> HRESULT;
#[cfg(test)]
type CreateSourceReader =
    unsafe extern "system" fn(PCWSTR, *mut c_void, *mut *mut c_void) -> HRESULT;

/// Each function, found in `mfplat.dll` and `mfreadwrite.dll`, as their documentation declares it
/// (`mfapi.h` and `mfreadwrite.h`, as the `windows` crate 0.62.2 binds them in
/// `src/Windows/Win32/Media/MediaFoundation/mod.rs`).
pub(super) struct Functions {
    startup: Startup,
    shutdown: Shutdown,
    create_attributes: CreateAttributes,
    create_media_type: CreateOne,
    create_sample: CreateOne,
    create_memory_buffer: CreateMemoryBuffer,
    create_sink_writer: CreateSinkWriter,
    #[cfg(test)]
    create_source_reader: CreateSourceReader,
}

/// The functions, loaded once, or why they could not be.
pub(super) fn functions() -> AbyssResult<&'static Functions> {
    static LOADED: OnceLock<Result<Functions, String>> = OnceLock::new();
    LOADED.get_or_init(load).as_ref().map_err(|why| AbyssError::InvalidRecording(why.clone()))
}

fn load() -> Result<Functions, String> {
    let missing = |library: &str| {
        format!(
            "Windows has no {library}, Media Foundation's, so it cannot encode a video: on an N \
             edition of Windows, install the Media Feature Pack"
        )
    };
    let library = |name: &str| {
        let wide: Vec<u16> = name.encode_utf16().chain([0]).collect();
        // SAFETY: a null-terminated name, searched for in Windows' own folder alone.
        unsafe { LoadLibraryExW(PCWSTR(wide.as_ptr()), None, LOAD_LIBRARY_SEARCH_SYSTEM32) }
            .map_err(|_| missing(name))
    };
    let (platform, readwrite) = (library("mfplat.dll")?, library("mfreadwrite.dll")?);

    fn found<F: Copy>(module: HMODULE, name: &'static [u8]) -> Result<F, String> {
        // SAFETY: a null-terminated name, in a module loaded and never let go of.
        let address = unsafe { GetProcAddress(module, PCSTR(name.as_ptr())) };
        let address = address.ok_or_else(|| {
            let name = String::from_utf8_lossy(&name[..name.len() - 1]);
            format!("Media Foundation has no {name}, so it cannot encode a video")
        })?;
        debug_assert_eq!(size_of::<F>(), size_of_val(&address));
        // SAFETY: the function the name is, of the type its header declares.
        Ok(unsafe { core::mem::transmute_copy(&address) })
    }

    Ok(Functions {
        startup: found(platform, b"MFStartup\0")?,
        shutdown: found(platform, b"MFShutdown\0")?,
        create_attributes: found(platform, b"MFCreateAttributes\0")?,
        create_media_type: found(platform, b"MFCreateMediaType\0")?,
        create_sample: found(platform, b"MFCreateSample\0")?,
        create_memory_buffer: found(platform, b"MFCreateMemoryBuffer\0")?,
        create_sink_writer: found(readwrite, b"MFCreateSinkWriterFromURL\0")?,
        #[cfg(test)]
        create_source_reader: found(readwrite, b"MFCreateSourceReaderFromURL\0")?,
    })
}

/// An object a function made, or the error it gave, as `what` failed.
fn made<T: Interface>(result: HRESULT, made: *mut c_void, what: &str) -> AbyssResult<T> {
    result.ok().map_err(|error| failed(what, &error))?;
    // SAFETY: a COM object the call made and handed over, its one reference now this one's.
    Ok(unsafe { T::from_raw(made) })
}

/// What a call to Media Foundation that failed says.
pub(super) fn failed(what: &str, error: &windows::core::Error) -> AbyssError {
    AbyssError::InvalidRecording(format!("Media Foundation could not {what}: {error}"))
}

impl Functions {
    /// Starts Media Foundation on this thread, its version this binding was made for.
    pub(super) fn startup(&self) -> AbyssResult<()> {
        use windows::Win32::Media::MediaFoundation::{MF_VERSION, MFSTARTUP_FULL};
        // SAFETY: as documented; shut down once for each start.
        unsafe { (self.startup)(MF_VERSION, MFSTARTUP_FULL) }
            .ok()
            .map_err(|error| failed("start", &error))
    }

    /// Shuts down what one [`startup`](Self::startup) started.
    pub(super) fn shutdown(&self) {
        // SAFETY: after a start that succeeded.
        let _ = unsafe { (self.shutdown)() };
    }

    pub(super) fn attributes(&self, room: u32) -> AbyssResult<IMFAttributes> {
        let mut out = core::ptr::null_mut();
        // SAFETY: an out pointer for the object made.
        made(unsafe { (self.create_attributes)(&raw mut out, room) }, out, "make attributes")
    }

    pub(super) fn media_type(&self) -> AbyssResult<IMFMediaType> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        made(unsafe { (self.create_media_type)(&raw mut out) }, out, "make a media type")
    }

    pub(super) fn sample(&self) -> AbyssResult<IMFSample> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        made(unsafe { (self.create_sample)(&raw mut out) }, out, "make a sample")
    }

    pub(super) fn memory_buffer(&self, length: u32) -> AbyssResult<IMFMediaBuffer> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        made(unsafe { (self.create_memory_buffer)(length, &raw mut out) }, out, "make a buffer")
    }

    /// A writer of the file at `url`, made with `attributes`.
    pub(super) fn sink_writer(
        &self,
        url: &windows::core::HSTRING,
        attributes: &IMFAttributes,
    ) -> AbyssResult<IMFSinkWriter> {
        let mut out = core::ptr::null_mut();
        // SAFETY: a null-terminated path, no byte stream, and attributes alive for the call.
        let result = unsafe {
            (self.create_sink_writer)(
                PCWSTR(url.as_ptr()),
                core::ptr::null_mut(),
                attributes.as_raw(),
                &raw mut out,
            )
        };
        made(result, out, "open the file to write it")
    }

    /// A reader of the file at `url`, made with `attributes`.
    #[cfg(test)]
    pub(super) fn source_reader(
        &self,
        url: &windows::core::HSTRING,
        attributes: &IMFAttributes,
    ) -> AbyssResult<windows::Win32::Media::MediaFoundation::IMFSourceReader> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        let result = unsafe {
            (self.create_source_reader)(PCWSTR(url.as_ptr()), attributes.as_raw(), &raw mut out)
        };
        made(result, out, "open the file to read it")
    }
}
