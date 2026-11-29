package net.abyssengine;

import android.content.pm.ActivityInfo;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Bundle;
import android.view.Display;
import android.view.View;
import android.view.WindowManager;
import androidx.core.graphics.Insets;
import androidx.core.view.ViewCompat;
import androidx.core.view.WindowCompat;
import androidx.core.view.WindowInsetsCompat;
import androidx.core.view.WindowInsetsControllerCompat;
import com.google.androidgamesdk.GameActivity;
import java.text.DecimalFormatSymbols;

/**
 * A built game's activity: Google's GameActivity, which loads libmain.so and calls its android_main,
 * the game drawn full screen, under hidden system bars, where its Player says so; the display's
 * refresh rates, which the engine reads and asks for through JNI; the safe area, which it tells
 * the engine as it changes (abyss-core's src/display/android.rs); the on-screen keyboard, how far
 * up it reaches and its action key (src/ui/keyboard/android.rs); and how the phone writes numbers
 * (src/localization/system.rs). Written by a build from dotnet/build/android.
 */
public class AbyssActivity extends GameActivity {
    private boolean fullscreen = true;

    /**
     * How far in from each edge of the game's view what covers it reaches, in the view's pixels:
     * kept by the engine for its next frame. Called on the UI thread.
     */
    private static native void abyssSafeArea(int top, int right, int bottom, int left);

    /**
     * How far up from the bottom of the game's view the on-screen keyboard reaches, in the view's
     * pixels; 0 as it closes. Called on the UI thread.
     */
    private static native void abyssKeyboard(int covered);

    /** The on-screen keyboard's action key, Done, pressed. Called on the UI thread. */
    private static native void abyssEditorAction(int action);

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        fullscreen = said("net.abyssengine.fullscreen", true);
        super.onCreate(savedInstanceState);
        showBars();
        watchSafeArea();
    }

    /**
     * Tells the engine the safe area whenever the window's insets or the game's view change: turned,
     * the bars shown or hidden. Its listener on the decor view hands the insets on as the decor
     * would, so the views under it are laid out as before.
     */
    private void watchSafeArea() {
        View content = findViewById(android.R.id.content);
        ViewCompat.setOnApplyWindowInsetsListener(getWindow().getDecorView(), (decor, insets) -> {
            WindowInsetsCompat applied = ViewCompat.onApplyWindowInsets(decor, insets);
            tellSafeArea(content, insets);
            tellKeyboard(content, insets);
            return applied;
        });
        content.addOnLayoutChangeListener((view, left, top, right, bottom, wasLeft, wasTop, wasRight, wasBottom) -> {
            WindowInsetsCompat insets = ViewCompat.getRootWindowInsets(view);
            if (insets != null) {
                tellSafeArea(view, insets);
                tellKeyboard(view, insets);
            }
        });
    }

    /**
     * The part of the window's insets over the game's view: the camera's cutout, and where the bars
     * are shown, the bars. Full screen, the bars are hidden and a swipe shows them over the game a
     * while, which moves nothing, so they are left out there.
     */
    private void tellSafeArea(View content, WindowInsetsCompat insets) {
        int types = fullscreen
                ? WindowInsetsCompat.Type.displayCutout()
                : WindowInsetsCompat.Type.displayCutout() | WindowInsetsCompat.Type.systemBars();
        Insets covered = insets.getInsets(types);
        View window = getWindow().getDecorView();
        int[] at = new int[2];
        content.getLocationInWindow(at);
        int top = Math.max(0, covered.top - at[1]);
        int left = Math.max(0, covered.left - at[0]);
        int bottom = Math.max(0, covered.bottom - (window.getHeight() - at[1] - content.getHeight()));
        int right = Math.max(0, covered.right - (window.getWidth() - at[0] - content.getWidth()));
        abyssSafeArea(top, right, bottom, left);
    }

    /**
     * How far up from the bottom of the game's view the on-screen keyboard reaches: the window's
     * inset for it, less what of the window is below the view.
     */
    private void tellKeyboard(View content, WindowInsetsCompat insets) {
        Insets keyboard = insets.getInsets(WindowInsetsCompat.Type.ime());
        View window = getWindow().getDecorView();
        int[] at = new int[2];
        content.getLocationInWindow(at);
        abyssKeyboard(Math.max(0, keyboard.bottom - (window.getHeight() - at[1] - content.getHeight())));
    }

    /** Hands the keyboard's action key to the engine as well as to GameActivity. */
    @Override
    public void onEditorAction(int action) {
        super.onEditorAction(action);
        abyssEditorAction(action);
    }

    /**
     * How the phone writes numbers, for its locale as it formats them: its decimal separator, then
     * its zero digit.
     */
    public String abyssNumberFormat() {
        DecimalFormatSymbols symbols = DecimalFormatSymbols.getInstance();
        return new String(new char[] {symbols.getDecimalSeparator(), symbols.getZeroDigit()});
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
