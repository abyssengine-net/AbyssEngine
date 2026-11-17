package net.abyssengine;

import android.content.pm.ActivityInfo;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Bundle;
import android.view.Display;
import android.view.WindowManager;
import androidx.core.view.WindowCompat;
import androidx.core.view.WindowInsetsCompat;
import androidx.core.view.WindowInsetsControllerCompat;
import com.google.androidgamesdk.GameActivity;

/**
 * A built game's activity: Google's GameActivity, which loads libmain.so and calls its android_main,
 * the game drawn full screen, under hidden system bars, where its Player says so; and the display's
 * refresh rates, which the engine reads and asks for through JNI (abyss-core's
 * src/display/android.rs). Written by a build from dotnet/build/android.
 */
public class AbyssActivity extends GameActivity {
    private boolean fullscreen = true;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        fullscreen = said("net.abyssengine.fullscreen", true);
        super.onCreate(savedInstanceState);
        showBars();
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            showBars();
        }
    }

    /** The system bars hidden, a swipe from an edge showing them a while, or shown. */
    private void showBars() {
        WindowInsetsControllerCompat controller =
                WindowCompat.getInsetsController(getWindow(), getWindow().getDecorView());
        if (fullscreen) {
            WindowCompat.setDecorFitsSystemWindows(getWindow(), false);
            controller.hide(WindowInsetsCompat.Type.systemBars());
            controller.setSystemBarsBehavior(
                    WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
        } else {
            controller.show(WindowInsetsCompat.Type.systemBars());
        }
    }

    /**
     * The refresh rates the display can show the game at, in hertz, in no order and maybe twice: the
     * rates of its modes at the resolution it shows, their alternatives, and from Android 15 the
     * rates it says it supports. A display can list an app one mode for each resolution and the
     * other rates only as that mode's alternatives: an SM-S166V on Android 16 lists one mode of 90,
     * with 60 its alternative, which neither the mode it says it shows nor its supported refresh
     * rates name.
     */
    public float[] abyssRefreshRates() {
        Display display = display();
        Display.Mode now = display.getMode();
        java.util.ArrayList<Float> rates = new java.util.ArrayList<>();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.VANILLA_ICE_CREAM) {
            for (float rate : display.getSupportedRefreshRates()) {
                rates.add(rate);
            }
        }
        for (Display.Mode mode : display.getSupportedModes()) {
            if (sameSize(mode, now)) {
                rates.add(mode.getRefreshRate());
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    for (float alternative : mode.getAlternativeRefreshRates()) {
                        rates.add(alternative);
                    }
                }
            }
        }
        float[] all = new float[rates.size()];
        for (int at = 0; at < all.length; at++) {
            all[at] = rates.get(at);
        }
        return all;
    }

    /** The refresh rate the display shows now, in hertz. */
    public float abyssRefreshRate() {
        return display().getRefreshRate();
    }

    /**
     * Asks for the display to refresh at a rate while the game is shown, or leaves it to the phone
     * for 0: the window's preferred refresh rate, which reaches a rate the display lists an app only
     * as an alternative, and the mode at the resolution it shows nearest the rate, within half a
     * hertz, where it lists one. Applied on the UI thread, as a window's attributes are.
     */
    public void abyssPreferRefreshRate(final float rate) {
        runOnUiThread(() -> {
            Display display = display();
            Display.Mode now = display.getMode();
            int id = 0;
            float off = 0.5f;
            for (Display.Mode mode : display.getSupportedModes()) {
                float by = Math.abs(mode.getRefreshRate() - rate);
                if (rate > 0 && sameSize(mode, now) && by < off) {
                    id = mode.getModeId();
                    off = by;
                }
            }
            float preferred = Math.max(rate, 0);
            WindowManager.LayoutParams attributes = getWindow().getAttributes();
            if (attributes.preferredDisplayModeId != id
                    || attributes.preferredRefreshRate != preferred) {
                attributes.preferredDisplayModeId = id;
                attributes.preferredRefreshRate = preferred;
                getWindow().setAttributes(attributes);
            }
        });
    }

    /** The display the game is shown on. */
    private Display display() {
        return Build.VERSION.SDK_INT >= Build.VERSION_CODES.R
                ? getDisplay()
                : getWindowManager().getDefaultDisplay();
    }

    private static boolean sameSize(Display.Mode mode, Display.Mode other) {
        return mode.getPhysicalWidth() == other.getPhysicalWidth()
                && mode.getPhysicalHeight() == other.getPhysicalHeight();
    }

    /** What the manifest says of this activity under a name, or what it is where it says nothing. */
    private boolean said(String name, boolean otherwise) {
        try {
            ActivityInfo info = getPackageManager()
                    .getActivityInfo(getComponentName(), PackageManager.GET_META_DATA);
            return info.metaData == null ? otherwise : info.metaData.getBoolean(name, otherwise);
        } catch (PackageManager.NameNotFoundException missing) {
            return otherwise;
        }
    }
}
