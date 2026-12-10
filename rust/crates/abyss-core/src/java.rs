//! Calls into Java: a static method of one of the app's classes - a package's Java, which a build
//! makes a module of the app of (`dotnet/build/android/package.gradle.kts.in`) - by its class's
//! name, its own name and its arguments, as a game's `[JavaImport]` methods call it through
//! `abyss_java_call`.
//!
//! # Through the app's class loader
//!
//! A thread the game made has no Java code on its stack, so JNI's `FindClass` there looks in the
//! system's class loader, which has Android's classes and none of the app's (Android's JNI tips,
//! "FAQ: Why didn't FindClass find my class?"). So a class is loaded by the activity's own class
//! loader, once, and kept by a global reference, which also keeps its methods' IDs valid. A test
//! on the desktop, with a JVM of its own, finds the JDK's classes with `FindClass`.
//!
//! # Its arguments and its result
//!
//! Each argument's kind is its part of the method's JNI signature, and the result's kind its end:
//! `(ILjava/lang/String;[B)V`. Strings cross as UTF-8 and byte arrays as bytes; either may be null.
//! A call runs in a local frame of its own, so what it makes is let go of as it returns, however
//! long its thread stays attached to Java's VM.
//!
//! # A Java exception
//!
//! What a call throws - the method itself, or the class or the method not being there - is
//! cleared, so the thread can call Java again, and comes back as its `toString()`: its class and
//! its message.

use std::collections::{HashMap, VecDeque};
use std::ffi::c_void;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Mutex, OnceLock};

#[cfg(target_os = "android")]
use jni::objects::JObjectArray;
use jni::objects::{JByteArray, JClass, JObject, JString};
use jni::refs::Global;
use jni::signature::{JavaType, Primitive, RuntimeMethodSignature};
use jni::strings::JNIString;
use jni::sys::{JNIEnv, jboolean, jdouble, jfloat, jint, jlong, jobject, jvalue};
use jni::{Env, EnvUnowned, JValue, JValueOwned, JavaVM, NativeMethod, jni_sig, jni_str};

#[cfg(test)]
mod tests;

/// An argument of a call: a value of one of the kinds that cross, a string or an array null as
/// `None`.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Argument<'a> {
    /// A `boolean`.
    Bool(bool),
    /// An `int`.
    Int(i32),
    /// A `long`.
    Long(i64),
    /// A `float`.
    Float(f32),
    /// A `double`.
    Double(f64),
    /// A `String`, or null.
    String(Option<&'a str>),
    /// A `byte[]`, or null.
    Bytes(Option<&'a [u8]>),
}

/// What a call's method returns.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind {
    /// Nothing: `void`.
    Void,
    /// A `boolean`.
    Bool,
    /// An `int`.
    Int,
    /// A `long`.
    Long,
    /// A `float`.
    Float,
    /// A `double`.
    Double,
    /// A `String`.
    String,
    /// A `byte[]`.
    Bytes,
}

/// What a call's method returned, of its [`Kind`]; a string or an array null as `None`.
#[derive(Clone, Debug, PartialEq)]
pub enum Value {
    /// Nothing, from a `void` method.
    Void,
    /// A `boolean`.
    Bool(bool),
    /// An `int`.
    Int(i32),
    /// A `long`.
    Long(i64),
    /// A `float`.
    Float(f32),
    /// A `double`.
    Double(f64),
    /// A `String`, or null.
    String(Option<String>),
    /// A `byte[]`, or null.
    Bytes(Option<Vec<u8>>),
}

/// Why a call returned nothing.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum CallError {
    /// There is no Java to call: no activity has started the game, or this is no Android.
    NoJava,
    /// Java threw, or the class or the method is not there: what it says of itself.
    Thrown(String),
}

impl From<jni::errors::Error> for CallError {
    fn from(error: jni::errors::Error) -> Self {
        Self::Thrown(error.to_string())
    }
}

