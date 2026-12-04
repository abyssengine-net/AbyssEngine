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

/// Calls the static method `method` of the app's class `class` as [`abyss_java_call`] does, with a
/// `net.abyssengine.Reply` numbered `call` after its `count` `arguments`, which Java settles later,
/// from any thread: [`abyss_java_take_settled`] takes what it said. The method returns nothing. Fails
/// as [`abyss_java_call`] does where the call made now does, its Reply never settled.
///
/// # Safety
///
/// As [`abyss_java_call`]'s, but for the outs it has none of.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_java_call_later(
    class: *const c_char,
    method: *const c_char,
    arguments: *const AbyssJavaArgument,
    count: u32,
    call: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `class`.
        let class = unsafe { text_arg(class, "class") }?;
        // SAFETY: forwarded to the caller's obligation on `method`.
        let method = unsafe { text_arg(method, "method") }?;
        // SAFETY: forwarded to the caller's obligation on `arguments`, `count` of them.
        let arguments = unsafe { slice_from(arguments, count, "arguments") }?;
        if arguments.iter().any(|argument| argument.kind > 6) {
            return Err(AbyssError::JavaException(
                "a call into Java with a kind the ABI does not number".to_owned(),
            ));
        }
        // SAFETY: forwarded to the caller's obligation on the arguments.
        unsafe { call_later(class, method, arguments, call) }
    })
}

/// Takes the oldest answer Java gave a call made with [`abyss_java_call_later`]: its number into
/// `out_call`, and 1 into `out_ok` for a value - its kind into `out_kind`, numbered as
/// [`AbyssJavaArgument`] numbers them, a `boolean`, an `int` or a `long` into `out_integer`, a `float`
/// or a `double` into `out_real`, a `String`'s UTF-8 or a `byte[]`'s length into `out_length`, -1 for
/// null, its bytes kept for [`abyss_java_result`] - or 0 for a failure, its message kept the same way;
/// and 1 into `out_taken`, or 0 where Java has answered nothing since, writing nothing else. Needs no
/// world; nothing is ever taken anywhere but on Android.
///
/// # Safety
///
/// Each `out_` pointer must be valid for writing its value.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "an answer's parts, each its own out-parameter")]
pub unsafe extern "C" fn abyss_java_take_settled(
    out_call: *mut u64,
    out_ok: *mut i32,
    out_kind: *mut u32,
    out_integer: *mut i64,
    out_real: *mut f64,
    out_length: *mut i32,
    out_taken: *mut i32,
) -> i32 {
    guard(|| {
        let Some((call, said)) = taken() else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        let (ok, (kind, integer, real, kept)) = match said {
            Ok(parts) => (1, parts),
            Err(message) => (0, (7, 0, 0.0, Some(message.into_bytes()))),
        };
        let length = keep(kept);
        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_call, call, "out_call")?;
            write_out(out_ok, ok, "out_ok")?;
            write_out(out_kind, kind, "out_kind")?;
            write_out(out_integer, integer, "out_integer")?;
            write_out(out_real, real, "out_real")?;
            write_out(out_length, length, "out_length")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// Binds the native method `method` of the app's class `class`, of the JNI signature `signature`, to
/// `function`, which Java then calls with JNI's environment, the class and the method's arguments: a
/// game's `[JavaExport]` method's entry point. Fails with the code for [`AbyssError::NoJava`]
/// anywhere but on Android, and for [`AbyssError::JavaException`] where the class is not there or
/// declares no such static native method. Needs no world.
///
/// # Safety
///
/// `class`, `method` and `signature` must be valid null-terminated UTF-8 strings, and `function` a
/// function taking what `signature` says, as a static native method is given it.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_java_register(
    class: *const c_char,
    method: *const c_char,
    signature: *const c_char,
    function: *mut c_void,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `class`.
        let class = unsafe { text_arg(class, "class") }?;
        // SAFETY: forwarded to the caller's obligation on `method`.
        let method = unsafe { text_arg(method, "method") }?;
        // SAFETY: forwarded to the caller's obligation on `signature`.
        let signature = unsafe { text_arg(signature, "signature") }?;
        if function.is_null() {
            return Err(AbyssError::NullArgument("function"));
        }
        // SAFETY: forwarded to the caller's obligation on `function`.
        unsafe { register(class, method, signature, function) }
    })
}

