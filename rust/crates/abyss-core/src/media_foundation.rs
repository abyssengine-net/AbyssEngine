//! Media Foundation, Windows' own encoders and decoders: what the editor records a video with
//! (`crate::record`) and what a game plays one with (`crate::video`).
//!
//! Its functions are loaded from Windows' own folder as a video is first made or played rather
//! than imported: a Windows without them - an N edition short of the Media Feature Pack - has no
//! `mfplat.dll`, and an engine that imported it would not load there at all. What is called through
//! them, the encoders' and decoders' interfaces, are COM's, reached through the objects these make.
//!
//! What fails says so as a message, which the caller makes the error of its own kind.

use core::ffi::c_void;
use std::sync::OnceLock;

use windows::Win32::Foundation::HMODULE;
use windows::Win32::Media::MediaFoundation::IMFAttributes;
#[cfg(feature = "editor")]
use windows::Win32::Media::MediaFoundation::{
    IMFMediaBuffer, IMFMediaType, IMFSample, IMFSinkWriter,
};
#[cfg(any(feature = "video", test))]
use windows::Win32::Media::MediaFoundation::{IMFMediaType as IMFReadType, IMFSourceReader};
use windows::Win32::System::Com::{COINIT_MULTITHREADED, CoInitializeEx, CoUninitialize};
use windows::Win32::System::LibraryLoader::{
    GetProcAddress, LOAD_LIBRARY_SEARCH_SYSTEM32, LoadLibraryExW,
};
use windows::core::{HRESULT, Interface, PCSTR, PCWSTR};

type Startup = unsafe extern "system" fn(u32, u32) -> HRESULT;
type Shutdown = unsafe extern "system" fn() -> HRESULT;
type CreateAttributes = unsafe extern "system" fn(*mut *mut c_void, u32) -> HRESULT;
type CreateOne = unsafe extern "system" fn(*mut *mut c_void) -> HRESULT;
#[cfg(feature = "editor")]
type CreateMemoryBuffer = unsafe extern "system" fn(u32, *mut *mut c_void) -> HRESULT;
#[cfg(feature = "editor")]
type CreateSinkWriter =
    unsafe extern "system" fn(PCWSTR, *mut c_void, *mut c_void, *mut *mut c_void) -> HRESULT;
#[cfg(any(feature = "video", test))]
type CreateSourceReader =
    unsafe extern "system" fn(PCWSTR, *mut c_void, *mut *mut c_void) -> HRESULT;
#[cfg(feature = "video")]
type CreateByteStream = unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> HRESULT;
#[cfg(feature = "video")]
type CreateStreamReader =
    unsafe extern "system" fn(*mut c_void, *mut c_void, *mut *mut c_void) -> HRESULT;
#[cfg(feature = "video")]
type CreateDeviceManager = unsafe extern "system" fn(*mut u32, *mut *mut c_void) -> HRESULT;

/// Each function, found in `mfplat.dll` and `mfreadwrite.dll`, as their documentation declares it
/// (`mfapi.h` and `mfreadwrite.h`, as the `windows` crate 0.62.2 binds them in
/// `src/Windows/Win32/Media/MediaFoundation/mod.rs`).
pub(crate) struct Functions {
    startup: Startup,
    shutdown: Shutdown,
    create_attributes: CreateAttributes,
    create_media_type: CreateOne,
    #[cfg(feature = "editor")]
    create_sample: CreateOne,
    #[cfg(feature = "editor")]
    create_memory_buffer: CreateMemoryBuffer,
    #[cfg(feature = "editor")]
    create_sink_writer: CreateSinkWriter,
    #[cfg(any(feature = "video", test))]
    create_source_reader: CreateSourceReader,
    #[cfg(feature = "video")]
    create_byte_stream: CreateByteStream,
    #[cfg(feature = "video")]
    create_stream_reader: CreateStreamReader,
    #[cfg(feature = "video")]
    create_device_manager: CreateDeviceManager,
}

