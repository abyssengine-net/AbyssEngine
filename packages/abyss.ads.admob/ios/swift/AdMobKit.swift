import AppTrackingTransparency
import Foundation
import GoogleMobileAds
import UIKit
import UserMessagingPlatform

// What the package's C# asks of Google's Mobile Ads SDK and the User Messaging Platform (scripts/AdMobKit.cs),
// as its Java asks on Android (android/java/abyss/ads/admob/AdMobAds.java). Each call answers with JSON the C#
// reads as the records AdMobAnswer and AdMobShown of scripts/AdMobNetwork.cs, the same as the Java's: an error
// that means what one of Android's does has Android's name, so the C# reads both alike. What the banner
// covers reaches the C# through AdMobKit.bannerMoved(top:right:bottom:left:), which the engine writes for its
// [SwiftExport] method. Everything here runs on the main thread, as the SDK's views and UMP's forms ask.

/// What a call did, and the player's consent as the User Messaging Platform has it then.
struct AdMobAnswer: Codable {
    /// What went wrong, by Android's name for it, such as NO_FILL; empty where nothing did.
    let error: String
    let message: String
    let canRequestAds: Bool
    let privacyOptions: Bool
    /// The consent status, numbered as Android's ConsentInformation.ConsentStatus numbers it.
    let consent: Int32
}

/// How showing a full-screen ad ended: shown, rewarded, notReady or failed.
struct AdMobShown: Codable {
    let outcome: String
    let error: String
    let message: String
}

enum AdMobKit {
    /// Whether the game is made for children, as the last start said.
    @MainActor private static var children = false

    /// The SDK's start, made by the first ad asked for.
    @MainActor private static var started: Task<Void, Never>?

    /// The full-screen ad loaded for each slot, held until it is shown.
    @MainActor private static var loaded: [String: FullScreenPresentingAd] = [:]

    /// The full-screen ad showing, held as its delegate, which the ad holds weakly.
    @MainActor private static var presenting: Presenting?

    /// The banner shown, and the newest ask to show or hide one: the C# numbers its asks in the order it
    /// makes them, which may reach the main thread in another, so an older ask arriving late does nothing.
    @MainActor private static var banner: BannerHolder?
    @MainActor private static var newest: Int32 = 0

    /// Keeps whether the game is made for children for what is asked next, and answers the consent UMP kept
    /// from the last run. The app's ID reaches the SDK and UMP from the app's Info.plist
    /// (GADApplicationIdentifier), which the package's ios/Info.plist fills in, rather than from code.
    @MainActor
    static func start(app: String, children: Bool) async throws -> String {
        AdMobKit.children = children
        return AdMobKit.answer("", "")
    }

    /// Asks the player for consent with UMP's form, where the law needs it and they haven't answered, then
    /// asks iOS's tracking prompt where nothing asked it yet: UMP's IDFA explainer leads into the prompt
    /// where the game's AdMob account made one under Privacy & messaging, else the prompt is asked here.
    /// Never here for a game made for children, as Apple's Kids category doesn't allow it; UMP's explainer
    /// leads into it all the same, being the account's, so such a game's account makes none.
    @MainActor
    static func consent() async throws -> String {
        let parameters = RequestParameters()
        parameters.isTaggedForUnderAgeOfConsent = AdMobKit.children
        if let failed = await AdMobKit.done({ ConsentInformation.shared.requestConsentInfoUpdate(with: parameters, completionHandler: $0) }) {
            return AdMobKit.answer(failed: failed)
        }

        if let failed = await AdMobKit.done({ ConsentForm.loadAndPresentIfRequired(from: AdMobKit.shown(), completionHandler: $0) }) {
            return AdMobKit.answer(failed: failed)
        }

        if !AdMobKit.children && ATTrackingManager.trackingAuthorizationStatus == .notDetermined {
            _ = await ATTrackingManager.requestTrackingAuthorization()
        }

        return AdMobKit.answer("", "")
    }

    /// Opens UMP's form of what the player answered, for them to change it; answers once it closes.
    @MainActor
    static func privacyOptions() async throws -> String {
        if let failed = await AdMobKit.done({ ConsentForm.presentPrivacyOptionsForm(from: AdMobKit.shown(), completionHandler: $0) }) {
            return AdMobKit.answer(failed: failed)
        }

        return AdMobKit.answer("", "")
    }

