//! Calls into Java, made in a JVM of the tests' own: the JDK's at `JAVA_HOME`, started once for
//! every test in the process, with the engine's `Reply` and the tests' own class, [`LATER`],
//! compiled for it. Where there is no JDK, a test that needs it says so and checks nothing.

use std::path::{Path, PathBuf};
use std::sync::OnceLock;

use jni::{InitArgsBuilder, JNIVersion, JavaVM};

use super::*;

/// The tests' Java: methods that settle their Reply later, on a thread of their own, and one that
/// calls a native method a test binds.
const LATER: &str = r#"
package abysstest;

import net.abyssengine.Reply;

public final class Later {
    public static void twice(int value, Reply reply) {
        new Thread(() -> reply.done(value * 2)).start();
    }

    public static void text(String value, Reply reply) { reply.done(value + "!"); }

    public static void bytes(Reply reply) { reply.done(new byte[] { 1, 2 }); }

    public static void nothing(Reply reply) { reply.done(); }

    public static void fails(Reply reply) { reply.fail(new IllegalStateException("no products")); }

    public static void throwsNow(Reply reply) { throw new IllegalStateException("not connected"); }

    public static native void told(String text, int count);

    public static void tell() { told("hi", 3); }

    public static void tellNothing() { told(null, 0); }

    public static void unbound() { }
}
"#;

/// The tests' JVM, started the first time one is asked for; none without a JDK at `JAVA_HOME`.
pub(super) fn vm() -> Option<JavaVM> {
    static STARTED: OnceLock<Option<usize>> = OnceLock::new();
    let raw = *STARTED.get_or_init(|| {
        let home = PathBuf::from(std::env::var_os("JAVA_HOME")?);
        let library = [
            home.join("bin").join("server").join("jvm.dll"),
            home.join("lib").join("server").join("libjvm.so"),
            home.join("lib").join("server").join("libjvm.dylib"),
        ]
        .into_iter()
        .find(|path| path.exists())?;
        let classes = compiled(&home)?;
        let arguments = InitArgsBuilder::new()
            .version(JNIVersion::V1_8)
            .option(format!("-Djava.class.path={}", classes.display()))
            .build()
            .ok()?;
        let vm = JavaVM::with_libjvm(arguments, || Ok(library)).ok()?;
        Some(vm.get_raw() as usize)
    });
    // SAFETY: the VM started above, which lives as long as the process.
    raw.map(|raw| unsafe { JavaVM::from_raw(raw as *mut jni::sys::JavaVM) })
}

/// The engine's `Reply` and [`LATER`] compiled by the JDK at `home` into a folder of the tests' own;
/// none where they cannot be.
fn compiled(home: &Path) -> Option<PathBuf> {
    let folder = std::env::temp_dir().join(format!("abyss-java-tests-{}", std::process::id()));
    let sources = folder.join("sources");
    std::fs::create_dir_all(&sources).ok()?;
    let reply = Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../dotnet/build/android/abyss/Reply.java");
    std::fs::copy(reply, sources.join("Reply.java")).ok()?;
    std::fs::write(sources.join("Later.java"), LATER).ok()?;
    let javac = home.join("bin").join(if cfg!(windows) { "javac.exe" } else { "javac" });
    let classes = folder.join("classes");
    let made = std::process::Command::new(javac)
        .arg("-d")
        .arg(&classes)
        .arg(sources.join("Reply.java"))
        .arg(sources.join("Later.java"))
        .status()
        .ok()?;
    made.success().then_some(classes)
}

/// Whether there is a JVM to call; said where there is none.
fn java() -> bool {
    let there = vm().is_some();
    if !there {
        eprintln!("no JDK at JAVA_HOME, so this test of calls into Java checks nothing");
    }
    there
}

/// A method's signature is its arguments' kinds and its result's.
#[test]
fn a_signature_is_its_arguments_and_its_result() {
    assert_eq!(signature(&[], Kind::Void), "()V");
    assert_eq!(
        signature(
            &[
                Argument::Bool(true),
                Argument::Int(1),
                Argument::Long(2),
                Argument::Float(3.0),
                Argument::Double(4.0),
                Argument::String(None),
                Argument::Bytes(None),
            ],
            Kind::String
        ),
        "(ZIJFDLjava/lang/String;[B)Ljava/lang/String;"
    );
    assert_eq!(signature(&[Argument::Int(0)], Kind::Bytes), "(I)[B");
}