/// The functions, loaded once, or why they could not be.
fn functions() -> Result<&'static Functions, String> {
    static LOADED: OnceLock<Result<Functions, String>> = OnceLock::new();
    LOADED.get_or_init(load).as_ref().map_err(Clone::clone)
}

fn load() -> Result<Functions, String> {
    let missing = |library: &str| {
        format!(
            "Windows has no {library}, Media Foundation's, so it can neither record nor play a \
             video: on an N edition of Windows, install the Media Feature Pack"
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
            format!("Media Foundation has no {name}, so it can neither record nor play a video")
        })?;
        debug_assert_eq!(size_of::<F>(), size_of_val(&address));
        // SAFETY: the function the name is, of the type its header declares.
        Ok(unsafe { core::mem::transmute_copy(&address) })
    }
    #[cfg(not(any(feature = "editor", feature = "video", test)))]
    let _ = readwrite;

    Ok(Functions {
        startup: found(platform, b"MFStartup\0")?,
        shutdown: found(platform, b"MFShutdown\0")?,
        create_attributes: found(platform, b"MFCreateAttributes\0")?,
        create_media_type: found(platform, b"MFCreateMediaType\0")?,
        #[cfg(feature = "editor")]
        create_sample: found(platform, b"MFCreateSample\0")?,
        #[cfg(feature = "editor")]
        create_memory_buffer: found(platform, b"MFCreateMemoryBuffer\0")?,
        #[cfg(feature = "editor")]
        create_sink_writer: found(readwrite, b"MFCreateSinkWriterFromURL\0")?,
        #[cfg(any(feature = "video", test))]
        create_source_reader: found(readwrite, b"MFCreateSourceReaderFromURL\0")?,
        #[cfg(feature = "video")]
        create_byte_stream: found(platform, b"MFCreateMFByteStreamOnStream\0")?,
        #[cfg(feature = "video")]
        create_stream_reader: found(readwrite, b"MFCreateSourceReaderFromByteStream\0")?,
        #[cfg(feature = "video")]
        create_device_manager: found(platform, b"MFCreateDXGIDeviceManager\0")?,
    })
}

/// An object a function made, or what it said as `what` failed.
fn made<T: Interface>(result: HRESULT, made: *mut c_void, what: &str) -> Result<T, String> {
    result.ok().map_err(|error| failed(what, &error))?;
    // SAFETY: a COM object the call made and handed over, its one reference now this one's.
    Ok(unsafe { T::from_raw(made) })
}

/// What a call to Media Foundation that failed as `what` was done says.
pub(crate) fn failed(what: &str, error: &windows::core::Error) -> String {
    format!("Media Foundation could not {what}: {error}")
}

/// Media Foundation, and COM under it, started on the thread a video is written or read on, and
/// stopped as it goes.
pub(crate) struct Started {
    pub(crate) functions: &'static Functions,
    com: bool,
}

impl Started {
    /// Starts them on this thread.
    ///
    /// # Errors
    ///
    /// What says why, where Windows has no Media Foundation or it would not start.
    pub(crate) fn new() -> Result<Self, String> {
        let functions = functions()?;
        // SAFETY: COM on this thread, in the multithreaded apartment Media Foundation's objects are
        // used from: S_FALSE where it was already, and a refusal where the thread is in another,
        // which is left as it is and not uninitialized.
        let com = unsafe { CoInitializeEx(None, COINIT_MULTITHREADED) }.is_ok();
        // SAFETY: as documented; shut down once for each start, as this is dropped.
        let started = unsafe {
            (functions.startup)(
                windows::Win32::Media::MediaFoundation::MF_VERSION,
                windows::Win32::Media::MediaFoundation::MFSTARTUP_FULL,
            )
        };
        if let Err(error) = started.ok() {
            if com {
                // SAFETY: once for the initialization above.
                unsafe { CoUninitialize() };
            }
            return Err(failed("start", &error));
        }
        Ok(Self { functions, com })
    }
}

