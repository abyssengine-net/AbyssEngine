//! A packed video as COM's stream (`objidl.h`), which Media Foundation reads through a byte stream
//! of its own (`MFCreateMFByteStreamOnStream`): the video's bytes read from where they are in the
//! pack, a piece at a time as the decoder asks, never whole. Read only.
//!
//! Media Foundation reads it from the threads of its work queues, so where it is read from is kept
//! under a lock.

use core::ffi::c_void;
use std::io::{Read, Seek, SeekFrom};
use std::sync::{Mutex, PoisonError};

use windows::Win32::Foundation::{
    E_NOTIMPL, S_FALSE, S_OK, STG_E_ACCESSDENIED, STG_E_INVALIDFUNCTION, STG_E_INVALIDPOINTER,
    STG_E_READFAULT,
};
use windows::Win32::System::Com::{
    ISequentialStream_Impl, IStream, IStream_Impl, LOCKTYPE, STATFLAG, STATSTG, STGC, STGM_READ,
    STGTY_STREAM, STREAM_SEEK, STREAM_SEEK_CUR, STREAM_SEEK_END, STREAM_SEEK_SET,
};
use windows::core::{Error, HRESULT, Ref, Result, implement};

use crate::pack::PackWindow;

/// A packed video's bytes as a COM stream.
#[implement(IStream)]
pub(super) struct WindowStream {
    window: Mutex<PackWindow>,
}

impl WindowStream {
    /// The stream of `window`'s bytes, read from their first.
    pub(super) fn of(window: &PackWindow) -> IStream {
        Self { window: Mutex::new(window.from_start()) }.into()
    }

    fn window(&self) -> std::sync::MutexGuard<'_, PackWindow> {
        self.window.lock().unwrap_or_else(PoisonError::into_inner)
    }
}

impl ISequentialStream_Impl for WindowStream_Impl {
    fn Read(&self, pv: *mut c_void, cb: u32, pcbread: *mut u32) -> HRESULT {
        if pv.is_null() {
            return STG_E_INVALIDPOINTER;
        }
        // SAFETY: COM's promise of a read (`ISequentialStream::Read`): `pv` is valid for writing
        // `cb` bytes.
        let buffer = unsafe { std::slice::from_raw_parts_mut(pv.cast::<u8>(), cb as usize) };
        let mut window = self.window();
        let mut done = 0;
        while done < buffer.len() {
            match window.read(&mut buffer[done..]) {
                Ok(0) => break,
                Ok(read) => done += read,
                Err(error) if error.kind() == std::io::ErrorKind::Interrupted => {}
                Err(_) => return STG_E_READFAULT,
            }
        }
        if !pcbread.is_null() {
            // SAFETY: where COM asks how many bytes were read, where it asks.
            unsafe { *pcbread = done as u32 };
        }
        // Fewer than were asked for only at its end, which says so.
        if done < buffer.len() { S_FALSE } else { S_OK }
    }

    fn Write(&self, _pv: *const c_void, _cb: u32, _pcbwritten: *mut u32) -> HRESULT {
        STG_E_ACCESSDENIED
    }
}

impl IStream_Impl for WindowStream_Impl {
    fn Seek(&self, dlibmove: i64, dworigin: STREAM_SEEK, plibnewposition: *mut u64) -> Result<()> {
        let to = match dworigin {
            STREAM_SEEK_SET => SeekFrom::Start(u64::try_from(dlibmove).map_err(|_| invalid())?),
            STREAM_SEEK_CUR => SeekFrom::Current(dlibmove),
            STREAM_SEEK_END => SeekFrom::End(dlibmove),
            _ => return Err(invalid()),
        };
        let at = self.window().seek(to).map_err(|_| invalid())?;
        if !plibnewposition.is_null() {
            // SAFETY: where COM asks where the stream is now, where it asks.
            unsafe { *plibnewposition = at };
        }
        Ok(())
    }

    fn SetSize(&self, _libnewsize: u64) -> Result<()> {
        Err(STG_E_ACCESSDENIED.into())
    }

    fn CopyTo(
        &self,
        _pstm: Ref<IStream>,
        _cb: u64,
        _pcbread: *mut u64,
        _pcbwritten: *mut u64,
    ) -> Result<()> {
        Err(E_NOTIMPL.into())
    }

    fn Commit(&self, _grfcommitflags: &STGC) -> Result<()> {
        Ok(())
    }

    fn Revert(&self) -> Result<()> {
        Ok(())
    }

    fn LockRegion(&self, _liboffset: u64, _cb: u64, _dwlocktype: &LOCKTYPE) -> Result<()> {
        Err(invalid())
    }

    fn UnlockRegion(&self, _liboffset: u64, _cb: u64, _dwlocktype: u32) -> Result<()> {
        Err(invalid())
    }

    fn Stat(&self, pstatstg: *mut STATSTG, _grfstatflag: &STATFLAG) -> Result<()> {
        if pstatstg.is_null() {
            return Err(STG_E_INVALIDPOINTER.into());
        }
        let said = STATSTG {
            r#type: STGTY_STREAM.0 as u32,
            cbSize: self.window().len(),
            grfMode: STGM_READ,
            ..STATSTG::default()
        };
        // SAFETY: where COM asks what the stream is, where it asks; no name is given, so there is
        // none for it to free.
        unsafe { *pstatstg = said };
        Ok(())
    }

    fn Clone(&self) -> Result<IStream> {
        let window = self.window().clone();
        Ok(WindowStream { window: Mutex::new(window) }.into())
    }
}

/// What a stream says of a call it does not take.
fn invalid() -> Error {
    STG_E_INVALIDFUNCTION.into()
}
