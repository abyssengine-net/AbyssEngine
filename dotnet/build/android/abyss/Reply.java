package net.abyssengine;

/**
 * The answer a Java method owes a game's [JavaImport] method that returns a Task: given as the
 * method's last argument, and settled once, from any thread, with done or fail. The game's task
 * finishes at the start of its next frame, on its engine thread; a second answer is passed over.
 * Made by the engine alone.
 */
public final class Reply {
    private final long id;

    private Reply(long id) {
        this.id = id;
    }

    /** Settles a Task that gives nothing. */
    public native void done();

    /** Settles a Task of a bool. */
    public native void done(boolean value);

    /** Settles a Task of an int. */
    public native void done(int value);

    /** Settles a Task of a long. */
    public native void done(long value);

    /** Settles a Task of a float. */
    public native void done(float value);

    /** Settles a Task of a double. */
    public native void done(double value);

    /** Settles a Task of a string, or null. */
    public native void done(String value);

    /** Settles a Task of a byte array, or null. */
    public native void done(byte[] value);

    /** Fails the Task with a JavaException of this message. */
    public native void fail(String message);

    /** Fails the Task with a JavaException of what was thrown: its class and its message. */
    public void fail(Throwable thrown) {
        fail(String.valueOf(thrown));
    }
}