    /// Loads a full-screen ad from its ad unit, a rewarded one or an interstitial, held for its slot until shown.
    @MainActor
    static func load(slot: String, rewarded: Bool, unit: String) async throws -> String {
        await AdMobKit.whenStarted()
        do {
            if rewarded {
                AdMobKit.loaded[slot] = try await RewardedAd.load(with: unit, request: Request())
            } else {
                AdMobKit.loaded[slot] = try await InterstitialAd.load(with: unit, request: Request())
            }
        } catch {
            return AdMobKit.answer(failed: error)
        }

        return AdMobKit.answer("", "")
    }

    /// Shows the ad held for a slot over the game; answers once it closes, rewarded where a rewarded ad's
    /// reward was earned, or at once where none is held.
    @MainActor
    static func show(slot: String) async throws -> String {
        guard let ad = AdMobKit.loaded.removeValue(forKey: slot) else {
            return AdMobKit.shown("notReady", "", "")
        }

        return await withCheckedContinuation { finished in
            let watching = Presenting(finished)
            AdMobKit.presenting = watching
            ad.fullScreenContentDelegate = watching
            if let rewarded = ad as? RewardedAd {
                rewarded.present(from: AdMobKit.shown()) { watching.earned = true }
            } else if let interstitial = ad as? InterstitialAd {
                interstitial.present(from: AdMobKit.shown())
            }
        }
    }

    /// Loads a banner from its ad unit and shows it over the game, at the top of its safe area or the
    /// bottom, in place of any shown; answers once it shows, or why it can't. Ask numbers it among the asks
    /// to show and to hide one.
    @MainActor
    static func showBanner(unit: String, top: Bool, ask: Int32) async throws -> String {
        AdMobKit.newest = max(AdMobKit.newest, ask)
        await AdMobKit.whenStarted()
        guard ask == AdMobKit.newest else {
            return AdMobKit.answer("CANCELLED", "the banner was hidden before it showed")
        }

        guard let root = AdMobKit.root() else {
            return AdMobKit.answer("NO_VIEW", "the game has no view to show the banner over")
        }

        AdMobKit.removeBanner()
        let holder = BannerHolder(unit: unit, top: top, ask: ask, over: root)
        AdMobKit.banner = holder
        let (answer, shows) = await withCheckedContinuation { holder.load(answering: $0) }
        if !shows && AdMobKit.banner === holder {
            AdMobKit.removeBanner()
        }

        return answer
    }

    /// Takes the banner away, where one shown by an earlier ask shows. Called from the engine's thread.
    static func hideBanner(ask: Int32) {
        Task { @MainActor in
            AdMobKit.newest = max(AdMobKit.newest, ask)
            if let banner = AdMobKit.banner, banner.ask < ask {
                AdMobKit.removeBanner()
            }
        }
    }

    /// Runs once the SDK has started, starting it where nothing has yet, with the requests made for children
    /// where the game is: rated for general audiences and treated as a child's, as Android's are.
    @MainActor
    private static func whenStarted() async {
        if AdMobKit.started == nil {
            if AdMobKit.children {
                let configuration = MobileAds.shared.requestConfiguration
                configuration.ageRestrictedTreatment = .child
                configuration.maxAdContentRating = GADMaxAdContentRating.general
            }

            AdMobKit.started = Task { @MainActor in
                await withCheckedContinuation { (finished: CheckedContinuation<Void, Never>) in
                    MobileAds.shared.start { _ in finished.resume() }
                }
            }
        }

        await AdMobKit.started?.value
    }

    /// Waits for a call of UMP's that answers through a completion handler, and gives back its error.
    @MainActor
    private static func done(_ call: (@escaping @Sendable (Error?) -> Void) -> Void) async -> Error? {
        await withCheckedContinuation { finished in
            call { finished.resume(returning: $0) }
        }
    }

    @MainActor
    fileprivate static func removeBanner() {
        guard let holder = AdMobKit.banner else {
            return
        }

        AdMobKit.banner = nil
        holder.remove()
        AdMobKit.bannerMoved(top: 0, right: 0, bottom: 0, left: 0)
    }

