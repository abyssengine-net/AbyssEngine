//! The GPU a video is decoded on: a Direct3D 11 device made for video, handed to Media
//! Foundation's source reader through a DXGI device manager, so its decoders decode on the GPU's
//! own video hardware (DXVA) where it has it for the video, rather than on the processor.
//!
//! `d3d11.dll` is loaded from Windows' own folder as the first video is opened, as Media
//! Foundation's libraries are (`crate::media_foundation`), never imported. Where anything here
//! fails - no GPU, a remote session's display driver, a driver without video - a video is decoded
//! on the processor as before, never refused.

use core::ffi::c_void;
use std::sync::OnceLock;

use windows::Win32::Graphics::Direct3D11::{
    D3D11_CREATE_DEVICE_VIDEO_SUPPORT, D3D11_SDK_VERSION, D3D11_TEXTURE2D_DESC, ID3D11Multithread,
    ID3D11Texture2D,
};
use windows::Win32::Media::MediaFoundation::{IMFDXGIBuffer, IMFDXGIDeviceManager, IMFMediaBuffer};
use windows::Win32::System::LibraryLoader::{
    GetProcAddress, LOAD_LIBRARY_SEARCH_SYSTEM32, LoadLibraryExW,
};
use windows::core::{HRESULT, IUnknown, Interface, PCSTR, w};

use crate::media_foundation::Functions;

/// `D3D11CreateDevice`, as `d3d11.h` declares it: the adapter, the driver's type, a software
/// rasterizer, flags, the feature levels asked for and how many, the SDK's version, then the
/// device, its feature level and its immediate context, each where wanted.
type CreateDevice = unsafe extern "system" fn(
    *mut c_void,
    i32,
    *mut c_void,
    u32,
    *const i32,
    u32,
    u32,
    *mut *mut c_void,
    *mut i32,
    *mut *mut c_void,
) -> HRESULT;

/// `D3D_DRIVER_TYPE_HARDWARE`: the GPU's own driver, never a software one, which would only decode
/// on the processor again.
const HARDWARE: i32 = 1;

/// `D3D11CreateDevice`, found once; none where Windows has no Direct3D 11.
fn create_device() -> Option<CreateDevice> {
    static FOUND: OnceLock<Option<CreateDevice>> = OnceLock::new();
    *FOUND.get_or_init(|| {
        // SAFETY: a null-terminated name, searched for in Windows' own folder alone, and a module
        // never let go of, so the function found in it stays.
        let module =
            unsafe { LoadLibraryExW(w!("d3d11.dll"), None, LOAD_LIBRARY_SEARCH_SYSTEM32) }.ok()?;
        // SAFETY: a null-terminated name in the module just loaded.
        let address =
            unsafe { GetProcAddress(module, PCSTR(c"D3D11CreateDevice".as_ptr().cast())) }?;
        // SAFETY: the function the name is, of the type its header declares.
        Some(unsafe {
            core::mem::transmute::<unsafe extern "system" fn() -> isize, CreateDevice>(address)
        })
    })
}

/// A device of the GPU's for a source reader to decode with, through the manager that hands it to
/// Media Foundation's decoders. One for each video: a device made for video costs little, and
/// sharing none, no video waits on another's.
pub(super) struct Gpu {
    pub(super) manager: IMFDXGIDeviceManager,
}

impl Gpu {
    /// The default GPU's device, made for video, and its manager; none where either cannot be made.
    pub(super) fn new(mf: &Functions) -> Option<Self> {
        let create = create_device()?;
        let mut device = core::ptr::null_mut();
        // SAFETY: the default adapter, its hardware driver, no software rasterizer, the feature
        // levels the device's own default list has, and out pointers for the device alone.
        let made = unsafe {
            create(
                core::ptr::null_mut(),
                HARDWARE,
                core::ptr::null_mut(),
                D3D11_CREATE_DEVICE_VIDEO_SUPPORT.0,
                core::ptr::null(),
                0,
                D3D11_SDK_VERSION,
                &raw mut device,
                core::ptr::null_mut(),
                core::ptr::null_mut(),
            )
        };
        if made.is_err() || device.is_null() {
            return None;
        }
        // SAFETY: the device the call made and handed over, its one reference now this one's.
        let device = unsafe { IUnknown::from_raw(device) };
        // Media Foundation's decoder and its video processor use the device from threads of their
        // own, beside the one the reader is read on.
        let threads = device.cast::<ID3D11Multithread>().ok()?;
        // SAFETY: a call on a device alive for it.
        let _ = unsafe { threads.SetMultithreadProtected(true) };
        let (manager, token) = mf.device_manager().ok()?;
        // SAFETY: the device, alive for the call, which the manager holds a reference of after it,
        // with the token the manager was made with.
        unsafe { manager.ResetDevice(&device, token) }.ok()?;
        Some(Self { manager })
    }
}

/// The rows of brightness a picture decoded on the GPU has before its color starts: its
/// texture's height, which the decoder may make taller than the picture's type says, as the
/// buffer is copied out laid out as its texture is. None for a picture in the processor's memory.
pub(super) fn texture_rows(buffer: &IMFMediaBuffer) -> Option<u32> {
    let on_gpu = buffer.cast::<IMFDXGIBuffer>().ok()?;
    let mut texture = core::ptr::null_mut();
    // SAFETY: the buffer's texture, asked for as the interface it is.
    unsafe { on_gpu.GetResource(&ID3D11Texture2D::IID, &raw mut texture) }.ok()?;
    // SAFETY: the object the call made and handed over.
    let texture = unsafe { ID3D11Texture2D::from_raw(texture) };
    let mut described = D3D11_TEXTURE2D_DESC::default();
    // SAFETY: a call on a texture alive for it, into a description alive for it.
    unsafe { texture.GetDesc(&raw mut described) };
    Some(described.Height)
}
