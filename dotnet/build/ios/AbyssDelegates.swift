// The app's delegate and its scene's, which hand what UIKit tells them on to the delegates the
// game's packages name in their package.json - "ios": { "delegate": "PushDelegate" } - each an
// NSObject that is a UIApplicationDelegate, a UIWindowSceneDelegate or both. Written by the engine's
// build (dotnet/build/AbyssBuildSwift.cs) from dotnet/build/ios/AbyssDelegates.swift into the game's
// Swift package, the packages' modules imported and their delegates made where the marks are.
//
// winit follows the app by UIKit's notifications and sets no delegate, so the engine's winit is told
// this one's name (abyss-core's src/window.rs), and UIKit makes it as the app starts. The scene's is
// named by the app's Info.plist (the editor's IOSPackagePlists), never by this one: UIKit asks an
// app's delegate for the configuration of a new scene alone, so a scene restored from a run before,
// a run of a version without these, would have none. A callback below is handed to every package's
// delegate that has it, and the app's delegate has it only where one of theirs does, so UIKit does
// for the app what it would for theirs; any other a package's delegate has is handed to the first
// one that has it.

import UIKit
//abyss:imports

/// Each package's delegate, in the order of the game's packages: made with the app's delegate, on the
/// main thread, and read there alone afterwards, as UIKit calls a delegate there.
nonisolated(unsafe) private var delegates: [NSObject] = []

/// The callbacks handed to every package's delegate that has one, rather than to the first.
private let handedToEach: [Selector] = [
    #selector(AbyssApplicationDelegate.application(_:willFinishLaunchingWithOptions:)),
    #selector(AbyssApplicationDelegate.application(_:didFinishLaunchingWithOptions:)),
    #selector(AbyssApplicationDelegate.application(_:didRegisterForRemoteNotificationsWithDeviceToken:)),
    #selector(AbyssApplicationDelegate.application(_:didFailToRegisterForRemoteNotificationsWithError:)),
    #selector(AbyssApplicationDelegate.application(_:didReceiveRemoteNotification:fetchCompletionHandler:)),
    #selector(AbyssApplicationDelegate.applicationDidReceiveMemoryWarning(_:)),
    #selector(AbyssApplicationDelegate.applicationSignificantTimeChange(_:)),
    #selector(AbyssApplicationDelegate.applicationWillTerminate(_:)),
    #selector(AbyssSceneDelegate.scene(_:willConnectTo:options:)),
    #selector(AbyssSceneDelegate.sceneDidDisconnect(_:)),
    #selector(AbyssSceneDelegate.sceneDidBecomeActive(_:)),
    #selector(AbyssSceneDelegate.sceneWillResignActive(_:)),
    #selector(AbyssSceneDelegate.sceneWillEnterForeground(_:)),
    #selector(AbyssSceneDelegate.sceneDidEnterBackground(_:)),
    #selector(AbyssSceneDelegate.scene(_:openURLContexts:)),
    #selector(AbyssSceneDelegate.scene(_:willContinueUserActivityWithType:)),
    #selector(AbyssSceneDelegate.scene(_:continue:)),
    #selector(AbyssSceneDelegate.scene(_:didFailToContinueUserActivityWithType:error:)),
    #selector(AbyssSceneDelegate.windowScene(_:performActionFor:completionHandler:)),
]

/// The app's delegate's callback that configures a scene, which none gives: the Info.plist names the scene's delegate.
private let configuring = #selector(UIApplicationDelegate.application(_:configurationForConnecting:options:))

/// Whether a delegate of the engine's has the callback `selector`: one handed to each where a
/// package's delegate has it, any other where the engine's own class or a package's delegate has it,
/// but the scene's configuring.
private func has(_ selector: Selector, ownClass: Bool) -> Bool {
    if selector == configuring {
        return false
    }
    let packages = delegates.contains { $0.responds(to: selector) }
    return handedToEach.contains(selector) ? packages : ownClass || packages
}

/// What every package's delegate gives back to one of UIKit's completion handlers: told on the main
/// thread once each has, the first answer of each counted.
private final class Answers<Answer> {
    private var given: [Answer] = []
    private let count: Int
    private let done: ([Answer]) -> Void

    init(count: Int, done: @escaping ([Answer]) -> Void) {
        self.count = count
        self.done = done
        if count == 0 {
            done([])
        }
    }

    /// An answer of one delegate's, from any thread.
    func give(_ answer: Answer) {
        DispatchQueue.main.async {
            guard self.given.count < self.count else {
                return
            }
            self.given.append(answer)
            if self.given.count == self.count {
                self.done(self.given)
            }
        }
    }

    /// The handler one delegate is given, which counts its first answer alone.
    func handler() -> (Answer) -> Void {
        var answered = false
        return { answer in
            if !answered {
                answered = true
                self.give(answer)
            }
        }
    }
}

/// The app's delegate, which UIKit makes as the app starts, by its name.
@objc(AbyssApplicationDelegate)
final class AbyssApplicationDelegate: UIResponder, UIApplicationDelegate {
    override init() {
        super.init()
        delegates = [
//abyss:delegates
        ]
    }

    private var packages: [UIApplicationDelegate] {
        delegates.compactMap { $0 as? UIApplicationDelegate }
    }

    nonisolated override func responds(to selector: Selector!) -> Bool {
        has(selector, ownClass: super.responds(to: selector))
    }

    nonisolated override func forwardingTarget(for selector: Selector!) -> Any? {
        delegates.first { $0.responds(to: selector) }
    }

