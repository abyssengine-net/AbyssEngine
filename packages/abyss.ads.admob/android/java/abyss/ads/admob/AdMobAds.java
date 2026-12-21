package abyss.ads.admob;

import android.app.Activity;
import android.graphics.Rect;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.FrameLayout;
import com.google.android.libraries.ads.mobile.sdk.MobileAds;
import com.google.android.libraries.ads.mobile.sdk.banner.AdSize;
import com.google.android.libraries.ads.mobile.sdk.banner.AdView;
import com.google.android.libraries.ads.mobile.sdk.banner.BannerAd;
import com.google.android.libraries.ads.mobile.sdk.banner.BannerAdRequest;
import com.google.android.libraries.ads.mobile.sdk.common.AdLoadCallback;
import com.google.android.libraries.ads.mobile.sdk.common.AdRequest;
import com.google.android.libraries.ads.mobile.sdk.common.AgeRestrictedTreatment;
import com.google.android.libraries.ads.mobile.sdk.common.FullScreenContentError;
import com.google.android.libraries.ads.mobile.sdk.common.LoadAdError;
import com.google.android.libraries.ads.mobile.sdk.common.RequestConfiguration;
import com.google.android.libraries.ads.mobile.sdk.initialization.InitializationConfig;
import com.google.android.libraries.ads.mobile.sdk.interstitial.InterstitialAd;
import com.google.android.libraries.ads.mobile.sdk.interstitial.InterstitialAdEventCallback;
import com.google.android.libraries.ads.mobile.sdk.rewarded.RewardedAd;
import com.google.android.libraries.ads.mobile.sdk.rewarded.RewardedAdEventCallback;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.FormError;
import com.google.android.ump.UserMessagingPlatform;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.atomic.AtomicBoolean;
import net.abyssengine.Abyss;
import net.abyssengine.Reply;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Google AdMob for the package's C# (scripts/AdMobAds.cs): ads from the GMA Next-Gen SDK, and the
 * player's consent from the User Messaging Platform. Each call answers through its Reply with JSON the
 * C# reads as its records: what went wrong, by the SDK's own name for it, or nothing, and the player's
 * consent as the platform has it then. What the banner covers goes to C# through bannerMoved().
 */
public final class AdMobAds {
    /** What waits for the SDK to start: failure is null where it started. */
    private interface Started {
        void run(String failure);
    }

    private static final Object lock = new Object();
    private static String appId = "";
    private static boolean forChildren;
    private static boolean starting;
    private static boolean started;
    private static String startFailure;
    private static final List<Started> waiting = new ArrayList<>();

    /** How many banners were asked for or hidden: an ask still waiting is let go of once another follows it. */
    private static int bannerAsks;

    /** The full-screen ad loaded for each slot, held until it is shown. */
    private static final Map<String, Object> loaded = new HashMap<>();

    // The banner's, kept on the UI thread alone.
    private static AdView banner;
    private static String bannerUnit;
    private static boolean bannerTop;
    private static AdSize bannerSize;
    private static int bannerWidth;
    private static boolean bannerLoaded;
    private static boolean watching;

    private AdMobAds() {}

    /**
     * What the banner covers of the game's view: how far in from each edge it reaches, the safe area
     * beside it included, in the view's logical pixels; all 0 once it is gone.
     */
    static native void bannerMoved(float top, float right, float bottom, float left);

    /**
     * Keeps the app's ID, and whether the game is made for children, for what is asked next; answers
     * the player's consent as the platform kept it from the game's last run. The SDK itself is started
     * by the first ad asked for, which is once ads may be asked, as Google asks.
     */
    public static void start(String app, boolean children, Reply reply) {
        synchronized (lock) {
            appId = app;
            forChildren = children;
        }
        reply.done(answer("", ""));
    }

