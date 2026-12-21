package net.abyssengine;

import android.content.pm.ActivityInfo;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Bundle;
import android.view.Display;
import android.view.View;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import androidx.core.graphics.Insets;
import androidx.core.view.ViewCompat;
import androidx.core.view.WindowCompat;
import androidx.core.view.WindowInsetsAnimationCompat;
import androidx.core.view.WindowInsetsCompat;
import androidx.core.view.WindowInsetsControllerCompat;
import com.google.androidgamesdk.GameActivity;
import com.google.androidgamesdk.gametextinput.GameTextInput;
import com.google.androidgamesdk.gametextinput.InputConnection;
import java.lang.reflect.Field;
import java.text.DecimalFormatSymbols;
import java.util.List;

/**
 * A built game's activity: Google's GameActivity, which loads libmain.so and calls its android_main,
 * the game drawn full screen, under hidden system bars, where its Player says so; the display's
 * refresh rates, which the engine reads and asks for through JNI; the safe area, which it tells
 * the engine as it changes (abyss-core's src/display/android.rs); the on-screen keyboard, how far
 * up it reaches, its action key and the field it is for while hidden (src/ui/keyboard/android.rs);
 * how the phone writes numbers (src/localization/system.rs); and the keystore's key that wraps the
 * key of the player's protected preferences (src/preferences/vault.rs). Written by a build from
 * dotnet/build/android.
 */
public class AbyssActivity extends GameActivity {
    private boolean fullscreen = true;

    /** Whether one of the game's text or number fields has focus, as the engine tells it. */
    private volatile boolean fieldFocused;

    /**
     * How many of the keyboard's own animations are running. While one is, the keyboard's height is
     * told from each of its frames, and not from the window's insets, which are already its end.
     */
    private int keyboardMoving;

    /** Where the running animation slides the keyboard to: its height at the animation's end. */
    private int keyboardTo;

    /** The game's view, which takes the keyboard's typing; none before GameActivity makes it. */
    private FieldSurfaceView surface;

    /**
     * How far in from each edge of the game's view what covers it reaches, in the view's pixels:
     * kept by the engine for its next frame. Called on the UI thread.
     */
    private static native void abyssSafeArea(int top, int right, int bottom, int left);

    /**
     * How far up from the bottom of the game's view the on-screen keyboard reaches, in the view's
     * pixels, 0 as it closes; where it slides to; and how far along its slide it is, along its own
     * curve, 1 while it is still. Called on the UI thread.
     */
    private static native void abyssKeyboard(int covered, int to, float progress);

