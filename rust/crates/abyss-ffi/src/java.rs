//! Calls into Java: a static method of one of the app's classes, as a game's `[JavaImport]` methods
//! call it, and what it returned. See `abyss_core::java`.

use super::*;

thread_local! {
    /// What the last call on this thread returned as a string's UTF-8 or a byte array, for
    /// [`abyss_java_result`] to copy out.
    static JAVA_RESULT: RefCell<Vec<u8>> = const { RefCell::new(Vec::new()) };
}

/// One argument of [`abyss_java_call`], or the kind of its result.
///
/// Numbered as the ABI numbers them: 0 a `boolean`, 1 an `int`, 2 a `long`, 3 a `float`, 4 a
/// `double`, 5 a `String`, 6 a `byte[]`, and for a result alone 7, nothing.
#[repr(C)]
#[derive(Clone, Copy, Debug)]
pub struct AbyssJavaArgument {
    /// Its kind, numbered as above.
    pub kind: u32,
    /// 1 for a null `String` or `byte[]`.
    pub null: u32,
    /// A `boolean`, 0 or 1, an `int` or a `long`.
    pub integer: i64,
    /// A `float` or a `double`.
    pub real: f64,
    /// A `String`'s UTF-8 or a `byte[]`'s bytes; null where it has none.
    pub data: *const u8,
    /// How many bytes `data` holds.
    pub length: u32,
}

/// Calls the static method `method` of the app's class `class`, its binary name
/// (`acme.billing.Billing`), with `count` `arguments`, for a result of the kind `returns` (see
/// [`AbyssJavaArgument`]). Writes what it returned: a `boolean`, 0 or 1, an `int` or a `long` into
/// `out_integer`; a `float` or a `double` into `out_real`; a `String`'s UTF-8 or a `byte[]`'s length
/// into `out_length`, -1 for null, its bytes kept for [`abyss_java_result`]. Fails with the code for
/// [`AbyssError::NoJava`] anywhere but on Android, and for [`AbyssError::JavaException`] with what
/// Java threw, or why the class or the method is not there. Needs no world; any thread may call.
///
/// # Safety
///
/// `class` and `method` must be valid null-terminated UTF-8 strings, `arguments` valid for reading
/// `count` arguments, each `data` valid for reading its `length` bytes, and each `out_` pointer
/// valid for writing its value.
#[unsafe(no_mangle)]
#[allow(
    clippy::too_many_arguments,
    reason = "the result's three parts, each its own out-parameter"
)]
pub unsafe extern "C" fn abyss_java_call(
    class: *const c_char,
    method: *const c_char,
    arguments: *const AbyssJavaArgument,
    count: u32,
    returns: u32,
    out_integer: *mut i64,
    out_real: *mut f64,
    out_length: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `class`.
        let class = unsafe { text_arg(class, "class") }?;
        // SAFETY: forwarded to the caller's obligation on `method`.
        let method = unsafe { text_arg(method, "method") }?;
        // SAFETY: forwarded to the caller's obligation on `arguments`, `count` of them.
        let arguments = unsafe { slice_from(arguments, count, "arguments") }?;
        if returns > 7 || arguments.iter().any(|argument| argument.kind > 6) {
            return Err(AbyssError::JavaException(
                "a call into Java with a kind the ABI does not number".to_owned(),
            ));
        }
        // SAFETY: forwarded to the caller's obligations on the arguments and the outs.
        unsafe { call(class, method, arguments, returns, out_integer, out_real, out_length) }
    })
}

/// Copies what the last call on this thread returned as a `String`'s UTF-8 or a `byte[]` into `out`,
/// as much as `capacity` holds; its whole length always goes to `out_written`. Needs no world.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_java_result(
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        JAVA_RESULT.with(|kept| {
            let kept = kept.borrow();
            if !out.is_null() {
                let copied = kept.len().min(capacity as usize);
                // SAFETY: `out` is valid for writing `capacity` bytes, by the caller's obligation, and
                // `copied` is no more; the thread's result is another allocation.
                unsafe { ptr::copy_nonoverlapping(kept.as_ptr(), out, copied) };
            }
            // SAFETY: forwarded to the caller's obligation on `out_written`.
            unsafe { write_out(out_written, kept.len() as u32, "out_written") }
        })
    })
}