/// The JNI signature of a static method taking `arguments` and returning `returns`.
pub fn signature(arguments: &[Argument], returns: Kind) -> String {
    let mut signature = String::from("(");
    for argument in arguments {
        signature.push_str(match argument {
            Argument::Bool(_) => "Z",
            Argument::Int(_) => "I",
            Argument::Long(_) => "J",
            Argument::Float(_) => "F",
            Argument::Double(_) => "D",
            Argument::String(_) => "Ljava/lang/String;",
            Argument::Bytes(_) => "[B",
        });
    }
    signature.push(')');
    signature.push_str(match returns {
        Kind::Void => "V",
        Kind::Bool => "Z",
        Kind::Int => "I",
        Kind::Long => "J",
        Kind::Float => "F",
        Kind::Double => "D",
        Kind::String => "Ljava/lang/String;",
        Kind::Bytes => "[B",
    });
    signature
}

/// Calls the static method `method` of the class `class` - its binary name, `acme.billing.Billing`
/// - with `arguments`, on the thread that asks, attached to Java's VM for it.
///
/// # Errors
///
/// [`CallError::NoJava`] with no VM to call, and [`CallError::Thrown`] with what Java threw.
pub fn call_static(
    class: &str,
    method: &str,
    arguments: &[Argument],
    returns: Kind,
) -> Result<Value, CallError> {
    call(class, method, arguments, returns, None)
}

/// Calls the static method `method` of the class `class` as [`call_static`] does, with a
/// `net.abyssengine.Reply` numbered `call` after `arguments`, which Java settles later, from any
/// thread: what it says is taken with [`take_settled`]. The method itself returns nothing.
///
/// # Errors
///
/// As [`call_static`]'s: the call made now failing, its Reply never settled.
pub fn call_static_later(
    class: &str,
    method: &str,
    arguments: &[Argument],
    call: u64,
) -> Result<(), CallError> {
    self::call(class, method, arguments, Kind::Void, Some(call)).map(|_| ())
}

fn call(
    class: &str,
    method: &str,
    arguments: &[Argument],
    returns: Kind,
    reply: Option<u64>,
) -> Result<Value, CallError> {
    let vm = vm().ok_or(CallError::NoJava)?;
    let mut signature = signature(arguments, returns);
    if reply.is_some() {
        signature.insert_str(signature.len() - 2, REPLY_SIGNATURE);
    }
    vm.attach_current_thread(|env| -> Result<Value, CallError> {
        // Room for the class, the arguments' strings and arrays, a Reply, the result and an
        // exception's text.
        env.with_local_frame(10 + arguments.len(), |env| -> Result<Value, CallError> {
            match call_in(env, class, method, &signature, arguments, returns, reply) {
                Ok(value) => Ok(value),
                Err(error) => Err(CallError::Thrown(thrown(env).unwrap_or_else(|| match error {
                    jni::errors::Error::MethodNotFound { .. } => {
                        format!("{class} has no static method {method}{signature}")
                    }
                    other => other.to_string(),
                }))),
            }
        })
    })
}

fn call_in(
    env: &mut Env,
    class: &str,
    method: &str,
    signature: &str,
    arguments: &[Argument],
    returns: Kind,
    reply: Option<u64>,
) -> jni::errors::Result<Value> {
    let found = class_of(env, class)?;
    let parsed = RuntimeMethodSignature::from_str(signature)?;
    let id = env.get_static_method_id(&found, JNIString::new(method), parsed.method_signature())?;

    // The strings and arrays made first, kept until the call has returned.
    let mut objects = Vec::with_capacity(arguments.len());
    for argument in arguments {
        objects.push(match argument {
            Argument::String(Some(text)) => JObject::from(env.new_string(text)?),
            Argument::Bytes(Some(bytes)) => JObject::from(env.byte_array_from_slice(bytes)?),
            _ => JObject::null(),
        });
    }
    let reply = match reply {
        Some(call) => Some(reply_of(env, call)?),
        None => None,
    };
    let mut values: Vec<jvalue> = arguments
        .iter()
        .zip(&objects)
        .map(|(argument, object)| match *argument {
            Argument::Bool(value) => JValue::Bool(value).as_jni(),
            Argument::Int(value) => JValue::Int(value).as_jni(),
            Argument::Long(value) => JValue::Long(value).as_jni(),
            Argument::Float(value) => JValue::Float(value).as_jni(),
            Argument::Double(value) => JValue::Double(value).as_jni(),
            Argument::String(_) | Argument::Bytes(_) => JValue::Object(object).as_jni(),
        })
        .collect();
    if let Some(reply) = &reply {
        values.push(JValue::Object(reply).as_jni());
    }

    // SAFETY: the method was found by this very signature, which `values` follow argument for
    // argument, a Reply last where it takes one, and `returns` is its result's type.
    let result =
        unsafe { env.call_static_method_unchecked(&found, id, java_type(returns), &values)? };
    value_of(env, result, returns)
}

