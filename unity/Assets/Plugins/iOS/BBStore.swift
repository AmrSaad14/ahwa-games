// App Store purchases for the iPhone app with StoreKit 2, called from C# (Scripts/Billing.cs):
//   BBStore_Buy(productId, accountToken)  Apple's purchase sheet; accountToken is a UUID made from the player id,
//                                          so the server credits only the account that paid
//   BBStore_Restore()                      purchases paid for but not finished yet (the app closed mid-way), and
//                                          the subscriptions in force (a renewal moves VIP / no-ads on)
//   BBStore_Finish(transactionId)          once the server has credited it
// Results go back as UnitySendMessage("Board Battles", "OnPurchase", "productId|apple:<id>|<signed transaction>")
// and "OnBillingError", "code". The server checks Apple's signature on every transaction (server/appstore.ts).
// Product ids are the same as on Google Play: season_pass, boost_win2x_5, boost_win2x_10, starter_pack,
// bundle_andalus, stickers_cafe (consumable), no_ads_monthly and vip_monthly (auto-renewable subscriptions).
import Foundation
import StoreKit

@_silgen_name("UnitySendMessage")
func BBUnitySendMessage(_ obj: UnsafePointer<CChar>, _ method: UnsafePointer<CChar>, _ msg: UnsafePointer<CChar>)

private func send(_ method: String, _ value: String) {
    DispatchQueue.main.async { BBUnitySendMessage("Board Battles", method, value) }
}

@MainActor
final class BBStore {
    static let shared = BBStore()
    private var waiting: [UInt64: Transaction] = [:]
    private var updates: Task<Void, Never>?

    /// Purchases that finish outside the sheet (renewals, Ask to Buy, a purchase made on another device).
    func listen() {
        if updates != nil { return }
        updates = Task { @MainActor in
            for await r in Transaction.updates { BBStore.shared.report(r) }
        }
    }

    func report(_ r: VerificationResult<Transaction>) {
        // the server checks Apple's signature itself, so even a transaction the phone couldn't check goes there
        let t: Transaction
        switch r {
        case .verified(let x): t = x
        case .unverified(let x, _): t = x
        }
        if t.revocationDate != nil { Task { await t.finish() }; return }
        if let exp = t.expirationDate, exp < Date() { Task { await t.finish() }; return }
        waiting[t.id] = t
        send("OnPurchase", "\(t.productID)|apple:\(t.id)|\(r.jwsRepresentation)")
    }

    func buy(_ id: String, _ account: String) async {
        listen()
        do {
            guard let p = try await Product.products(for: [id]).first else { send("OnBillingError", "no_product"); return }
            var options: Set<Product.PurchaseOption> = []
            if let u = UUID(uuidString: account) { options.insert(.appAccountToken(u)) }
            switch try await p.purchase(options: options) {
            case .success(let r): report(r)
            case .userCancelled: send("OnBillingError", "cancelled")
            case .pending: send("OnBillingError", "pending")
            @unknown default: send("OnBillingError", "unavailable")
            }
        } catch {
            send("OnBillingError", "unavailable")
        }
    }

    func restore() async {
        listen()
        for await r in Transaction.unfinished { report(r) }
        for await r in Transaction.currentEntitlements {
            if case .verified(let t) = r, t.productType == .autoRenewable, waiting[t.id] == nil { report(r) }
        }
    }

    func finish(_ id: UInt64) async {
        if let t = waiting.removeValue(forKey: id) { await t.finish(); return }
        for await r in Transaction.unfinished {
            if case .verified(let t) = r, t.id == id { await t.finish() }
        }
    }
}

@_cdecl("BBStore_Buy")
public func BBStore_Buy(_ product: UnsafePointer<CChar>, _ account: UnsafePointer<CChar>) {
    let p = String(cString: product), a = String(cString: account)
    Task { @MainActor in await BBStore.shared.buy(p, a) }
}

@_cdecl("BBStore_Restore")
public func BBStore_Restore() {
    Task { @MainActor in await BBStore.shared.restore() }
}

@_cdecl("BBStore_Finish")
public func BBStore_Finish(_ transactionId: UnsafePointer<CChar>) {
    guard let id = UInt64(String(cString: transactionId)) else { return }
    Task { @MainActor in await BBStore.shared.finish(id) }
}
