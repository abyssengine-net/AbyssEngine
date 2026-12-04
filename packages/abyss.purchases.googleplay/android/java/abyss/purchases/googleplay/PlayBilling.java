package abyss.purchases.googleplay;

import android.app.Activity;
import com.android.billingclient.api.AcknowledgePurchaseParams;
import com.android.billingclient.api.BillingClient;
import com.android.billingclient.api.BillingClientStateListener;
import com.android.billingclient.api.BillingFlowParams;
import com.android.billingclient.api.BillingResult;
import com.android.billingclient.api.ConsumeParams;
import com.android.billingclient.api.PendingPurchasesParams;
import com.android.billingclient.api.ProductDetails;
import com.android.billingclient.api.Purchase;
import com.android.billingclient.api.QueryProductDetailsParams;
import com.android.billingclient.api.QueryPurchasesParams;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import net.abyssengine.Abyss;
import net.abyssengine.Reply;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Google Play Billing for the package's C# (scripts/PlayBilling.cs). Each call answers through its
 * Reply with JSON the C# reads as its records: a response code and Google's message, and what was
 * asked for. Purchases Google Play tells of outside a purchase the game started go to C# through
 * updated().
 */
public final class PlayBilling {
    /** A purchase flow is under way already: one at a time, as Google Play shows one. */
    private static final int BUSY = 1000;

    private static BillingClient client;
    private static final Map<String, ProductDetails> details = new HashMap<>();
    private static Reply buying;

    private PlayBilling() {}

    /** Purchases Google Play told of outside a purchase flow: one paid for after it was pending, one bought outside the game. */
    static native void updated(String purchasesJson);

    public static synchronized void connect(Reply reply) {
        if (client == null) {
            client = BillingClient.newBuilder(Abyss.activity().getApplicationContext())
                .setListener(PlayBilling::purchasesUpdated)
                .enablePendingPurchases(PendingPurchasesParams.newBuilder().enableOneTimeProducts().enablePrepaidPlans().build())
                .enableAutoServiceReconnection()
                .build();
        }
        if (client.isReady()) {
            reply.done(result(BillingClient.BillingResponseCode.OK, "").toString());
            return;
        }
        client.startConnection(new BillingClientStateListener() {
            @Override
            public void onBillingSetupFinished(BillingResult result) {
                reply.done(result(result.getResponseCode(), result.getDebugMessage()).toString());
            }

            @Override
            public void onBillingServiceDisconnected() {
                // Reconnected on the next call (enableAutoServiceReconnection).
            }
        });
    }

    /** The products of {"inapp":[ids],"subs":[ids]} as Google Play sells them now. */
    public static void products(String queryJson, Reply reply) {
        if (!ready(reply)) {
            return;
        }
        try {
            JSONObject query = new JSONObject(queryJson);
            List<QueryProductDetailsParams> queries = new ArrayList<>();
            for (String type : new String[] {BillingClient.ProductType.INAPP, BillingClient.ProductType.SUBS}) {
                JSONArray ids = query.optJSONArray(type);
                if (ids == null || ids.length() == 0) {
                    continue;
                }
                List<QueryProductDetailsParams.Product> asked = new ArrayList<>();
                for (int i = 0; i < ids.length(); i++) {
                    asked.add(QueryProductDetailsParams.Product.newBuilder().setProductId(ids.getString(i)).setProductType(type).build());
                }
                queries.add(QueryProductDetailsParams.newBuilder().setProductList(asked).build());
            }
            ask(queries, 0, new JSONArray(), reply);
        } catch (JSONException e) {
            reply.fail(e);
        }
    }

    /** Each query in turn, as Google Play takes one kind of product a query. */
    private static void ask(List<QueryProductDetailsParams> queries, int next, JSONArray found, Reply reply) {
        if (next == queries.size()) {
            try {
                reply.done(result(BillingClient.BillingResponseCode.OK, "").put("products", found).toString());
            } catch (JSONException e) {
                reply.fail(e);
            }
            return;
        }
        client.queryProductDetailsAsync(queries.get(next), (result, answered) -> {
            if (result.getResponseCode() != BillingClient.BillingResponseCode.OK) {
                reply.done(result(result.getResponseCode(), result.getDebugMessage()).toString());
                return;
            }
            try {
                for (ProductDetails product : answered.getProductDetailsList()) {
                    synchronized (details) {
                        details.put(product.getProductId(), product);
                    }
                    found.put(describe(product));
                }
            } catch (JSONException e) {
                reply.fail(e);
                return;
            }
            ask(queries, next + 1, found, reply);
        });
    }