    /// The view controller of the game's window.
    @MainActor
    fileprivate static func root() -> UIViewController? {
        let scenes = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
        let scene = scenes.first { $0.activationState == .foregroundActive } ?? scenes.first
        return (scene?.windows.first { $0.isKeyWindow } ?? scene?.windows.first)?.rootViewController
    }

    /// The view controller a form or an ad is presented from: the game's, or one a package presented over it.
    @MainActor
    private static func shown() -> UIViewController? {
        guard var shown = AdMobKit.root() else {
            return nil
        }

        while let over = shown.presentedViewController {
            shown = over
        }

        return shown
    }

    /// An answer with the player's consent as UMP has it now.
    @MainActor
    fileprivate static func answer(_ error: String, _ message: String) -> String {
        let consent = ConsentInformation.shared
        // UMP numbers its statuses unknown 0, required 1, not required 2, obtained 3 (UMPConsentInformation.h);
        // Android's, which the C# reads, unknown 0, not required 1, required 2, obtained 3.
        let status: Int32
        switch consent.consentStatus {
        case .required:
            status = 2
        case .notRequired:
            status = 1
        case .obtained:
            status = 3
        default:
            status = 0
        }

        let answer = AdMobAnswer(
            error: error,
            message: message,
            canRequestAds: consent.canRequestAds,
            privacyOptions: consent.privacyOptionsRequirementStatus == .required,
            consent: status)
        return AdMobKit.json(answer)
    }

    @MainActor
    fileprivate static func answer(failed error: Error) -> String {
        AdMobKit.answer(AdMobKit.name(of: error as NSError), error.localizedDescription)
    }

    fileprivate static func shown(_ outcome: String, _ error: String, _ message: String) -> String {
        AdMobKit.json(AdMobShown(outcome: outcome, error: error, message: message))
    }

    /// An error by Android's name for what it means, where Android has one, else by the iOS SDK's own.
    fileprivate static func name(of error: NSError) -> String {
        if error.domain == GADErrorDomain {
            // GADRequestError.h and GADPresentationError.h.
            switch error.code {
            case 0: return "INVALID_REQUEST"
            case 1: return "NO_FILL"
            case 2: return "NETWORK_ERROR"
            case 3: return "SERVER_ERROR"
            case 5: return "TIMEOUT"
            case 11: return "INTERNAL_ERROR"
            case 12: return "INVALID_ARGUMENT"
            case 15: return "AD_NOT_READY"
            case 18, 19: return "AD_ALREADY_USED"
            case 20: return "APP_ID_MISSING"
            case 21: return "NOT_MAIN_THREAD"
            default: return "ERROR_\(error.code)"
            }
        }

        if error.domain == UMPErrorDomain {
            // UMPError.h: Android's FormError has INTERNET_ERROR and TIME_OUT for UMP's network and timeout.
            switch error.code {
            case 3: return "INTERNET_ERROR"
            case 8: return "TIME_OUT"
            case 2, 4: return "INVALID_OPERATION"
            default: return "INTERNAL_ERROR"
            }
        }

        if error.domain == NSURLErrorDomain {
            return "NETWORK_ERROR"
        }

        return "ERROR_\(error.code)"
    }

    private static func json<T: Encodable>(_ value: T) -> String {
        // Encoding a struct of strings, booleans and a number can't fail.
        String(decoding: (try? JSONEncoder().encode(value)) ?? Data("{}".utf8), as: UTF8.self)
    }
}

/// A full-screen ad's delegate while it shows: answers once it closes, or couldn't be shown.
@MainActor
private final class Presenting: NSObject, FullScreenContentDelegate {
    var earned = false
    private var finished: CheckedContinuation<String, Never>?

    init(_ finished: CheckedContinuation<String, Never>) {
        self.finished = finished
    }

    func adDidDismissFullScreenContent(_ ad: FullScreenPresentingAd) {
        finish(AdMobKit.shown(earned ? "rewarded" : "shown", "", ""))
    }