/// The JNI type a call's result is read as.
fn java_type(returns: Kind) -> JavaType {
    match returns {
        Kind::Void => JavaType::Primitive(Primitive::Void),
        Kind::Bool => JavaType::Primitive(Primitive::Boolean),
        Kind::Int => JavaType::Primitive(Primitive::Int),
        Kind::Long => JavaType::Primitive(Primitive::Long),
        Kind::Float => JavaType::Primitive(Primitive::Float),
        Kind::Double => JavaType::Primitive(Primitive::Double),
        Kind::String => JavaType::Object,
        Kind::Bytes => JavaType::Array,
    }
}

fn value_of(env: &mut Env, result: JValueOwned, returns: Kind) -> jni::errors::Result<Value> {
    Ok(match returns {
        Kind::Void => Value::Void,
        Kind::Bool => Value::Bool(result.z()?),
        Kind::Int => Value::Int(result.i()?),
        Kind::Long => Value::Long(result.j()?),
        Kind::Float => Value::Float(result.f()?),
        Kind::Double => Value::Double(result.d()?),
        Kind::String => {
            let object = result.l()?;
            if object.is_null() {
                Value::String(None)
            } else {
                // SAFETY: a String, as the signature says, and a local reference of this frame.
                let text = unsafe { JString::from_raw(env, object.into_raw()) };
                Value::String(Some(text.try_to_string(env)?))
            }
        }
        Kind::Bytes => {
            let object = result.l()?;
            if object.is_null() {
                Value::Bytes(None)
            } else {
                // SAFETY: a byte[], as the signature says, and a local reference of this frame.
                let bytes = unsafe { JByteArray::from_raw(env, object.into_raw()) };
                Value::Bytes(Some(env.convert_byte_array(&bytes)?))
            }
        }
    })
}

/// What a pending exception says of itself, `toString()`, cleared so the thread can call Java
/// again; none where nothing is pending.
fn thrown(env: &mut Env) -> Option<String> {
    let throwable = env.exception_occurred()?;
    env.exception_clear();
    let text = env
        .call_method(&throwable, jni_str!("toString"), jni_sig!("()Ljava/lang/String;"), &[])
        .ok()?
        .l()
        .ok()?;
    // SAFETY: what `toString` returns is a String, a local reference of this frame.
    let text = unsafe { JString::from_raw(env, text.into_raw()) };
    let said = text.try_to_string(env).ok();
    env.exception_clear();
    said
}

/// The engine's class whose objects a Java method settles a game's Task with,
/// `dotnet/build/android/abyss/Reply.java`.
const REPLY: &str = "net.abyssengine.Reply";

/// A Reply's part of a method's JNI signature.
const REPLY_SIGNATURE: &str = "Lnet/abyssengine/Reply;";

/// What a Java method answered a call with, by the call's number: its value, or why it failed.
pub type Settled = (u64, Result<Value, String>);

/// What Java has answered and the game has not taken yet, oldest first.
fn settled() -> &'static Mutex<VecDeque<Settled>> {
    static SETTLED: OnceLock<Mutex<VecDeque<Settled>>> = OnceLock::new();
    SETTLED.get_or_init(Mutex::default)
}

/// Takes the oldest answer Java has given a call made with [`call_static_later`]; none where there
/// is none. A call answered twice is taken twice: the second is the game's to pass over.
pub fn take_settled() -> Option<Settled> {
    settled().lock().unwrap_or_else(std::sync::PoisonError::into_inner).pop_front()
}