    func application(_ application: UIApplication, willFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]? = nil) -> Bool {
        // Whether the app can open what it was launched for: unless every delegate that says says no.
        let said = packages.compactMap { $0.application?(application, willFinishLaunchingWithOptions: launchOptions) }
        return said.isEmpty || said.contains(true)
    }

    func application(_ application: UIApplication, didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]? = nil) -> Bool {
        let said = packages.compactMap { $0.application?(application, didFinishLaunchingWithOptions: launchOptions) }
        return said.isEmpty || said.contains(true)
    }

    func application(_ application: UIApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {
        for delegate in packages {
            delegate.application?(application, didRegisterForRemoteNotificationsWithDeviceToken: deviceToken)
        }
    }

    func application(_ application: UIApplication, didFailToRegisterForRemoteNotificationsWithError error: Error) {
        for delegate in packages {
            delegate.application?(application, didFailToRegisterForRemoteNotificationsWithError: error)
        }
    }

    func application(_ application: UIApplication, didReceiveRemoteNotification userInfo: [AnyHashable: Any], fetchCompletionHandler completionHandler: @escaping (UIBackgroundFetchResult) -> Void) {
        let selector = #selector(AbyssApplicationDelegate.application(_:didReceiveRemoteNotification:fetchCompletionHandler:))
        let answering = packages.filter { $0.responds(to: selector) }
        // New data where any delegate fetched some, else failed where any failed.
        let answers = Answers<UIBackgroundFetchResult>(count: answering.count) { results in
            completionHandler(results.contains(.newData) ? .newData : results.contains(.failed) ? .failed : .noData)
        }
        for delegate in answering {
            delegate.application?(application, didReceiveRemoteNotification: userInfo, fetchCompletionHandler: answers.handler())
        }
    }

    func applicationDidReceiveMemoryWarning(_ application: UIApplication) {
        for delegate in packages {
            delegate.applicationDidReceiveMemoryWarning?(application)
        }
    }

    func applicationSignificantTimeChange(_ application: UIApplication) {
        for delegate in packages {
            delegate.applicationSignificantTimeChange?(application)
        }
    }

    func applicationWillTerminate(_ application: UIApplication) {
        for delegate in packages {
            delegate.applicationWillTerminate?(application)
        }
    }
}

/// The scene's delegate, which UIKit makes as the game's scene connects, as the app's Info.plist says.
@objc(AbyssSceneDelegate)
final class AbyssSceneDelegate: UIResponder, UIWindowSceneDelegate {
    private var packages: [UISceneDelegate] {
        delegates.compactMap { $0 as? UISceneDelegate }
    }

    nonisolated override func responds(to selector: Selector!) -> Bool {
        has(selector, ownClass: super.responds(to: selector))
    }

    nonisolated override func forwardingTarget(for selector: Selector!) -> Any? {
        delegates.first { $0.responds(to: selector) }
    }

    func scene(_ scene: UIScene, willConnectTo session: UISceneSession, options connectionOptions: UIScene.ConnectionOptions) {
        for delegate in packages {
            delegate.scene?(scene, willConnectTo: session, options: connectionOptions)
        }
    }

    func sceneDidDisconnect(_ scene: UIScene) {
        for delegate in packages {
            delegate.sceneDidDisconnect?(scene)
        }
    }

    func sceneDidBecomeActive(_ scene: UIScene) {
        for delegate in packages {
            delegate.sceneDidBecomeActive?(scene)
        }
    }

    func sceneWillResignActive(_ scene: UIScene) {
        for delegate in packages {
            delegate.sceneWillResignActive?(scene)
        }
    }

    func sceneWillEnterForeground(_ scene: UIScene) {
        for delegate in packages {
            delegate.sceneWillEnterForeground?(scene)
        }
    }

    func sceneDidEnterBackground(_ scene: UIScene) {
        for delegate in packages {
            delegate.sceneDidEnterBackground?(scene)
        }
    }

    func scene(_ scene: UIScene, openURLContexts URLContexts: Set<UIOpenURLContext>) {
        for delegate in packages {
            delegate.scene?(scene, openURLContexts: URLContexts)
        }
    }

    func scene(_ scene: UIScene, willContinueUserActivityWithType userActivityType: String) {
        for delegate in packages {
            delegate.scene?(scene, willContinueUserActivityWithType: userActivityType)
        }
    }

    func scene(_ scene: UIScene, continue userActivity: NSUserActivity) {
        for delegate in packages {
            delegate.scene?(scene, continue: userActivity)
        }
    }

    func scene(_ scene: UIScene, didFailToContinueUserActivityWithType userActivityType: String, error: Error) {
        for delegate in packages {
            delegate.scene?(scene, didFailToContinueUserActivityWithType: userActivityType, error: error)
        }
    }

    func windowScene(_ windowScene: UIWindowScene, performActionFor shortcutItem: UIApplicationShortcutItem, completionHandler: @escaping (Bool) -> Void) {
        let selector = #selector(AbyssSceneDelegate.windowScene(_:performActionFor:completionHandler:))
        let answering = packages.compactMap { $0 as? UIWindowSceneDelegate }.filter { $0.responds(to: selector) }
        // Handled where any delegate handled it.
        let answers = Answers<Bool>(count: answering.count) { handled in completionHandler(handled.contains(true)) }
        for delegate in answering {
            delegate.windowScene?(windowScene, performActionFor: shortcutItem, completionHandler: answers.handler())
        }
    }
}

/// Kept by the linker, as the build names it (-u), so the object of these delegates is linked from
/// the library and UIKit finds them by name; nothing calls it.
@_cdecl("abyss_application_delegate")
public func abyss_application_delegate() -> UnsafeRawPointer {
    UnsafeRawPointer(Unmanaged.passUnretained(AbyssApplicationDelegate.self as AnyObject).toOpaque())
}
