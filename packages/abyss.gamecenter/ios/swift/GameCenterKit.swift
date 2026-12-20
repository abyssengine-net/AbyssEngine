import Foundation
import GameKit
import UIKit

// What the package's C# asks of GameKit (scripts/GameCenterKit.cs). How far the player is in each
// achievement crosses as JSON, read as the C# record GameCenterProgress of scripts/GameCenter.cs, and a
// leaderboard's scores as GameCenterScores. What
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

/// A leaderboard's scores as GameKit loaded them. A problem the C# knows is answered as its name, with
/// GameKit's words for it, rather than thrown: "unknown", no leaderboard of the ID; "recurring", a
/// time span asked of a recurring leaderboard; "friends", the friends list not shared; "network",
/// Game Center not reached; "signin", the player not signed in.
struct GameCenterScores: Codable {
    let entries: [GameCenterScore]
    let player: GameCenterScore?
    let total: Int64
    let problem: String
    let message: String

    init(entries: [GameCenterScore], player: GameCenterScore?, total: Int64) {
        self.entries = entries
        self.player = player
        self.total = total
        problem = ""
        message = ""
    }

    init(problem: String, message: String) {
        entries = []
        player = nil
        total = -1
        self.problem = problem
        self.message = message
    }
}

/// A player's score on a leaderboard: its rank from 1, the name the player shows others, and
/// whether it is the score of the player signed in.
struct GameCenterScore: Codable {
    let rank: Int64
    let name: String
    let score: Int64
    let isPlayer: Bool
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

    /// Submits a score to the leaderboard of an ID for the player signed in: Game Center keeps their
    /// best of each time span, by the leaderboard's order in App Store Connect.
    static func submitScore(id: String, score: Int64) async throws {
        try await GKLeaderboard.submitScore(Int(score), context: 0, player: GKLocalPlayer.local, leaderboardIDs: [id])
    }

    /// Scores of the leaderboard of an ID, a JSON object: `count` of them from the rank `from`, at most
    /// 100 (GKLeaderboard's loadEntries(for:timeScope:range:)), of a time span, GKLeaderboard.TimeScope's
    /// raw value, everyone's or the friends', with the player's own and how many there are. GameKit
    /// asks the player to share their friends list first where they haven't said whether they do.
    static func scores(id: String, span: Int32, friends: Bool, from: Int32, count: Int32) async throws -> String {
        let scores: GameCenterScores
        do {
            scores = try await GameCenterKit.load(id: id, span: span, friends: friends, from: from, count: count)
        } catch let error as GKError {
            guard let problem = GameCenterKit.problem(of: error.code) else {
                throw error
            }

            scores = GameCenterScores(problem: problem, message: error.localizedDescription)
        } catch let error as URLError {
            scores = GameCenterScores(problem: "network", message: error.localizedDescription)
        }

        return String(decoding: try JSONEncoder().encode(scores), as: UTF8.self)
    }

    /// Opens Game Center's own screen of the leaderboard of an ID, its time span's scores first, or of
    /// every leaderboard of the game where the ID is empty, through the access point, which shows it
    /// whether or not the game shows the access point itself.
    @MainActor
    static func show(id: String, span: Int32) {
        if id.isEmpty {
            GKAccessPoint.shared.trigger(state: .leaderboards) {}
        } else {
            GKAccessPoint.shared.trigger(leaderboardID: id, playerScope: .global, timeScope: GameCenterKit.timeScope(span)) {}
        }
    }

    private static func load(id: String, span: Int32, friends: Bool, from: Int32, count: Int32) async throws -> GameCenterScores {
        guard let leaderboard = try await GKLeaderboard.loadLeaderboards(IDs: [id]).first else {
            return GameCenterScores(problem: "unknown", message: "")
        }

        // A recurring leaderboard's scores are its current occurrence's, whatever time scope is asked:
        // the scope is a classic leaderboard's alone.
        let scope = GameCenterKit.timeScope(span)
        if leaderboard.type == .recurring && scope != .allTime {
            return GameCenterScores(problem: "recurring", message: "")
        }

        if friends {
            switch try await GKLocalPlayer.local.loadFriendsAuthorizationStatus() {
            case .authorized:
                break
            case .notDetermined:
                // Loading the friends shows GameKit's request to share them, with the app's
                // NSGKFriendListUsageDescription; a no throws friendListDenied.
                _ = try await GKLocalPlayer.local.loadFriends()
            default:
                return GameCenterScores(problem: "friends", message: "")
            }
        }

        let (own, entries, total) = try await leaderboard.loadEntries(
            for: friends ? .friendsOnly : .global,
            timeScope: scope,
            range: NSRange(location: Int(from), length: Int(count)))
        let player = GKLocalPlayer.local.gamePlayerID
        return GameCenterScores(
            entries: entries.map { GameCenterKit.score(of: $0, player: player) },
            player: own.map { GameCenterKit.score(of: $0, player: player) },
            total: Int64(total))
    }

    private static func score(of entry: GKLeaderboard.Entry, player: String) -> GameCenterScore {
        GameCenterScore(rank: Int64(entry.rank), name: entry.player.displayName, score: Int64(entry.score), isPlayer: entry.player.gamePlayerID == player)
    }

    /// GKLeaderboard.TimeScope of the C#'s span, which is its raw value: today 0, week 1, all time 2.
    private static func timeScope(_ span: Int32) -> GKLeaderboard.TimeScope {
        GKLeaderboard.TimeScope(rawValue: Int(span)) ?? .allTime
    }

    /// The problem the C# knows an error of GameKit's as; nil for one it doesn't, which is thrown.
    private static func problem(of code: GKError.Code) -> String? {
        switch code {
        case .notAuthenticated:
            return "signin"
        case .communicationsFailure, .connectionTimeout:
            return "network"
        case .friendListDenied, .friendListRestricted:
            return "friends"
        default:
            return nil
        }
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