/// A Reply numbered `call`, its native methods bound the first time one is made.
fn reply_of<'local>(env: &mut Env<'local>, call: u64) -> jni::errors::Result<JObject<'local>> {
    static BOUND: AtomicBool = AtomicBool::new(false);
    let class = class_of(env, REPLY)?;
    if !BOUND.load(Ordering::Acquire) {
        let methods: [(&str, &str, *mut c_void); 9] = [
            ("done", "()V", reply_done as *mut c_void),
            ("done", "(Z)V", reply_done_bool as *mut c_void),
            ("done", "(I)V", reply_done_int as *mut c_void),
            ("done", "(J)V", reply_done_long as *mut c_void),
            ("done", "(F)V", reply_done_float as *mut c_void),
            ("done", "(D)V", reply_done_double as *mut c_void),
            ("done", "(Ljava/lang/String;)V", reply_done_string as *mut c_void),
            ("done", "([B)V", reply_done_bytes as *mut c_void),
            ("fail", "(Ljava/lang/String;)V", reply_fail as *mut c_void),
        ];
        bind(env, &class, &methods)?;
        BOUND.store(true, Ordering::Release);
    }
    env.new_object(&class, jni_sig!("(J)V"), &[JValue::Long(call as i64)])
}

/// Binds each of `methods`, a native method's name, its JNI signature and the function it runs, to
/// `class`.
fn bind(
    env: &mut Env,
    class: &JClass,
    methods: &[(&str, &str, *mut c_void)],
) -> jni::errors::Result<()> {
    let named: Vec<(JNIString, JNIString)> = methods
        .iter()
        .map(|(name, signature, _)| (JNIString::new(name), JNIString::new(signature)))
        .collect();
    let natives: Vec<NativeMethod> = named
        .iter()
        .zip(methods)
        // SAFETY: each function takes what its signature says, as a native method of an object or a
        // class is given it; the names outlive the call that binds them.
        .map(|((name, signature), (_, _, function))| unsafe {
            NativeMethod::from_raw_parts(name, signature, *function)
        })
        .collect();
    // SAFETY: as above, each function matches its signature.
    unsafe { env.register_native_methods(class, &natives) }
}

/// Binds the native method `method` of the class `class`, of the JNI signature `signature`, to
/// `function`, which Java then calls with JNI's environment, the class and the method's arguments:
/// a game's `[JavaExport]` method, its entry point written in C#.
///
/// # Errors
///
/// [`CallError::NoJava`] with no VM, and [`CallError::Thrown`] where the class is not there or
/// declares no such native method.
///
/// # Safety
///
/// `function` must take what `signature` says, as a static native method is given it.
pub unsafe fn register(
    class: &str,
    method: &str,
    signature: &str,
    function: *mut c_void,
) -> Result<(), CallError> {
    let vm = vm().ok_or(CallError::NoJava)?;
    vm.attach_current_thread(|env| -> Result<(), CallError> {
        env.with_local_frame(4, |env| -> Result<(), CallError> {
            let bound = class_of(env, class)
                .and_then(|found| bind(env, &found, &[(method, signature, function)]));
            bound.map_err(|error| {
                CallError::Thrown(thrown(env).unwrap_or_else(|| {
                    format!("{class} declares no static native method {method}{signature}: {error}")
                }))
            })
        })
    })
}

/// What a `String`, or with `bytes` a `byte[]`, a native method was given holds: its UTF-8 or its
/// bytes; none for null. For a game's `[JavaExport]` method's entry point, on the thread Java called
/// it on.
///
/// # Safety
///
/// `env` must be the JNI environment the native method was given, and `object` one of its
/// arguments, a `String` or a `byte[]` as `bytes` says, or null.
pub unsafe fn read_object(env: *mut JNIEnv, object: jobject, bytes: bool) -> Option<Vec<u8>> {
    if object.is_null() || env.is_null() {
        return None;
    }
    // SAFETY: the environment the native method was given, on its own thread.
    let mut unowned = unsafe { EnvUnowned::from_raw(env) };
    let read = unowned.with_env(|env| -> jni::errors::Result<Vec<u8>> {
        if bytes {
            // SAFETY: a byte[], as the caller says, which the native method's caller holds.
            let array = unsafe { JByteArray::from_raw(env, object) };
            env.convert_byte_array(&array)
        } else {
            // SAFETY: a String, as the caller says, which the native method's caller holds.
            let text = unsafe { JString::from_raw(env, object) };
            Ok(text.try_to_string(env)?.into_bytes())
        }
    });
    match read.into_outcome() {
        jni::Outcome::Ok(read) => Some(read),
        _ => None,
    }
}

