package abyss.googleplaygames;

import com.google.android.gms.games.AchievementsClient;
import com.google.android.gms.games.AnnotatedData;
import com.google.android.gms.games.PlayGames;
import com.google.android.gms.games.achievement.Achievement;
import com.google.android.gms.games.achievement.AchievementBuffer;
import net.abyssengine.Abyss;
import net.abyssengine.Reply;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Play Games Services for the package's C# (scripts/PlayGamesServices.cs): whether the player is
 * signed in, their achievements of the game, and an achievement unlocked or its steps set. Play
 * Games signs the player in itself as the game starts.
 */
public final class PlayGamesServices {
    private PlayGamesServices() {}

    /** Whether the player is signed in to Play Games; answered once a sign-in under way as the game starts has ended. */
    public static void signedIn(Reply reply) {
        PlayGames.getGamesSignInClient(Abyss.activity()).isAuthenticated().addOnCompleteListener(task ->
            reply.done(task.isSuccessful() && task.getResult().isAuthenticated()));
    }

    /**
     * The player's achievements of the game, as a JSON array of the records of PlayGamesData.cs:
     * each by its ID, whether it is unlocked, whether it is incremental, and its steps.
     */
    public static void achievements(Reply reply) {
        achievementsClient().load(false).addOnCompleteListener(task -> {
            if (!task.isSuccessful()) {
                reply.fail(String.valueOf(task.getException()));
                return;
            }
            AnnotatedData<AchievementBuffer> data = task.getResult();
            AchievementBuffer buffer = data == null ? null : data.get();
            JSONArray found = new JSONArray();
            try {
                if (buffer != null) {
                    for (Achievement achievement : buffer) {
                        boolean incremental = achievement.getType() == Achievement.TYPE_INCREMENTAL;
                        found.put(new JSONObject()
                            .put("id", achievement.getAchievementId())
                            .put("unlocked", achievement.getState() == Achievement.STATE_UNLOCKED)
                            .put("incremental", incremental)
                            .put("totalSteps", incremental ? achievement.getTotalSteps() : 0)
                            .put("currentSteps", incremental ? achievement.getCurrentSteps() : 0));
                    }
                }
                reply.done(found.toString());
            } catch (JSONException e) {
                reply.fail(e);
            } finally {
                // A buffer holds what Play Games loaded until it is let go (AchievementsClient.load).
                if (buffer != null) {
                    buffer.release();
                }
            }
        });
    }

    /** Unlocks a standard achievement, sent as Play Games syncs, which shows its popup. */
    public static void unlock(String id) {
        achievementsClient().unlock(id);
    }

    /** Sets an incremental achievement's steps, if fewer were set; its last unlocks it. */
    public static void setSteps(String id, int steps) {
        achievementsClient().setSteps(id, steps);
    }

    private static AchievementsClient achievementsClient() {
        return PlayGames.getAchievementsClient(Abyss.activity());
    }
}
