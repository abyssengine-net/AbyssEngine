import Foundation
import StoreKit
import UIKit

// What the package's C# asks of StoreKit 2 (scripts/AppStoreKit.cs), each call answered with JSON that
// scripts/AppStoreData.cs reads. Transactions StoreKit tells of later reach the C# through
// AppStoreKit.updated(update:), which the engine writes for its [SwiftExport] method.

/// Why StoreKit couldn't do what was asked: a kind the C# knows, and StoreKit's own words.
struct AppStoreFailure: Codable {
    let kind: String
    let message: String
}

/// A product as the App Store sells it, its price as the store shows it and as a decimal number.
struct AppStoreListed: Codable {
    let id: String
    let name: String
    let description: String
    let price: String
    let amount: String
    let currency: String
}

struct AppStoreProducts: Codable {
    let products: [AppStoreListed]
    let failure: AppStoreFailure?
}

/// A verified transaction, with its signed JWS for a game's server.
struct AppStoreTransaction: Codable {
    let id: String
    let productId: String
    let time: Int64
    let jws: String
    let account: String?
    let shared: Bool
    let expires: Int64?
    let renews: Bool
    let revoked: Bool
    let renewal: Bool
}

struct AppStoreTransactions: Codable {
    let transactions: [AppStoreTransaction]
    let failure: AppStoreFailure?
}

struct AppStoreBuying: Codable {
    let outcome: String
    let transaction: AppStoreTransaction?
    let failure: AppStoreFailure?
}

struct AppStoreFinished: Codable {
    let failure: AppStoreFailure?
}

enum AppStoreKit {
    /// Unfinished transactions by id, as StoreKit gave them, for finish(id:) to finish.
    private static let lock = NSLock()
    nonisolated(unsafe) private static var held: [UInt64: Transaction] = [:]
    nonisolated(unsafe) private static var listening: Task<Void, Never>?

    /// Starts the one listener for the game's life, then tells every verified unfinished transaction:
    /// one left as the game last ran, one paid for after it was deferred, one bought outside the game.
    static func connect() async -> String {
        lock.withLock {
            if listening == nil {
                listening = Task.detached { await listen() }
            }
        }

        var told: [AppStoreTransaction] = []
        for await result in Transaction.unfinished {
            if case .verified(let transaction) = result {
                told.append(await keep(transaction, result.jwsRepresentation))
            }
        }

        return encoded(AppStoreTransactions(transactions: told, failure: nil))
    }

    /// The products of the ids, a JSON list, as the App Store sells them; those it doesn't are left out.
    static func products(ids: String) async -> String {
        do {
            let asked = try JSONDecoder().decode([String].self, from: Data(ids.utf8))
            let sold = try await Product.products(for: asked).map { product in
                AppStoreListed(
                    id: product.id,
                    name: product.displayName,
                    description: product.description,
                    price: product.displayPrice,
                    amount: "\(product.price)",
                    currency: product.priceFormatStyle.currencyCode)
            }
            return encoded(AppStoreProducts(products: sold, failure: nil))
        } catch {
            return encoded(AppStoreProducts(products: [], failure: failure(of: error)))
        }
    }

    /// Buys a product as the App Store asks the player, for an account's UUID or none.
    static func buy(id: String, account: String?) async -> String {
        do {
            guard let product = try await Product.products(for: [id]).first else {
                return encoded(AppStoreBuying(outcome: "failed", transaction: nil, failure: AppStoreFailure(kind: "unknownProduct", message: "no product \(id)")))
            }

            var options: Set<Product.PurchaseOption> = []
            if let account, let token = UUID(uuidString: account) {
                options.insert(.appAccountToken(token))
            }

            switch try await purchase(product, options) {
            case .success(let verification):
                switch verification {
                case .verified(let transaction):
                    return encoded(AppStoreBuying(outcome: "bought", transaction: await keep(transaction, verification.jwsRepresentation), failure: nil))
                case .unverified(_, let error):
                    return encoded(AppStoreBuying(outcome: "failed", transaction: nil, failure: AppStoreFailure(kind: "unverified", message: described(error))))
                }
            case .pending:
                return encoded(AppStoreBuying(outcome: "pending", transaction: nil, failure: nil))
            case .userCancelled:
                return encoded(AppStoreBuying(outcome: "cancelled", transaction: nil, failure: nil))
            @unknown default:
                return encoded(AppStoreBuying(outcome: "failed", transaction: nil, failure: AppStoreFailure(kind: "other", message: "an ending of the purchase this version of the package doesn't know")))
            }
        } catch {
            return encoded(AppStoreBuying(outcome: "failed", transaction: nil, failure: failure(of: error)))
        }
    }

