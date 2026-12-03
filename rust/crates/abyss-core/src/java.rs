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

use std::collections::HashMap;
use std::sync::{Mutex, OnceLock};

use jni::objects::{JByteArray, JClass, JObject, JString};
use jni::refs::Global;
use jni::signature::{JavaType, Primitive, RuntimeMethodSignature};
use jni::strings::JNIString;
use jni::sys::jvalue;
use jni::{Env, JValue, JValueOwned, JavaVM, jni_sig, jni_str};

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
    let vm = vm().ok_or(CallError::NoJava)?;
    let signature = signature(arguments, returns);
    vm.attach_current_thread(|env| -> Result<Value, CallError> {
        // Room for the class, the arguments' strings and arrays, the result and an exception's text.
        env.with_local_frame(8 + arguments.len(), |env| -> Result<Value, CallError> {
            match call_in(env, class, method, &signature, arguments, returns) {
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
    let values: Vec<jvalue> = arguments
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

    // SAFETY: the method was found by this very signature, which `values` follow argument for
    // argument, and `returns` is its result's type.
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