    /** Asks the player for consent with the platform's form, where the law needs it and they haven't answered. */
    public static void consent(Reply reply) {
        Activity activity = Abyss.activity();
        ConsentRequestParameters asked;
        synchronized (lock) {
            asked = new ConsentRequestParameters.Builder().setTagForUnderAgeOfConsent(forChildren).setAdMobAppId(appId).build();
        }
        activity.runOnUiThread(() -> UserMessagingPlatform.getConsentInformation(activity).requestConsentInfoUpdate(
            activity,
            asked,
            () -> UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity, error -> reply.done(answer(error))),
            error -> reply.done(answer(error))));
    }

    /** Opens the platform's form of what the player answered, for them to change it; answers once it closes. */
    public static void privacyOptions(Reply reply) {
        Activity activity = Abyss.activity();
        activity.runOnUiThread(() -> UserMessagingPlatform.showPrivacyOptionsForm(activity, error -> reply.done(answer(error))));
    }

    /** Loads a full-screen ad from its ad unit, a rewarded one or an interstitial, held for its slot until it is shown. */
    public static void load(String slot, boolean rewarded, String unit, Reply reply) {
        whenStarted(failure -> {
            if (failure != null) {
                reply.done(answer("NOT_STARTED", failure));
                return;
            }
            AdRequest request = new AdRequest.Builder(unit).build();
            if (rewarded) {
                RewardedAd.load(request, new AdLoadCallback<RewardedAd>() {
                    @Override
                    public void onAdLoaded(RewardedAd ad) {
                        hold(slot, ad);
                        reply.done(answer("", ""));
                    }

                    @Override
                    public void onAdFailedToLoad(LoadAdError error) {
                        reply.done(answer(error.getCode().name(), error.getMessage()));
                    }
                });
            } else {
                InterstitialAd.load(request, new AdLoadCallback<InterstitialAd>() {
                    @Override
                    public void onAdLoaded(InterstitialAd ad) {
                        hold(slot, ad);
                        reply.done(answer("", ""));
                    }

                    @Override
                    public void onAdFailedToLoad(LoadAdError error) {
                        reply.done(answer(error.getCode().name(), error.getMessage()));
                    }
                });
            }
        });
    }

    /**
     * Shows the ad held for a slot over the game, in the SDK's own activity; answers once it closes,
     * rewarded where a rewarded ad's reward was earned, or at once where none is held.
     */
    public static void show(String slot, Reply reply) {
        Object ad;
        synchronized (lock) {
            ad = loaded.remove(slot);
        }
        if (ad == null) {
            reply.done(shown("notReady", "", ""));
            return;
        }
        Activity activity = Abyss.activity();
        AtomicBoolean earned = new AtomicBoolean();
        activity.runOnUiThread(() -> {
            if (ad instanceof RewardedAd rewarded) {
                rewarded.setAdEventCallback(new RewardedAdEventCallback() {
                    @Override
                    public void onAdDismissedFullScreenContent() {
                        reply.done(shown(earned.get() ? "rewarded" : "shown", "", ""));
                    }

                    @Override
                    public void onAdFailedToShowFullScreenContent(FullScreenContentError error) {
                        reply.done(shown("failed", error.getCode().name(), error.getMessage()));
                    }
                });
                rewarded.show(activity, reward -> earned.set(true));
            } else {
                InterstitialAd interstitial = (InterstitialAd) ad;
                interstitial.setAdEventCallback(new InterstitialAdEventCallback() {
                    @Override
                    public void onAdDismissedFullScreenContent() {
                        reply.done(shown("shown", "", ""));
                    }

                    @Override
                    public void onAdFailedToShowFullScreenContent(FullScreenContentError error) {
                        reply.done(shown("failed", error.getCode().name(), error.getMessage()));
                    }
                });
                interstitial.show(activity);
            }
        });
    }

    /**
     * Loads a banner from its ad unit and shows it over the game, at the bottom of its view or the top,
     * inside the safe area, in place of any shown; answers once it shows, or why it can't.
     */
    public static void showBanner(String unit, boolean top, Reply reply) {
        int ask;
        synchronized (lock) {
            ask = ++bannerAsks;
        }
        whenStarted(failure -> {
            if (failure != null) {
                reply.done(answer("NOT_STARTED", failure));
                return;
            }
            Activity activity = Abyss.activity();
            activity.runOnUiThread(() -> {
                synchronized (lock) {
                    if (ask != bannerAsks) {
                        reply.done(answer("CANCELLED", "the banner was hidden before it showed"));
                        return;
                    }
                }
                removeBanner();
                watch(activity);
                AdView view = new AdView(activity);
                banner = view;
                bannerUnit = unit;
                bannerTop = top;
                bannerLoaded = false;
                int edge = (top ? Gravity.TOP : Gravity.BOTTOM) | Gravity.CENTER_HORIZONTAL;
                activity.addContentView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, edge));
                loadBanner(activity, view, reply);
            });
        });
    }

    /** Takes the banner away, where one shows. */
    public static void hideBanner() {
        synchronized (lock) {
            bannerAsks++;
        }
        Activity activity = Abyss.activity();
        if (activity != null) {
            activity.runOnUiThread(AdMobAds::removeBanner);
        }
    }

    private static void hold(String slot, Object ad) {
        synchronized (lock) {
            loaded.put(slot, ad);
        }
    }

    /** Runs then once the SDK has started, starting it where nothing has yet. */
    private static void whenStarted(Started then) {
        boolean ready;
        boolean start = false;
        String failure;
        synchronized (lock) {
            ready = started;
            failure = startFailure;
            if (!ready) {
                waiting.add(then);
                start = !starting;
                starting = true;
            }
        }
        if (ready) {
            then.run(failure);
        } else if (start) {
            // Off the UI thread and the engine's, as the SDK asks (MobileAds.initialize is a worker thread's).
            new Thread(AdMobAds::initialize, "AdMob start").start();
        }
    }

    private static void initialize() {
        String app;
        boolean children;
        synchronized (lock) {
            app = appId;
            children = forChildren;
        }
        RequestConfiguration.Builder requests = new RequestConfiguration.Builder();
        if (children) {
            requests.setAgeRestrictedTreatment(AgeRestrictedTreatment.CHILD)
                .setMaxAdContentRating(RequestConfiguration.MaxAdContentRating.MAX_AD_CONTENT_RATING_G);
        }
        try {
            InitializationConfig config = new InitializationConfig.Builder(app).setRequestConfiguration(requests.build()).build();
            MobileAds.initialize(Abyss.activity().getApplicationContext(), config, status -> startedWith(null));
        } catch (RuntimeException failed) {
            startedWith(String.valueOf(failed));
        }
    }

    private static void startedWith(String failure) {
        List<Started> ready;
        synchronized (lock) {
            started = true;
            startFailure = failure;
            ready = new ArrayList<>(waiting);
            waiting.clear();
        }
        for (Started each : ready) {
            each.run(failure);
        }
    }

    /**
     * Asks for a banner as wide as the safe area is, placed in it. One loaded again for a new width
     * has no reply, and keeps the one it shows where it can't load.
     */
    private static void loadBanner(Activity activity, AdView view, Reply reply) {
        int width = widthFor(activity);
        AdSize size = AdSize.getLargeAnchoredAdaptiveBannerAdSize(activity, width);
        bannerWidth = width;
        place();
        view.loadAd(new BannerAdRequest.Builder(bannerUnit, size).build(), new AdLoadCallback<BannerAd>() {
            @Override
            public void onAdLoaded(BannerAd ad) {
                activity.runOnUiThread(() -> {
                    if (banner == view) {
                        bannerSize = size;
                        bannerLoaded = true;
                        tell(activity);
                    }
                });
                if (reply != null) {
                    reply.done(answer("", ""));
                }
            }

            @Override
            public void onAdFailedToLoad(LoadAdError error) {
                if (reply == null) {
                    return;
                }
                activity.runOnUiThread(() -> {
                    if (banner == view) {
                        removeBanner();
                    }
                });
                reply.done(answer(error.getCode().name(), error.getMessage()));
            }
        });
    }

    /** The safe area's width, in the density-independent pixels an adaptive banner is asked for in. */
    private static int widthFor(Activity activity) {
        View content = activity.findViewById(android.R.id.content);
        Rect safe = Abyss.safeArea();
        int across = content.getWidth() > 0 ? content.getWidth() : activity.getResources().getDisplayMetrics().widthPixels;
        float density = activity.getResources().getDisplayMetrics().density;
        return Math.max(1, (int) ((across - safe.left - safe.right) / density));
    }

    /** Keeps the banner inside the safe area, at its edge and centered across it. */
    private static void place() {
        Rect safe = Abyss.safeArea();
        FrameLayout.LayoutParams at = (FrameLayout.LayoutParams) banner.getLayoutParams();
        at.setMargins(safe.left, bannerTop ? safe.top : 0, safe.right, bannerTop ? 0 : safe.bottom);
        banner.setLayoutParams(at);
    }

    /**
     * Tells C# what the banner covers, in the view's logical pixels: physical ones over the display's
     * density, the window's scale factor the engine measures its safe area at (winit's Android scale
     * factor is the configuration's density over 160, as DisplayMetrics.density is).
     */
    private static void tell(Activity activity) {
        if (banner == null || !bannerLoaded) {
            return;
        }
        Rect safe = Abyss.safeArea();
        float density = activity.getResources().getDisplayMetrics().density;
        float reach = ((bannerTop ? safe.top : safe.bottom) + bannerSize.getHeightInPixels(activity)) / density;
        if (bannerTop) {
            bannerMoved(reach, 0, 0, 0);
        } else {
            bannerMoved(0, 0, reach, 0);
        }
    }

    /** Places the banner again as the safe area moves or the game's view is turned, once for the activity. */
    private static void watch(Activity activity) {
        if (watching) {
            return;
        }
        watching = true;
        Abyss.watchSafeArea(() -> moved(activity));
        View content = activity.findViewById(android.R.id.content);
        content.addOnLayoutChangeListener((view, left, top, right, bottom, wasLeft, wasTop, wasRight, wasBottom) -> {
            if (right - left != wasRight - wasLeft || bottom - top != wasBottom - wasTop) {
                // After this layout, which a change of the banner's own would be made during.
                content.post(() -> moved(activity));
            }
        });
    }

    /** The banner placed again where the safe area is now, and loaded again where its width changed. */
    private static void moved(Activity activity) {
        if (banner == null) {
            return;
        }
        if (widthFor(activity) != bannerWidth) {
            loadBanner(activity, banner, null);
        } else {
            place();
        }
        tell(activity);
    }

    private static void removeBanner() {
        if (banner == null) {
            return;
        }
        AdView view = banner;
        banner = null;
        bannerLoaded = false;
        if (view.getParent() instanceof ViewGroup parent) {
            parent.removeView(view);
        }
        view.destroy();
        bannerMoved(0, 0, 0, 0);
    }

    private static String answer(FormError error) {
        return error == null ? answer("", "") : answer(formError(error.getErrorCode()), error.getMessage());
    }

    private static String formError(int code) {
        return switch (code) {
            case FormError.ErrorCode.INTERNET_ERROR -> "INTERNET_ERROR";
            case FormError.ErrorCode.TIME_OUT -> "TIME_OUT";
            case FormError.ErrorCode.INVALID_OPERATION -> "INVALID_OPERATION";
            default -> "INTERNAL_ERROR";
        };
    }

    /** An answer with the player's consent as the platform has it now. */
    private static String answer(String error, String message) {
        ConsentInformation consent = UserMessagingPlatform.getConsentInformation(Abyss.activity());
        try {
            return new JSONObject()
                .put("error", error)
                .put("message", message == null ? "" : message)
                .put("canRequestAds", consent.canRequestAds())
                .put("privacyOptions", consent.getPrivacyOptionsRequirementStatus() == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED)
                .put("consent", consent.getConsentStatus())
                .toString();
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
    }

    private static String shown(String outcome, String error, String message) {
        try {
            return new JSONObject()
                .put("outcome", outcome)
                .put("error", error)
                .put("message", message == null ? "" : message)
                .toString();
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
    }
}
