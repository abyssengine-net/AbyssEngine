package abyss.analytics.gameanalytics;

import android.os.Build;

/** Android's own names of the device and its version, which GameAnalytics' events say they were sent from. */
public final class GameAnalyticsAndroid {
    private GameAnalyticsAndroid() {
    }

    /** The device's model, as its maker names it: Pixel 8. */
    public static String model() {
        return Build.MODEL;
    }

    /** Who made the device: Google. */
    public static String manufacturer() {
        return Build.MANUFACTURER;
    }

    /** The version of Android it runs, as its settings show it: 14. */
    public static String release() {
        return Build.VERSION.RELEASE;
    }
}