    /** Buys a product, a subscription by its base plan and offer, for the obfuscated account, or none. */
    public static void buy(String id, String type, String basePlan, String offer, String account, Reply reply) {
        if (!ready(reply)) {
            return;
        }
        ProductDetails known;
        synchronized (details) {
            known = details.get(id);
        }
        if (known != null) {
            launch(known, basePlan, offer, account, reply);
            return;
        }
        QueryProductDetailsParams.Product asked = QueryProductDetailsParams.Product.newBuilder().setProductId(id).setProductType(type).build();
        client.queryProductDetailsAsync(QueryProductDetailsParams.newBuilder().setProductList(List.of(asked)).build(), (result, answered) -> {
            if (result.getResponseCode() != BillingClient.BillingResponseCode.OK) {
                reply.done(result(result.getResponseCode(), result.getDebugMessage()).toString());
                return;
            }
            for (ProductDetails product : answered.getProductDetailsList()) {
                synchronized (details) {
                    details.put(product.getProductId(), product);
                }
                launch(product, basePlan, offer, account, reply);
                return;
            }
            reply.done(result(BillingClient.BillingResponseCode.ITEM_UNAVAILABLE, id + " is not sold in Google Play for this app").toString());
        });
    }

    private static void launch(ProductDetails product, String basePlan, String offer, String account, Reply reply) {
        BillingFlowParams.ProductDetailsParams.Builder part = BillingFlowParams.ProductDetailsParams.newBuilder().setProductDetails(product);
        if (BillingClient.ProductType.SUBS.equals(product.getProductType())) {
            String token = offerToken(product, basePlan, offer);
            if (token == null) {
                reply.done(result(BillingClient.BillingResponseCode.ITEM_UNAVAILABLE,
                    product.getProductId() + " has no base plan " + basePlan + (offer == null ? "" : " with the offer " + offer)).toString());
                return;
            }
            part.setOfferToken(token);
        }
        BillingFlowParams.Builder flow = BillingFlowParams.newBuilder().setProductDetailsParamsList(List.of(part.build()));
        if (account != null && !account.isEmpty()) {
            flow.setObfuscatedAccountId(account);
        }
        synchronized (PlayBilling.class) {
            if (buying != null) {
                reply.done(result(BUSY, "a purchase is under way").toString());
                return;
            }
            buying = reply;
        }
        Activity activity = Abyss.activity();
        activity.runOnUiThread(() -> {
            BillingResult started = client.launchBillingFlow(activity, flow.build());
            if (started.getResponseCode() != BillingClient.BillingResponseCode.OK) {
                settle(result(started.getResponseCode(), started.getDebugMessage()).toString());
            }
        });
    }

    /** Finishes a purchase the game granted: a consumable consumed, anything else acknowledged. */
    public static void finish(String token, boolean consume, Reply reply) {
        if (!ready(reply)) {
            return;
        }
        if (consume) {
            client.consumeAsync(ConsumeParams.newBuilder().setPurchaseToken(token).build(),
                (result, consumed) -> reply.done(result(result.getResponseCode(), result.getDebugMessage()).toString()));
        } else {
            client.acknowledgePurchase(AcknowledgePurchaseParams.newBuilder().setPurchaseToken(token).build(),
                result -> reply.done(result(result.getResponseCode(), result.getDebugMessage()).toString()));
        }
    }

    /** What the player has bought and Google Play keeps: unconsumed products and running subscriptions. */
    public static void owned(Reply reply) {
        if (!ready(reply)) {
            return;
        }
        client.queryPurchasesAsync(QueryPurchasesParams.newBuilder().setProductType(BillingClient.ProductType.INAPP).build(), (result, products) -> {
            if (result.getResponseCode() != BillingClient.BillingResponseCode.OK) {
                reply.done(result(result.getResponseCode(), result.getDebugMessage()).toString());
                return;
            }
            client.queryPurchasesAsync(QueryPurchasesParams.newBuilder().setProductType(BillingClient.ProductType.SUBS).build(), (subscribed, subscriptions) -> {
                List<Purchase> all = new ArrayList<>(products);
                all.addAll(subscriptions);
                // Subscriptions are not supported everywhere; what was found of the rest is still told.
                int code = subscribed.getResponseCode() == BillingClient.BillingResponseCode.FEATURE_NOT_SUPPORTED
                    ? BillingClient.BillingResponseCode.OK : subscribed.getResponseCode();
                reply.done(purchases(code, subscribed.getDebugMessage(), all));
            });
        });
    }

