import Foundation

/// iOS's own name of the device's model and its version, which GameAnalytics' events say they were
/// sent from.
enum GameAnalyticsIos {
    /// The device's model, as iOS names it: iPhone15,2.
    static func model() -> String? {
        var system = utsname()
        guard uname(&system) == 0 else {
            return nil
        }
        return withUnsafeBytes(of: &system.machine) { bytes in
            String(decoding: bytes.prefix(while: { $0 != 0 }), as: UTF8.self)
        }
    }

    /// The version of iOS it runs: 17.5.1. ProcessInfo's, which any thread may ask, where UIDevice's
    /// is the main thread's.
    static func version() -> String? {
        let version = ProcessInfo.processInfo.operatingSystemVersion
        return "\(version.majorVersion).\(version.minorVersion).\(version.patchVersion)"
    }
}