#[cfg(target_os = "android")]
unsafe fn call(
    class: &str,
    method: &str,
    arguments: &[AbyssJavaArgument],
    returns: u32,
    out_integer: *mut i64,
    out_real: *mut f64,
    out_length: *mut i32,
) -> AbyssResult<()> {
    use abyss_core::java::{Argument, CallError, Kind, Value, call_static};

    let mut given = Vec::with_capacity(arguments.len());
    for argument in arguments {
        let bytes = if argument.null != 0 {
            None
        } else {
            // SAFETY: forwarded to the caller's obligation on each argument's `data`.
            Some(unsafe { slice_from(argument.data, argument.length, "data") }?)
        };
        given.push(match argument.kind {
            0 => Argument::Bool(argument.integer != 0),
            1 => Argument::Int(argument.integer as i32),
            2 => Argument::Long(argument.integer),
            3 => Argument::Float(argument.real as f32),
            4 => Argument::Double(argument.real),
            5 => Argument::String(
                bytes.map(core::str::from_utf8).transpose().map_err(|_| AbyssError::InvalidUtf8)?,
            ),
            _ => Argument::Bytes(bytes),
        });
    }
    let kind = match returns {
        0 => Kind::Bool,
        1 => Kind::Int,
        2 => Kind::Long,
        3 => Kind::Float,
        4 => Kind::Double,
        5 => Kind::String,
        6 => Kind::Bytes,
        _ => Kind::Void,
    };

    let (integer, real, kept) = match call_static(class, method, &given, kind) {
        Ok(Value::Void) => (0, 0.0, None),
        Ok(Value::Bool(value)) => (i64::from(value), 0.0, None),
        Ok(Value::Int(value)) => (i64::from(value), 0.0, None),
        Ok(Value::Long(value)) => (value, 0.0, None),
        Ok(Value::Float(value)) => (0, f64::from(value), None),
        Ok(Value::Double(value)) => (0, value, None),
        Ok(Value::String(text)) => (0, 0.0, Some(text.map(String::into_bytes))),
        Ok(Value::Bytes(bytes)) => (0, 0.0, Some(bytes)),
        Err(CallError::NoJava) => return Err(AbyssError::NoJava),
        Err(CallError::Thrown(text)) => return Err(AbyssError::JavaException(text)),
    };
    let length = match kept {
        Some(Some(bytes)) => {
            let length = bytes.len() as i32;
            JAVA_RESULT.with(|result| *result.borrow_mut() = bytes);
            length
        }
        _ => -1,
    };
    // SAFETY: forwarded to the caller's obligations on the outs.
    unsafe {
        write_out(out_integer, integer, "out_integer")?;
        write_out(out_real, real, "out_real")?;
        write_out(out_length, length, "out_length")
    }
}

/// There is no Java to call anywhere but on Android.
#[cfg(not(target_os = "android"))]
unsafe fn call(
    _class: &str,
    _method: &str,
    _arguments: &[AbyssJavaArgument],
    _returns: u32,
    _out_integer: *mut i64,
    _out_real: *mut f64,
    _out_length: *mut i32,
) -> AbyssResult<()> {
    Err(AbyssError::NoJava)
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Off Android a call fails as one where there is no Java, writing nothing; one naming no class
    /// fails as such first, and a kind the ABI does not number is refused.
    #[test]
    fn off_android_a_call_finds_no_java() {
        let (mut integer, mut real, mut length) = (5i64, 5.0f64, 5i32);
        let argument = AbyssJavaArgument {
            kind: 1,
            null: 0,
            integer: 3,
            real: 0.0,
            data: ptr::null(),
            length: 0,
        };
        // SAFETY: valid strings, one argument, and outs on the stack.
        let called = unsafe {
            abyss_java_call(
                c"java.lang.Math".as_ptr(),
                c"abs".as_ptr(),
                &argument,
                1,
                1,
                &mut integer,
                &mut real,
                &mut length,
            )
        };
        assert_eq!(called, AbyssError::NoJava.code());
        assert_eq!((integer, real, length), (5, 5.0, 5), "nothing written");

        // SAFETY: as above, the class null.
        let nameless = unsafe {
            abyss_java_call(
                ptr::null(),
                c"abs".as_ptr(),
                &argument,
                1,
                1,
                &mut integer,
                &mut real,
                &mut length,
            )
        };
        assert_eq!(nameless, AbyssError::NullArgument("").code());

        // SAFETY: as above, a result of a kind past 7.
        let unnumbered = unsafe {
            abyss_java_call(
                c"java.lang.Math".as_ptr(),
                c"abs".as_ptr(),
                &argument,
                1,
                9,
                &mut integer,
                &mut real,
                &mut length,
            )
        };
        assert_eq!(unnumbered, AbyssError::JavaException(String::new()).code());

        let mut written = 9u32;
        // SAFETY: no buffer, and a `u32` on the stack.
        assert_eq!(unsafe { abyss_java_result(ptr::null_mut(), 0, &mut written) }, 0);
        assert_eq!(written, 0, "nothing returned on this thread");
    }
}