    /** The on-screen keyboard's action key, Done, pressed. Called on the UI thread. */
    private static native void abyssEditorAction(int action);

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        fullscreen = said("net.abyssengine.fullscreen", true);
        // Before GameActivity starts the game's code, which a package's Java may ask for it from.
        Abyss.attach(this);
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
            if (keyboardMoving == 0) {
                tellKeyboard(content, insets);
            }
            return applied;
        });
        content.addOnLayoutChangeListener((view, left, top, right, bottom, wasLeft, wasTop, wasRight, wasBottom) -> {
            WindowInsetsCompat insets = ViewCompat.getRootWindowInsets(view);
            if (insets != null) {
                tellSafeArea(view, insets);
                if (keyboardMoving == 0) {
                    tellKeyboard(view, insets);
                }
            }
        });
        watchKeyboard(content);
    }

    /**
     * Tells the engine the keyboard's height at each frame of the keyboard's own animation, as it
     * slides in or out, so the game's documents move up with it at the phone's own speed. The
     * window's insets come with the animation's end as it starts (WindowInsetsAnimationCompat), so
     * they are not told meanwhile; its end is told once it ends. Other views' own callbacks still
     * hear the animation.
     */
    private void watchKeyboard(View content) {
        int mode = WindowInsetsAnimationCompat.Callback.DISPATCH_MODE_CONTINUE_ON_SUBTREE;
        ViewCompat.setWindowInsetsAnimationCallback(getWindow().getDecorView(), new WindowInsetsAnimationCompat.Callback(mode) {
            @Override
            public void onPrepare(WindowInsetsAnimationCompat animation) {
                if (isKeyboard(animation)) {
                    keyboardMoving++;
                }
            }

            @Override
            public WindowInsetsAnimationCompat.BoundsCompat onStart(WindowInsetsAnimationCompat animation, WindowInsetsAnimationCompat.BoundsCompat bounds) {
                // The window's insets are the animation's end by now.
                WindowInsetsCompat end = ViewCompat.getRootWindowInsets(content);
                if (isKeyboard(animation) && end != null) {
                    keyboardTo = coveredBy(content, end);
                }
                return bounds;
            }

            @Override
            public WindowInsetsCompat onProgress(WindowInsetsCompat insets, List<WindowInsetsAnimationCompat> running) {
                for (WindowInsetsAnimationCompat animation : running) {
                    if (isKeyboard(animation)) {
                        abyssKeyboard(coveredBy(content, insets), keyboardTo, animation.getInterpolatedFraction());
                        break;
                    }
                }
                return insets;
            }

            @Override
            public void onEnd(WindowInsetsAnimationCompat animation) {
                if (!isKeyboard(animation)) {
                    return;
                }
                keyboardMoving = Math.max(0, keyboardMoving - 1);
                WindowInsetsCompat insets = ViewCompat.getRootWindowInsets(content);
                if (insets != null) {
                    tellKeyboard(content, insets);
                }
            }
        });
    }

    private static boolean isKeyboard(WindowInsetsAnimationCompat animation) {
        return (animation.getTypeMask() & WindowInsetsCompat.Type.ime()) != 0;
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
        Abyss.measuredSafeArea(top, right, bottom, left);
    }

    /** Tells the engine how far up the keyboard reaches, as it stands still there. */
    private void tellKeyboard(View content, WindowInsetsCompat insets) {
        int covered = coveredBy(content, insets);
        abyssKeyboard(covered, covered, 1f);
    }

    /**
     * How far up from the bottom of the game's view the on-screen keyboard reaches: the window's
     * inset for it, less what of the window is below the view.
     */
    private int coveredBy(View content, WindowInsetsCompat insets) {
        Insets keyboard = insets.getInsets(WindowInsetsCompat.Type.ime());
        View window = getWindow().getDecorView();
        int[] at = new int[2];
        content.getLocationInWindow(at);
        return Math.max(0, keyboard.bottom - (window.getHeight() - at[1] - content.getHeight()));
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

    /**
     * Called by the engine as focus comes to a text or number field, or leaves the last one. As it
     * comes, the input restarts with the field's kind, which the engine has just told GameActivity:
     * on the engine's thread, as GameActivity asks for the keyboard there next, so the keyboard
     * opens as the field's and not as the letters of no field first. As it leaves, kept on the UI
     * thread after what it was already asked to do there, so a keyboard hidden as focus leaves is
     * still told of the field it hides for, and does not change as it closes.
     */
    public void abyssFieldFocused(final boolean focused) {
        if (!focused) {
            runOnUiThread(() -> fieldFocused = false);
            return;
        }
        fieldFocused = true;
        InputMethodManager input = getSystemService(InputMethodManager.class);
        if (surface == null || input == null) {
            return;
        }
        try {
            input.restartInput(surface);
        } catch (RuntimeException otherThread) {
            // A system that takes the input method's calls on the UI thread alone: there, then, so
            // the keyboard may open as no field's for a moment, as GameActivity's would.
            runOnUiThread(() -> input.restartInput(surface));
        }
    }

    @Override
    protected InputEnabledSurfaceView createSurfaceView() {
        surface = new FieldSurfaceView(this);
        return surface;
    }

    /**
     * GameActivity's view, which goes on describing the focused field to the input method while the
     * keyboard is hidden. GameActivity's gives no input connection then, and restarts the input as
     * it hides the keyboard but not as it shows it (games-activity 4.4.0,
     * GameActivity.InputEnabledSurfaceView.onCreateInputConnection and
     * InputConnection.setSoftKeyboardActive). So the input method was told of no field as the
     * keyboard hid: Samsung's turned into its letters as it closed, then opened as them before the
     * field's kind came, which moved the game's documents twice. Only while a field has focus: a
     * connection kept at other times would take a hardware keyboard's keys from the game.
     */
    private static final class FieldSurfaceView extends GameActivity.InputEnabledSurfaceView {
        private final AbyssActivity activity;

        FieldSurfaceView(AbyssActivity activity) {
            activity.super(activity);
            this.activity = activity;
        }

        @Override
        public InputConnection onCreateInputConnection(EditorInfo outAttrs) {
            InputConnection connection = super.onCreateInputConnection(outAttrs);
            if (connection != null || !activity.fieldFocused) {
                return connection;
            }
            InputConnection kept = kept();
            if (kept != null) {
                GameTextInput.copyEditorInfo(kept.getEditorInfo(), outAttrs);
            }
            return kept;
        }

        /**
         * GameActivity's input connection, which it keeps to itself; none where a later
         * games-activity keeps it otherwise, which leaves GameActivity's own behavior.
         */
        private InputConnection kept() {
            try {
                Field field = GameActivity.InputEnabledSurfaceView.class.getDeclaredField("mInputConnection");
                field.setAccessible(true);
                return (InputConnection) field.get(this);
            } catch (ReflectiveOperationException | ClassCastException | SecurityException missing) {
                return null;
            }
        }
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

    /** The alias of the keystore's key that wraps the key of the player's protected preferences. */
    private static final String PROTECTED_KEY = "abyss-protected-preferences";

    /**
     * The key of the player's protected preferences wrapped by an AES key of Android's keystore,
     * made the first time, which never leaves it: the nonce's length, the nonce, and the key
     * encrypted with AES-GCM. What abyssUnwrapKey reads back (abyss-core's
     * src/preferences/vault.rs).
     */
    public byte[] abyssWrapKey(byte[] key) throws java.security.GeneralSecurityException, java.io.IOException {
        javax.crypto.Cipher cipher = javax.crypto.Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(javax.crypto.Cipher.ENCRYPT_MODE, keystoreKey(true));
        byte[] nonce = cipher.getIV();
        byte[] sealed = cipher.doFinal(key);
        byte[] wrapped = new byte[1 + nonce.length + sealed.length];
        wrapped[0] = (byte) nonce.length;
        System.arraycopy(nonce, 0, wrapped, 1, nonce.length);
        System.arraycopy(sealed, 0, wrapped, 1 + nonce.length, sealed.length);
        return wrapped;
    }

    /**
     * The key abyssWrapKey wrapped; null where the keystore has no key to unwrap it with, as after
     * the app's data was restored on another phone.
     */
    public byte[] abyssUnwrapKey(byte[] wrapped) throws java.security.GeneralSecurityException, java.io.IOException {
        javax.crypto.SecretKey key = keystoreKey(false);
        if (key == null || wrapped.length < 1) {
            return null;
        }
        int nonce = wrapped[0];
        javax.crypto.Cipher cipher = javax.crypto.Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(javax.crypto.Cipher.DECRYPT_MODE, key, new javax.crypto.spec.GCMParameterSpec(128, wrapped, 1, nonce));
        return cipher.doFinal(wrapped, 1 + nonce, wrapped.length - 1 - nonce);
    }

    /** The keystore's key that wraps the protected preferences' key; made where there is none and make says so, else null. */
    private static javax.crypto.SecretKey keystoreKey(boolean make) throws java.security.GeneralSecurityException, java.io.IOException {
        java.security.KeyStore store = java.security.KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        java.security.Key kept = store.getKey(PROTECTED_KEY, null);
        if (kept instanceof javax.crypto.SecretKey) {
            return (javax.crypto.SecretKey) kept;
        }
        if (!make) {
            return null;
        }
        javax.crypto.KeyGenerator generator = javax.crypto.KeyGenerator.getInstance(
            android.security.keystore.KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new android.security.keystore.KeyGenParameterSpec.Builder(
                PROTECTED_KEY,
                android.security.keystore.KeyProperties.PURPOSE_ENCRYPT | android.security.keystore.KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(android.security.keystore.KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(android.security.keystore.KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256)
            .build());
        return generator.generateKey();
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