/// Each kind crosses both ways, a string as UTF-8 whatever its letters, and a null string or array
/// as one.
#[test]
fn each_kind_crosses_both_ways() {
    if !java() {
        return;
    }
    let call = |class, method, arguments: &[Argument], returns| {
        call_static(class, method, arguments, returns).expect("it answers")
    };
    assert_eq!(
        call("java.lang.Integer", "parseInt", &[Argument::String(Some("42"))], Kind::Int),
        Value::Int(42)
    );
    assert_eq!(
        call("java.lang.Math", "max", &[Argument::Long(1 << 40), Argument::Long(3)], Kind::Long),
        Value::Long(1 << 40)
    );
    assert_eq!(
        call("java.lang.Math", "max", &[Argument::Float(1.5), Argument::Float(-2.0)], Kind::Float),
        Value::Float(1.5)
    );
    assert_eq!(
        call("java.lang.Math", "abs", &[Argument::Double(-2.25)], Kind::Double),
        Value::Double(2.25)
    );
    assert_eq!(
        call("java.lang.Boolean", "parseBoolean", &[Argument::String(Some("TRUE"))], Kind::Bool),
        Value::Bool(true)
    );
    assert_eq!(
        call("java.lang.Boolean", "parseBoolean", &[Argument::String(None)], Kind::Bool),
        Value::Bool(false),
        "a null string"
    );
    assert_eq!(
        call(
            "java.net.URLEncoder",
            "encode",
            &[Argument::String(Some("€ café")), Argument::String(Some("UTF-8"))],
            Kind::String
        ),
        Value::String(Some("%E2%82%AC+caf%C3%A9".into()))
    );
    assert_eq!(
        call(
            "java.net.URLDecoder",
            "decode",
            &[Argument::String(Some("%E2%82%AC+caf%C3%A9")), Argument::String(Some("UTF-8"))],
            Kind::String
        ),
        Value::String(Some("€ café".into()))
    );
    assert_eq!(
        call(
            "java.lang.System",
            "getProperty",
            &[Argument::String(Some("abyss.nothing"))],
            Kind::String
        ),
        Value::String(None),
        "a null string returned"
    );
    assert_eq!(
        call(
            "java.util.Arrays",
            "copyOf",
            &[Argument::Bytes(Some(&[1, 2, 250])), Argument::Int(2)],
            Kind::Bytes
        ),
        Value::Bytes(Some(vec![1, 2]))
    );
    assert_eq!(call("java.lang.System", "gc", &[], Kind::Void), Value::Void);
}

/// What Java throws comes back as its class and its message, and so does a class or a method that
/// is not there; the thread calls Java again after it.
#[test]
fn what_java_throws_comes_back_and_the_thread_calls_again() {
    if !java() {
        return;
    }
    let Err(CallError::Thrown(text)) =
        call_static("java.lang.Integer", "parseInt", &[Argument::String(Some("x"))], Kind::Int)
    else {
        panic!("parseInt(\"x\") throws");
    };
    assert!(text.contains("java.lang.NumberFormatException") && text.contains("\"x\""), "{text}");

    let Err(CallError::Thrown(text)) = call_static("acme.Missing", "nothing", &[], Kind::Void)
    else {
        panic!("no such class");
    };
    assert!(text.contains("acme/Missing") || text.contains("acme.Missing"), "{text}");

    let Err(CallError::Thrown(text)) = call_static("java.lang.Math", "nothing", &[], Kind::Void)
    else {
        panic!("no such method");
    };
    assert_eq!(text, "java.lang.Math has no static method nothing()V");

    let Err(CallError::Thrown(text)) = call_static(
        "java.util.Arrays",
        "copyOf",
        &[Argument::Bytes(None), Argument::Int(1)],
        Kind::Bytes,
    ) else {
        panic!("copyOf(null) throws");
    };
    assert!(text.contains("NullPointerException"), "{text}");

    assert_eq!(
        call_static("java.lang.Integer", "parseInt", &[Argument::String(Some("7"))], Kind::Int),
        Ok(Value::Int(7))
    );
}

