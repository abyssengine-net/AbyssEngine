package net.abyssengine;

import android.app.Activity;
import android.graphics.Rect;
import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;

/**
 * What the engine gives a package's Java code: the game's activity, and the part of the game's view
 * the device leaves it. In a module of its own, the engine's, which the app and every package's
 * module depend on, so a package's Java can use it though the activity itself,
 * net.abyssengine.AbyssActivity, is the app's.
 */
public final class Abyss {
    private static volatile Activity activity;

    /** Only on the UI thread, as the activity measures it and a package's view is placed by it. */
    private static final Rect safeArea = new Rect();

    private static final List<Runnable> safeAreaWatchers = new CopyOnWriteArrayList<>();

    private Abyss() {
    }

    /**
     * The game's activity, once it is created: what a package's Java starts a store's purchase flow
     * from, asks for a permission with, or reads the app's context of. Null before.
     */
    public static Activity activity() {
        return activity;
    }

    /**
     * How far in from each edge of the game's view the part the device leaves the game starts, in
     * the view's pixels, each side by its own field: the camera's cutout, and the system bars where
     * they are shown. The engine's safe area before the game's own views grow it, so a view a
     * package puts over the game, such as a banner, keeps inside it. Empty before the activity
     * measures it. A copy; read on the UI thread.
     */
    public static Rect safeArea() {
        return new Rect(safeArea);
    }

    /**
     * Calls changed on the UI thread each time safeArea() changes: the phone turned, the bars shown
     * or hidden. A change of the view's size alone, with the safe area as it was, is the view's
     * own layout's to hear.
     */
    public static void watchSafeArea(Runnable changed) {
        safeAreaWatchers.add(changed);
    }

    /** Says the game's activity, as AbyssActivity is created. Called by the engine alone. */
    public static void attach(Activity created) {
        activity = created;
    }

    /** Says the safe area the activity measured, on the UI thread. Called by the engine alone. */
    public static void measuredSafeArea(int top, int right, int bottom, int left) {
        if (safeArea.top == top && safeArea.right == right && safeArea.bottom == bottom && safeArea.left == left) {
            return;
        }

        safeArea.set(left, top, right, bottom);
        for (Runnable watcher : safeAreaWatchers) {
            watcher.run();
        }
    }
}
