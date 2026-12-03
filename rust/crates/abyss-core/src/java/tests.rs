//! Calls into Java, made in a JVM of the tests' own: the JDK's at `JAVA_HOME`, started once for
//! every test in the process. Where there is none, a test that needs it says so and checks nothing.

use std::path::PathBuf;
use std::sync::OnceLock;

use jni::{InitArgsBuilder, JNIVersion, JavaVM};

use super::*;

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
        let arguments = InitArgsBuilder::new().version(JNIVersion::V1_8).build().ok()?;
        let vm = JavaVM::with_libjvm(arguments, || Ok(library)).ok()?;
        Some(vm.get_raw() as usize)
    });
    // SAFETY: the VM started above, which lives as long as the process.
    raw.map(|raw| unsafe { JavaVM::from_raw(raw as *mut jni::sys::JavaVM) })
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