/// Keeps what a Reply was settled with, by the call its `id` field numbers.
fn settle<'local>(
    env: &mut EnvUnowned<'local>,
    this: &JObject<'local>,
    value: impl FnOnce(&mut Env<'local>) -> jni::errors::Result<Result<Value, String>>,
) {
    let _ = env
        .with_env(|env| -> jni::errors::Result<()> {
            let call = env.get_field(this, jni_str!("id"), jni_sig!("J"))?.j()? as u64;
            let said = value(env)?;
            settled()
                .lock()
                .unwrap_or_else(std::sync::PoisonError::into_inner)
                .push_back((call, said));
            Ok(())
        })
        .into_outcome();
}

extern "system" fn reply_done<'local>(mut env: EnvUnowned<'local>, this: JObject<'local>) {
    settle(&mut env, &this, |_| Ok(Ok(Value::Void)));
}

extern "system" fn reply_done_bool<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: jboolean,
) {
    settle(&mut env, &this, |_| Ok(Ok(Value::Bool(value))));
}

extern "system" fn reply_done_int<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: jint,
) {
    settle(&mut env, &this, |_| Ok(Ok(Value::Int(value))));
}

extern "system" fn reply_done_long<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: jlong,
) {
    settle(&mut env, &this, |_| Ok(Ok(Value::Long(value))));
}

extern "system" fn reply_done_float<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: jfloat,
) {
    settle(&mut env, &this, |_| Ok(Ok(Value::Float(value))));
}

extern "system" fn reply_done_double<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: jdouble,
) {
    settle(&mut env, &this, |_| Ok(Ok(Value::Double(value))));
}

extern "system" fn reply_done_string<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: JString<'local>,
) {
    settle(&mut env, &this, |env| {
        Ok(Ok(Value::String(if value.is_null() { None } else { Some(value.try_to_string(env)?) })))
    });
}

extern "system" fn reply_done_bytes<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    value: JByteArray<'local>,
) {
    settle(&mut env, &this, |env| {
        Ok(Ok(Value::Bytes(if value.is_null() {
            None
        } else {
            Some(env.convert_byte_array(&value)?)
        })))
    });
}

extern "system" fn reply_fail<'local>(
    mut env: EnvUnowned<'local>,
    this: JObject<'local>,
    message: JString<'local>,
) {
    settle(&mut env, &this, |env| {
        Ok(Err(if message.is_null() { "null".to_owned() } else { message.try_to_string(env)? }))
    });
}

/// The classes loaded so far, by their binary names, each kept by a global reference.
fn classes() -> &'static Mutex<HashMap<String, Global<JClass<'static>>>> {
    static CLASSES: OnceLock<Mutex<HashMap<String, Global<JClass<'static>>>>> = OnceLock::new();
    CLASSES.get_or_init(Mutex::default)
}

/// The class named `name`, loaded the first time it is asked for; a local reference of this frame.
fn class_of<'local>(env: &mut Env<'local>, name: &str) -> jni::errors::Result<JClass<'local>> {
    let mut kept = classes().lock().unwrap_or_else(std::sync::PoisonError::into_inner);
    if let Some(global) = kept.get(name) {
        return env.new_local_ref(global);
    }
    let class = load(env, name)?;
    kept.insert(name.to_owned(), env.new_global_ref(&class)?);
    Ok(class)
}