/// Reads a `String`, or where `bytes` is not 0 a `byte[]`, that a native method was given: its UTF-8
/// or its bytes kept for [`abyss_java_result`] on this thread, and its length into `out_length`, -1
/// for null. For a game's `[JavaExport]` method's entry point, on the thread Java called it on. Fails
/// with the code for [`AbyssError::NoJava`] anywhere but on Android.
///
/// # Safety
///
/// `env` must be the JNI environment the native method was given, `object` one of its arguments, a
/// `String` or a `byte[]` as `bytes` says, or null, and `out_length` valid for writing an `i32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_java_read(
    env: *mut c_void,
    object: *mut c_void,
    bytes: u32,
    out_length: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on `env` and `object`.
        let read = unsafe { read(env, object, bytes != 0) }?;
        let length = keep(read);
        // SAFETY: forwarded to the caller's obligation on `out_length`.
        unsafe { write_out(out_length, length, "out_length") }
    })
}

/// Keeps a string's UTF-8 or an array for [`abyss_java_result`]; its length, -1 for null or none.
fn keep(kept: Option<Vec<u8>>) -> i32 {
    match kept {
        Some(bytes) => {
            let length = bytes.len() as i32;
            JAVA_RESULT.with(|result| *result.borrow_mut() = bytes);
            length
        }
        None => -1,
    }
}

/// A value's kind as the ABI numbers it, and its parts: an integer, a real, and the bytes of a string
/// or an array, `None` for null or none.
type Parts = (u32, i64, f64, Option<Vec<u8>>);

#[cfg(target_os = "android")]
fn parts(value: abyss_core::java::Value) -> Parts {
    use abyss_core::java::Value;
    match value {
        Value::Bool(value) => (0, i64::from(value), 0.0, None),
        Value::Int(value) => (1, i64::from(value), 0.0, None),
        Value::Long(value) => (2, value, 0.0, None),
        Value::Float(value) => (3, 0, f64::from(value), None),
        Value::Double(value) => (4, 0, value, None),
        Value::String(text) => (5, 0, 0.0, text.map(String::into_bytes)),
        Value::Bytes(bytes) => (6, 0, 0.0, bytes),
        Value::Void => (7, 0, 0.0, None),
    }
}

/// The arguments as abyss-core takes them.
///
/// # Safety
///
/// Each argument's `data` must be valid for reading its `length` bytes.
#[cfg(target_os = "android")]
unsafe fn given(
    arguments: &[AbyssJavaArgument],
) -> AbyssResult<Vec<abyss_core::java::Argument<'_>>> {
    use abyss_core::java::Argument;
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
    Ok(given)
}

#[cfg(target_os = "android")]
fn failed(error: abyss_core::java::CallError) -> AbyssError {
    match error {
        abyss_core::java::CallError::NoJava => AbyssError::NoJava,
        abyss_core::java::CallError::Thrown(text) => AbyssError::JavaException(text),
    }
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
    use abyss_core::java::Kind;

    // SAFETY: forwarded to the caller's obligation on the arguments.
    let given = unsafe { given(arguments) }?;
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
    let (_, integer, real, kept) =
        parts(abyss_core::java::call_static(class, method, &given, kind).map_err(failed)?);
    let length = keep(kept);
    // SAFETY: forwarded to the caller's obligations on the outs.
    unsafe {
        write_out(out_integer, integer, "out_integer")?;
        write_out(out_real, real, "out_real")?;
        write_out(out_length, length, "out_length")
    }
}

