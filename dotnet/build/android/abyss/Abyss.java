package net.abyssengine;

import android.app.Activity;

/**
 * What the engine gives a package's Java code: the game's activity. In a module of its own, the
 * engine's, which the app and every package's module depend on, so a package's Java can use it
 * though the activity itself, net.abyssengine.AbyssActivity, is the app's.
 */
public final class Abyss {
    private static volatile Activity activity;

    private Abyss() {
    }

    /**
     * The game's activity, once it is created: what a package's Java starts a store's purchase flow
     * from, asks for a permission with, or reads the app's context of. Null before.
     */
    public static Activity activity() {
        return activity;
    }

    /** Says the game's activity, as AbyssActivity is created. Called by the engine alone. */
    public static void attach(Activity created) {
        activity = created;
    }
}