/// The strings of the array extra `name` of the intent that started the activity: what launched
/// the game gave it, as Build And Run gives `--content` (`am start --esa`); none with no such
/// extra, or no activity.
///
/// # Errors
///
/// [`CallError::NoJava`] with no VM, and [`CallError::Thrown`] where Java threw.
#[cfg(target_os = "android")]
pub fn intent_strings(name: &str) -> Result<Vec<String>, CallError> {
    let vm = vm().ok_or(CallError::NoJava)?;
    let app = bevy_android::ANDROID_APP.get().ok_or(CallError::NoJava)?;
    vm.attach_current_thread(|env| -> Result<Vec<String>, CallError> {
        env.with_local_frame(8, |env| -> Result<Vec<String>, CallError> {
            intent_strings_in(env, app.activity_as_ptr(), name).map_err(|error| {
                CallError::Thrown(thrown(env).unwrap_or_else(|| error.to_string()))
            })
        })
    })
}

/// [`intent_strings`] of `activity`, on a thread Java knows, in a frame of the caller's.
#[cfg(target_os = "android")]
fn intent_strings_in(
    env: &mut Env,
    activity: *mut c_void,
    name: &str,
) -> jni::errors::Result<Vec<String>> {
    // SAFETY: a global reference to the activity, which android-activity holds while the game
    // runs; a `JObject` deletes nothing as it is dropped.
    let activity = unsafe { JObject::from_raw(env, activity.cast()) };
    let intent = env
        .call_method(&activity, jni_str!("getIntent"), jni_sig!("()Landroid/content/Intent;"), &[])?
        .l()?;
    if intent.is_null() {
        return Ok(Vec::new());
    }
    let key = env.new_string(name)?;
    let found = env
        .call_method(
            &intent,
            jni_str!("getStringArrayExtra"),
            jni_sig!("(Ljava/lang/String;)[Ljava/lang/String;"),
            &[JValue::Object(&key)],
        )?
        .l()?;
    if found.is_null() {
        return Ok(Vec::new());
    }
    // SAFETY: what `getStringArrayExtra` returns is a String[], a local reference of the caller's
    // frame, which `found` gives up its claim to.
    let array: JObjectArray<JString> =
        unsafe { JObjectArray::<JString>::from_raw(env, found.into_raw().cast()) };
    let mut strings = Vec::new();
    for at in 0..array.len(env)? {
        let item = array.get_element(env, at)?;
        if !item.is_null() {
            strings.push(item.try_to_string(env)?);
        }
    }
    Ok(strings)
}

/// Loads `name` through the activity's class loader, which holds the app's classes.
#[cfg(target_os = "android")]
fn load<'local>(env: &mut Env<'local>, name: &str) -> jni::errors::Result<JClass<'local>> {
    let app = bevy_android::ANDROID_APP.get().ok_or(jni::errors::Error::NullPtr("activity"))?;
    // SAFETY: a global reference to the activity, which android-activity holds while the game
    // runs; a `JObject` deletes nothing as it is dropped.
    let activity = unsafe { JObject::from_raw(env, app.activity_as_ptr().cast()) };
    let loader = env
        .call_method(
            &activity,
            jni_str!("getClassLoader"),
            jni_sig!("()Ljava/lang/ClassLoader;"),
            &[],
        )?
        .l()?;
    let dotted = env.new_string(name)?;
    let class = env
        .call_method(
            &loader,
            jni_str!("loadClass"),
            jni_sig!("(Ljava/lang/String;)Ljava/lang/Class;"),
            &[JValue::Object(&dotted)],
        )?
        .l()?;
    // SAFETY: what `loadClass` returns is a Class, a local reference of this frame.
    Ok(unsafe { JClass::from_raw(env, class.into_raw()) })
}

/// Finds `name` among the JVM's own classes: a test's, with the JDK's classes.
#[cfg(not(target_os = "android"))]
fn load<'local>(env: &mut Env<'local>, name: &str) -> jni::errors::Result<JClass<'local>> {
    env.find_class(JNIString::new(name.replace('.', "/")))
}

/// Java's VM: the one the activity was started in; a test's own on the desktop.
fn vm() -> Option<JavaVM> {
    #[cfg(target_os = "android")]
    {
        let app = bevy_android::ANDROID_APP.get()?;
        // SAFETY: the VM the activity was started in, which outlives the game's threads.
        Some(unsafe { JavaVM::from_raw(app.vm_as_ptr().cast()) })
    }
    #[cfg(not(target_os = "android"))]
    {
        tests::vm()
    }
}