#[cfg(target_os = "android")]
unsafe fn call_later(
    class: &str,
    method: &str,
    arguments: &[AbyssJavaArgument],
    call: u64,
) -> AbyssResult<()> {
    // SAFETY: forwarded to the caller's obligation on the arguments.
    let given = unsafe { given(arguments) }?;
    abyss_core::java::call_static_later(class, method, &given, call).map_err(failed)
}

#[cfg(target_os = "android")]
fn taken() -> Option<(u64, Result<Parts, String>)> {
    abyss_core::java::take_settled().map(|(call, said)| (call, said.map(parts)))
}

#[cfg(target_os = "android")]
unsafe fn register(
    class: &str,
    method: &str,
    signature: &str,
    function: *mut c_void,
) -> AbyssResult<()> {
    // SAFETY: forwarded to the caller's obligation on `function`.
    unsafe { abyss_core::java::register(class, method, signature, function) }.map_err(failed)
}

#[cfg(target_os = "android")]
unsafe fn read(env: *mut c_void, object: *mut c_void, bytes: bool) -> AbyssResult<Option<Vec<u8>>> {
    // SAFETY: forwarded to the caller's obligations on `env` and `object`.
    Ok(unsafe { abyss_core::java::read_object(env.cast(), object.cast(), bytes) })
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

#[cfg(not(target_os = "android"))]
unsafe fn call_later(
    _class: &str,
    _method: &str,
    _arguments: &[AbyssJavaArgument],
    _call: u64,
) -> AbyssResult<()> {
    Err(AbyssError::NoJava)
}

/// Nothing is ever answered anywhere but on Android.
#[cfg(not(target_os = "android"))]
fn taken() -> Option<(u64, Result<Parts, String>)> {
    None
}

#[cfg(not(target_os = "android"))]
unsafe fn register(
    _class: &str,
    _method: &str,
    _signature: &str,
    _function: *mut c_void,
) -> AbyssResult<()> {
    Err(AbyssError::NoJava)
}

#[cfg(not(target_os = "android"))]
unsafe fn read(
    _env: *mut c_void,
    _object: *mut c_void,
    _bytes: bool,
) -> AbyssResult<Option<Vec<u8>>> {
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

    /// Off Android a call for later, a binding and a read each find no Java, and nothing is ever
    /// answered.
    #[test]
    fn off_android_nothing_is_called_later_bound_or_answered() {
        // SAFETY: valid strings and no arguments.
        let later = unsafe {
            abyss_java_call_later(c"acme.Billing".as_ptr(), c"query".as_ptr(), ptr::null(), 0, 1)
        };
        assert_eq!(later, AbyssError::NoJava.code());

        extern "C" fn nothing() {}
        // SAFETY: valid strings, and a function standing for an entry point.
        let bound = unsafe {
            abyss_java_register(
                c"acme.Billing".as_ptr(),
                c"bought".as_ptr(),
                c"()V".as_ptr(),
                nothing as *mut c_void,
            )
        };
        assert_eq!(bound, AbyssError::NoJava.code());

        let mut length = 5;
        // SAFETY: no environment and no object, and an `i32` on the stack.
        let read = unsafe { abyss_java_read(ptr::null_mut(), ptr::null_mut(), 0, &mut length) };
        assert_eq!((read, length), (AbyssError::NoJava.code(), 5));

        let (mut call, mut ok, mut kind, mut integer, mut real, mut length, mut taken) =
            (9, 9, 9, 9, 9.0, 9, 9);
        // SAFETY: each out on the stack.
        let settled = unsafe {
            abyss_java_take_settled(
                &mut call,
                &mut ok,
                &mut kind,
                &mut integer,
                &mut real,
                &mut length,
                &mut taken,
            )
        };
        assert_eq!((settled, taken, call), (0, 0, 9), "nothing taken, nothing else written");
    }
}