/// Any thread calls, each attached to the VM as it first does; a class loaded once is kept.
#[test]
fn any_thread_calls() {
    if !java() {
        return;
    }
    let threads: Vec<_> = (0..4)
        .map(|n| {
            std::thread::spawn(move || {
                call_static("java.lang.Math", "abs", &[Argument::Int(-n)], Kind::Int)
            })
        })
        .collect();
    for (n, thread) in threads.into_iter().enumerate() {
        assert_eq!(thread.join().unwrap(), Ok(Value::Int(n as i32)));
    }
    assert!(classes().lock().unwrap().contains_key("java.lang.Math"));
}

/// What each call's Reply settled with, by the call's number, waiting a while for each: Java may
/// settle on a thread of its own. Answers to other calls are kept for their own wait.
fn answers(calls: &[u64]) -> HashMap<u64, Result<Value, String>> {
    let mut found = HashMap::new();
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(5);
    while calls.iter().any(|call| !found.contains_key(call)) && std::time::Instant::now() < deadline
    {
        match take_settled() {
            Some((call, said)) => {
                found.insert(call, said);
            }
            None => std::thread::sleep(std::time::Duration::from_millis(5)),
        }
    }
    found
}

/// A method given a Reply settles it later, from any thread, with each kind or a failure; one that
/// throws as it is called fails at once, its Reply never settled.
#[test]
fn a_reply_settles_a_call_later_from_any_thread() {
    if !java() {
        return;
    }
    call_static_later("abysstest.Later", "twice", &[Argument::Int(21)], 101).unwrap();
    call_static_later("abysstest.Later", "text", &[Argument::String(Some("hi"))], 102).unwrap();
    call_static_later("abysstest.Later", "bytes", &[], 103).unwrap();
    call_static_later("abysstest.Later", "nothing", &[], 104).unwrap();
    call_static_later("abysstest.Later", "fails", &[], 105).unwrap();
    let Err(CallError::Thrown(text)) = call_static_later("abysstest.Later", "throwsNow", &[], 106)
    else {
        panic!("it throws as it is called");
    };
    assert!(text.contains("not connected"), "{text}");

    let found = answers(&[101, 102, 103, 104, 105]);
    assert_eq!(found[&101], Ok(Value::Int(42)), "from Java's own thread");
    assert_eq!(found[&102], Ok(Value::String(Some("hi!".into()))));
    assert_eq!(found[&103], Ok(Value::Bytes(Some(vec![1, 2]))));
    assert_eq!(found[&104], Ok(Value::Void));
    assert_eq!(found[&105], Err("java.lang.IllegalStateException: no products".into()));
    assert!(!found.contains_key(&106));
}

/// What [`told`] was given, as a game's entry point would read it.
static TOLD: Mutex<Vec<(Option<String>, i32)>> = Mutex::new(Vec::new());

/// A native method's function, as the engine's C# writes one for a `[JavaExport]` method: JNI's
/// environment, the class, and the method's arguments, a string read through [`read_object`].
extern "system" fn told(env: *mut JNIEnv, _class: jni::sys::jclass, text: jobject, count: jint) {
    // SAFETY: the environment this native method was given, and its String argument.
    let text =
        unsafe { read_object(env, text, false) }.map(|bytes| String::from_utf8(bytes).unwrap());
    TOLD.lock().unwrap().push((text, count));
}

/// A class's native method bound to a function runs it, with its arguments, a null string as none;
/// one the class does not declare native cannot be bound, and says why.
#[test]
fn a_native_method_runs_what_it_is_bound_to() {
    if !java() {
        return;
    }
    // SAFETY: `told` takes what (Ljava/lang/String;I)V says.
    unsafe { register("abysstest.Later", "told", "(Ljava/lang/String;I)V", told as *mut c_void) }
        .unwrap();
    call_static("abysstest.Later", "tell", &[], Kind::Void).unwrap();
    call_static("abysstest.Later", "tellNothing", &[], Kind::Void).unwrap();
    assert_eq!(*TOLD.lock().unwrap(), [(Some("hi".to_owned()), 3), (None, 0)]);

    // SAFETY: as above; the method is not native, so nothing is bound.
    let unbound = unsafe { register("abysstest.Later", "unbound", "()V", told as *mut c_void) };
    let Err(CallError::Thrown(text)) = unbound else {
        panic!("no native method to bind");
    };
    assert!(text.contains("unbound"), "{text}");
}