    func ad(_ ad: FullScreenPresentingAd, didFailToPresentFullScreenContentWithError error: Error) {
        finish(AdMobKit.shown("failed", AdMobKit.name(of: error as NSError), error.localizedDescription))
    }

    private func finish(_ answer: String) {
        finished?.resume(returning: answer)
        finished = nil
    }
}

/// A view as large as the game's that holds the banner inside its safe area, at its edge and centered across
/// it. Its own layout follows the game's view as it turns or its safe area moves: the banner is placed again,
/// and loaded again where the safe area's width changed. Touches anywhere but on the banner reach the game.
@MainActor
private final class BannerHolder: UIView, BannerViewDelegate {
    let ask: Int32
    private let top: Bool
    private let banner: BannerView
    private var width: CGFloat = 0
    private var height: CGFloat = 0
    private var told: Float = -1
    /// Answers the first load: the C#'s answer, and whether the banner shows.
    private var answering: CheckedContinuation<(String, Bool), Never>?

    init(unit: String, top: Bool, ask: Int32, over root: UIViewController) {
        self.ask = ask
        self.top = top
        banner = BannerView(adSize: AdSizeBanner)
        super.init(frame: root.view.bounds)
        autoresizingMask = [.flexibleWidth, .flexibleHeight]
        backgroundColor = .clear
        banner.adUnitID = unit
        banner.rootViewController = root
        banner.delegate = self
        banner.translatesAutoresizingMaskIntoConstraints = false
        addSubview(banner)
        let edge = top
            ? banner.topAnchor.constraint(equalTo: safeAreaLayoutGuide.topAnchor)
            : banner.bottomAnchor.constraint(equalTo: safeAreaLayoutGuide.bottomAnchor)
        NSLayoutConstraint.activate([banner.centerXAnchor.constraint(equalTo: safeAreaLayoutGuide.centerXAnchor), edge])
        root.view.addSubview(self)
    }

    required init?(coder: NSCoder) {
        nil
    }

    /// Loads the banner at the safe area's width, answering once the first loads or fails.
    func load(answering: CheckedContinuation<(String, Bool), Never>) {
        self.answering = answering
        layoutIfNeeded()
        load()
    }

    func remove() {
        finish(AdMobKit.answer("CANCELLED", "the banner was hidden before it showed"), shows: false)
        banner.delegate = nil
        removeFromSuperview()
    }

    override func hitTest(_ point: CGPoint, with event: UIEvent?) -> UIView? {
        let hit = super.hitTest(point, with: event)
        return hit === self ? nil : hit
    }

    override func safeAreaInsetsDidChange() {
        super.safeAreaInsetsDidChange()
        setNeedsLayout()
    }

    override func layoutSubviews() {
        super.layoutSubviews()
        if answering == nil && height > 0 && across() != width {
            // One loaded again for a new width keeps the one it shows where it can't load.
            load()
        }

        tell()
    }

    func bannerViewDidReceiveAd(_ bannerView: BannerView) {
        height = bannerView.adSize.size.height
        tell()
        finish(AdMobKit.answer("", ""), shows: true)
    }

    func bannerView(_ bannerView: BannerView, didFailToReceiveAdWithError error: Error) {
        finish(AdMobKit.answer(failed: error), shows: false)
    }

    private func load() {
        width = across()
        banner.adSize = largeAnchoredAdaptiveBanner(width: width)
        banner.load(Request())
    }

    /// The safe area's width, in points, which an adaptive banner is asked for in.
    private func across() -> CGFloat {
        max(1, bounds.inset(by: safeAreaInsets).width)
    }

    /// Tells the C# what the banner covers, in points, which iOS's safe area and the engine's are measured
    /// in (a window's logical pixels are its points): the edge's safe inset and the banner's height.
    private func tell() {
        guard height > 0 else {
            return
        }

        let reach = Float((top ? safeAreaInsets.top : safeAreaInsets.bottom) + height)
        if reach != told {
            told = reach
            AdMobKit.bannerMoved(top: top ? reach : 0, right: 0, bottom: top ? 0 : reach, left: 0)
        }
    }

    private func finish(_ answer: String, shows: Bool) {
        answering?.resume(returning: (answer, shows))
        answering = nil
    }
}
