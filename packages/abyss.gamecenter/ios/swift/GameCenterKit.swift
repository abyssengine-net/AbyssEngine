import Foundation
import GameKit
import UIKit

// What the package's C# asks of GameKit (scripts/GameCenterKit.cs). How far the player is in each
// achievement crosses as JSON, read as the C# record GameCenterProgress of scripts/GameCenter.cs. What
// GameKit's sign-in handler says reaches the C# through GameCenterKit.authenticated(player:failure:),
// which the engine writes for its [SwiftExport] method: the player by gamePlayerID, as the player
// signed in may be another after the game was behind (Game Center Programming Guide, "Authenticating
// a Local Player on the Device").

/// How far the player is in an achievement: its achievement ID in App Store Connect, and a whole
/// percent, which Game Center takes with no fraction; 100 completes it.
struct GameCenterProgress: Codable {
    let id: String
    let percent: Int32
}

enum GameCenterKit {
    /// Sets GameKit's sign-in handler, which starts signing the player in. GameKit calls it with a view
    /// controller where it needs the player to sign in, and with none once it has or hasn't; it calls it
    /// again as the game comes back to the front. Called once, from the engine's thread.
    static func authenticate() {
        Task { @MainActor in
            GKLocalPlayer.local.authenticateHandler = GameCenterKit.signedIn
        }
    }

    /// Every achievement App Store Connect has for the game, with how far the player is in each, a JSON
    /// list: GameKit loads only those the game has reported progress in, so the rest are at 0.
    static func achievements() async throws -> String {
        var percents: [String: Double] = [:]
        for achievement in try await GKAchievement.loadAchievements() {
            percents[achievement.identifier] = max(percents[achievement.identifier] ?? 0, achievement.percentComplete)
        }

        let progress = try await GKAchievementDescription.loadAchievementDescriptions().map { described -> GameCenterProgress in
            let percent = min(100, max(0, (percents[described.identifier] ?? 0).rounded(.down)))
            return GameCenterProgress(id: described.identifier, percent: Int32(percent))
        }

        return String(decoding: try JSONEncoder().encode(progress), as: UTF8.self)
    }

    /// Reports how far the player is in each achievement of a JSON list, in one call, as GameKit asks.
    /// Game Center keeps a percent only further than its own, and shows its banner as one completes.
    static func report(reports: String) async throws {
        let asked = try JSONDecoder().decode([GameCenterProgress].self, from: Data(reports.utf8))
        let achievements = asked.map { progress -> GKAchievement in
            let achievement = GKAchievement(identifier: progress.id)
            achievement.percentComplete = Double(progress.percent)
            achievement.showsCompletionBanner = true
            return achievement
        }

        try await GKAchievement.report(achievements)
    }

    /// GameKit's sign-in handler, on whatever thread GameKit calls it.
    private static func signedIn(_ controller: UIViewController?, _ error: Error?) {
        if let controller {
            Task { @MainActor in
                GameCenterKit.present(controller)
            }

            return
        }

        let player = GKLocalPlayer.local
        GameCenterKit.authenticated(player: player.isAuthenticated ? player.gamePlayerID : nil, failure: error?.localizedDescription)
    }

    /// Shows GameKit's sign-in over whatever the game shows: its own view, or a view controller a
    /// package presented over it.
    @MainActor
    private static func present(_ controller: UIViewController) {
        let scenes = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
        let scene = scenes.first { $0.activationState == .foregroundActive } ?? scenes.first
        guard var shown = (scene?.windows.first { $0.isKeyWindow } ?? scene?.windows.first)?.rootViewController else {
            return
        }

        while let over = shown.presentedViewController {
            shown = over
        }

        shown.present(controller, animated: true)
    }
}