    /// Finishes an unfinished transaction by its id: a consumable used up, anything else kept.
    static func finish(id: String) async -> String {
        guard let key = UInt64(id) else {
            return encoded(AppStoreFinished(failure: AppStoreFailure(kind: "other", message: "\(id) is no transaction's id")))
        }

        var transaction = lock.withLock { held.removeValue(forKey: key) }
        if transaction == nil {
            for await result in Transaction.unfinished {
                if case .verified(let unfinished) = result, unfinished.id == key {
                    transaction = unfinished
                }
            }
        }

        guard let transaction else {
            return encoded(AppStoreFinished(failure: AppStoreFailure(kind: "other", message: "no unfinished transaction \(id)")))
        }

        await transaction.finish()
        return encoded(AppStoreFinished(failure: nil))
    }

    /// What the player owns: non-consumables and subscriptions that run, a family member's shared ones too.
    static func owned() async -> String {
        var owned: [AppStoreTransaction] = []
        for await result in Transaction.currentEntitlements {
            guard case .verified(let transaction) = result, transaction.revocationDate == nil else {
                continue
            }

            owned.append(told(transaction, result.jwsRepresentation, renews: await renews(transaction)))
        }

        return encoded(AppStoreTransactions(transactions: owned, failure: nil))
    }

    /// Asks the App Store for the player's purchases, which may ask them to sign in, then what they own.
    static func restore() async -> String {
        do {
            try await AppStore.sync()
        } catch {
            return encoded(AppStoreTransactions(transactions: [], failure: failure(of: error)))
        }

        return await owned()
    }

    /// Every transaction StoreKit tells of from now on: a purchase paid for after it was deferred or made
    /// outside the game, a renewal, a refund.
    private static func listen() async {
        for await result in Transaction.updates {
            if case .verified(let transaction) = result {
                AppStoreKit.updated(update: encoded(await keep(transaction, result.jwsRepresentation)))
            }
        }
    }

    /// A transaction told to the C#: kept to be finished where it is a purchase; a subscription's
    /// renewal finished here, as the purchase it renews was granted, and told only as a change of what
    /// the player owns.
    private static func keep(_ transaction: Transaction, _ jws: String) async -> AppStoreTransaction {
        let renewal = transaction.productType == .autoRenewable && transaction.id != transaction.originalID
        if renewal {
            await transaction.finish()
        } else if transaction.revocationDate == nil {
            lock.withLock { held[transaction.id] = transaction }
        }

        return told(transaction, jws, renews: false)
    }

    private static func told(_ transaction: Transaction, _ jws: String, renews: Bool) -> AppStoreTransaction {
        AppStoreTransaction(
            id: String(transaction.id),
            productId: transaction.productID,
            time: milliseconds(transaction.purchaseDate),
            jws: jws,
            account: transaction.appAccountToken?.uuidString,
            shared: transaction.ownershipType == .familyShared,
            expires: transaction.expirationDate.map(milliseconds),
            renews: renews,
            revoked: transaction.revocationDate != nil,
            renewal: transaction.productType == .autoRenewable && transaction.id != transaction.originalID)
    }

    /// Whether a subscription renews as it runs out, as its group's status says; false for anything else.
    private static func renews(_ transaction: Transaction) async -> Bool {
        guard let group = transaction.subscriptionGroupID, let statuses = try? await Product.SubscriptionInfo.status(for: group) else {
            return false
        }

        for status in statuses {
            if case .verified(let current) = status.transaction, current.originalID == transaction.originalID,
               case .verified(let renewal) = status.renewalInfo {
                return renewal.willAutoRenew
            }
        }

        return false
    }

    /// The purchase sheet, shown over the game's scene where it has one.
    private static func purchase(_ product: Product, _ options: Set<Product.PurchaseOption>) async throws -> Product.PurchaseResult {
        let scene = await MainActor.run {
            UIApplication.shared.connectedScenes.first { $0.activationState == .foregroundActive } as? UIWindowScene
        }

        if let scene {
            return try await product.purchase(confirmIn: scene, options: options)
        }

        return try await product.purchase(options: options)
    }

    /// What kind of failure an error of StoreKit's is to the C#, with StoreKit's words for it.
    private static func failure(of error: Error) -> AppStoreFailure {
        let kind: String
        switch error {
        case StoreKitError.networkError:
            kind = "notConnected"
        case StoreKitError.userCancelled:
            kind = "cancelled"
        case StoreKitError.notAvailableInStorefront, Product.PurchaseError.productUnavailable:
            kind = "unknownProduct"
        case Product.PurchaseError.purchaseNotAllowed:
            kind = "notAllowed"
        default:
            kind = "other"
        }

        return AppStoreFailure(kind: kind, message: described(error))
    }

    private static func described(_ error: Error) -> String {
        (error as? LocalizedError)?.errorDescription ?? "\(error)"
    }

    private static func milliseconds(_ date: Date) -> Int64 {
        Int64((date.timeIntervalSince1970 * 1000).rounded())
    }

    private static func encoded<T: Encodable>(_ value: T) -> String {
        guard let data = try? JSONEncoder().encode(value) else {
            return "{}"
        }

        return String(decoding: data, as: UTF8.self)
    }
}