impl Drop for Started {
    fn drop(&mut self) {
        // SAFETY: after the start `new` made.
        let _ = unsafe { (self.functions.shutdown)() };
        if self.com {
            // SAFETY: once for the initialization `new` made.
            unsafe { CoUninitialize() };
        }
    }
}

impl Functions {
    pub(crate) fn attributes(&self, room: u32) -> Result<IMFAttributes, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: an out pointer for the object made.
        made(unsafe { (self.create_attributes)(&raw mut out, room) }, out, "make attributes")
    }

    #[cfg(feature = "editor")]
    pub(crate) fn media_type(&self) -> Result<IMFMediaType, String> {
        self.new_media_type()
    }

    /// A media type to fill, as a reader is told what to decode into.
    #[cfg(any(feature = "video", test))]
    pub(crate) fn read_type(&self) -> Result<IMFReadType, String> {
        self.new_media_type()
    }

    fn new_media_type<T: Interface>(&self) -> Result<T, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        made(unsafe { (self.create_media_type)(&raw mut out) }, out, "make a media type")
    }

    #[cfg(feature = "editor")]
    pub(crate) fn sample(&self) -> Result<IMFSample, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        made(unsafe { (self.create_sample)(&raw mut out) }, out, "make a sample")
    }

    #[cfg(feature = "editor")]
    pub(crate) fn memory_buffer(&self, length: u32) -> Result<IMFMediaBuffer, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        made(unsafe { (self.create_memory_buffer)(length, &raw mut out) }, out, "make a buffer")
    }

    /// A writer of the file at `url`, made with `attributes`.
    #[cfg(feature = "editor")]
    pub(crate) fn sink_writer(
        &self,
        url: &windows::core::HSTRING,
        attributes: &IMFAttributes,
    ) -> Result<IMFSinkWriter, String> {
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
    #[cfg(any(feature = "video", test))]
    pub(crate) fn source_reader(
        &self,
        url: &windows::core::HSTRING,
        attributes: &IMFAttributes,
    ) -> Result<IMFSourceReader, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: as above.
        let result = unsafe {
            (self.create_source_reader)(PCWSTR(url.as_ptr()), attributes.as_raw(), &raw mut out)
        };
        made(result, out, "open the file to read it")
    }

    /// Media Foundation's byte stream over the COM stream `stream`, read as Media Foundation asks.
    #[cfg(feature = "video")]
    pub(crate) fn byte_stream(
        &self,
        stream: &windows::Win32::System::Com::IStream,
    ) -> Result<windows::Win32::Media::MediaFoundation::IMFByteStream, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: a stream alive for the call, which the byte stream made holds a reference of.
        let result = unsafe { (self.create_byte_stream)(stream.as_raw(), &raw mut out) };
        made(result, out, "read from a stream")
    }

    /// A reader of `stream`, made with `attributes`.
    #[cfg(feature = "video")]
    pub(crate) fn stream_reader(
        &self,
        stream: &windows::Win32::Media::MediaFoundation::IMFByteStream,
        attributes: &IMFAttributes,
    ) -> Result<IMFSourceReader, String> {
        let mut out = core::ptr::null_mut();
        // SAFETY: a byte stream and attributes alive for the call.
        let result = unsafe {
            (self.create_stream_reader)(stream.as_raw(), attributes.as_raw(), &raw mut out)
        };
        made(result, out, "open the video to read it")
    }

    /// A manager a Direct3D device is handed to a reader's decoders by, and the token it is given
    /// the device with.
    #[cfg(feature = "video")]
    pub(crate) fn device_manager(
        &self,
    ) -> Result<(windows::Win32::Media::MediaFoundation::IMFDXGIDeviceManager, u32), String> {
        let (mut out, mut token) = (core::ptr::null_mut(), 0u32);
        // SAFETY: out pointers for the token and the object made.
        let result = unsafe { (self.create_device_manager)(&raw mut token, &raw mut out) };
        Ok((made(result, out, "make a device manager")?, token))
    }
}