    private static void purchasesUpdated(BillingResult result, List<Purchase> bought) {
        String json = purchases(result.getResponseCode(), result.getDebugMessage(), bought);
        if (!settle(json)) {
            updated(json);
        }
    }

    /** Answers the purchase flow under way, where one is. */
    private static boolean settle(String json) {
        Reply waiting;
        synchronized (PlayBilling.class) {
            waiting = buying;
            buying = null;
        }
        if (waiting == null) {
            return false;
        }
        waiting.done(json);
        return true;
    }

    private static boolean ready(Reply reply) {
        if (client != null && client.isReady()) {
            return true;
        }
        reply.done(result(BillingClient.BillingResponseCode.SERVICE_DISCONNECTED, "Google Play Billing is not connected").toString());
        return false;
    }

    private static String offerToken(ProductDetails product, String basePlan, String offer) {
        List<ProductDetails.SubscriptionOfferDetails> offers = product.getSubscriptionOfferDetails();
        if (offers == null) {
            return null;
        }
        for (ProductDetails.SubscriptionOfferDetails each : offers) {
            boolean plan = basePlan == null ? each.getOfferId() == null : basePlan.equals(each.getBasePlanId());
            boolean offered = offer == null ? each.getOfferId() == null : offer.equals(each.getOfferId());
            if (plan && offered) {
                return each.getOfferToken();
            }
        }
        return null;
    }

    private static JSONObject describe(ProductDetails product) throws JSONException {
        JSONArray offers = new JSONArray();
        ProductDetails.OneTimePurchaseOfferDetails once = product.getOneTimePurchaseOfferDetails();
        if (once != null) {
            offers.put(offer(null, null, null, once.getFormattedPrice(), once.getPriceAmountMicros(), once.getPriceCurrencyCode()));
        }
        List<ProductDetails.SubscriptionOfferDetails> subscription = product.getSubscriptionOfferDetails();
        if (subscription != null) {
            for (ProductDetails.SubscriptionOfferDetails each : subscription) {
                // The price it renews at: the last phase, which recurs.
                List<ProductDetails.PricingPhase> phases = each.getPricingPhases().getPricingPhaseList();
                ProductDetails.PricingPhase renews = phases.get(phases.size() - 1);
                offers.put(offer(each.getBasePlanId(), each.getOfferId(), each.getOfferToken(),
                    renews.getFormattedPrice(), renews.getPriceAmountMicros(), renews.getPriceCurrencyCode()));
            }
        }
        return new JSONObject()
            .put("id", product.getProductId())
            .put("type", product.getProductType())
            .put("name", product.getName())
            .put("description", product.getDescription())
            .put("offers", offers);
    }

    private static JSONObject offer(String basePlan, String offer, String token, String price, long micros, String currency) throws JSONException {
        return new JSONObject()
            .put("basePlan", basePlan == null ? JSONObject.NULL : basePlan)
            .put("offer", offer == null ? JSONObject.NULL : offer)
            .put("token", token == null ? JSONObject.NULL : token)
            .put("price", price)
            .put("micros", micros)
            .put("currency", currency);
    }

    private static String purchases(int code, String message, List<Purchase> purchases) {
        try {
            JSONArray list = new JSONArray();
            if (purchases != null) {
                for (Purchase purchase : purchases) {
                    String account = purchase.getAccountIdentifiers() == null ? null : purchase.getAccountIdentifiers().getObfuscatedAccountId();
                    list.put(new JSONObject()
                        .put("products", new JSONArray(purchase.getProducts()))
                        .put("token", purchase.getPurchaseToken())
                        .put("orderId", purchase.getOrderId() == null ? JSONObject.NULL : purchase.getOrderId())
                        .put("time", purchase.getPurchaseTime())
                        .put("state", purchase.getPurchaseState())
                        .put("acknowledged", purchase.isAcknowledged())
                        .put("renewing", purchase.isAutoRenewing())
                        .put("account", account == null ? JSONObject.NULL : account)
                        .put("json", purchase.getOriginalJson())
                        .put("signature", purchase.getSignature()));
                }
            }
            return result(code, message).put("purchases", list).toString();
        } catch (JSONException e) {
            return "{\"code\":6,\"message\":\"" + e.getMessage().replace("\"", "'") + "\",\"purchases\":[]}";
        }
    }

    private static JSONObject result(int code, String message) {
        try {
            return new JSONObject().put("code", code).put("message", message == null ? "" : message);
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
    }
}
