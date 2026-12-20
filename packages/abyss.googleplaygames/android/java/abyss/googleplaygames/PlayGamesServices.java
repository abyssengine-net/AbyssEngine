package abyss.googleplaygames;

import android.app.Activity;
import android.app.PendingIntent;
import android.content.Intent;
import androidx.activity.ComponentActivity;
import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.IntentSenderRequest;
import androidx.activity.result.contract.ActivityResultContracts;
import com.google.android.gms.common.api.ApiException;
import com.google.android.gms.common.api.CommonStatusCodes;
import com.google.android.gms.games.AchievementsClient;
import com.google.android.gms.games.AnnotatedData;
import com.google.android.gms.games.FriendsResolutionRequiredException;
import com.google.android.gms.games.LeaderboardsClient;
import com.google.android.gms.games.PageDirection;
import com.google.android.gms.games.PlayGames;
import com.google.android.gms.games.achievement.Achievement;
import com.google.android.gms.games.achievement.AchievementBuffer;
import com.google.android.gms.games.leaderboard.Leaderboard;
import com.google.android.gms.games.leaderboard.LeaderboardScore;
import com.google.android.gms.games.leaderboard.LeaderboardScoreBuffer;
import com.google.android.gms.games.leaderboard.LeaderboardVariant;
import com.google.android.gms.tasks.Task;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicReference;
import net.abyssengine.Abyss;
import net.abyssengine.Reply;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Play Games Services for the package's C# (scripts/PlayGamesServices.cs): whether the player is
 * signed in, their achievements of the game, an achievement unlocked or its steps set, a score
 * submitted, a leaderboard's scores loaded, and Play Games' own leaderboard screen opened. Play
 * Games signs the player in itself as the game starts.
 */
public final class PlayGamesServices {
    // The most scores Play Games loads at once (LeaderboardsClient.loadTopScores).
    private static final int PAGE = 25;

    // What Play Games' leaderboard screen is started for, though the package reads no result: it is
    // started for one so Play Games knows which app asked (LeaderboardsClient.getLeaderboardIntent).
    private static final int SHOW_REQUEST = 0x4C42;

    // Makes each ask for the friends list a key of its own in the activity's result registry.
    private static final AtomicInteger ASKED = new AtomicInteger();

    private PlayGamesServices() {}

    /** Whether the player is signed in to Play Games; answered once a sign-in under way as the game starts has ended. */
    public static void signedIn(Reply reply) {
        PlayGames.getGamesSignInClient(Abyss.activity()).isAuthenticated().addOnCompleteListener(task ->
            reply.done(task.isSuccessful() && task.getResult().isAuthenticated()));
    }

    /**
     * Shows Play Games' sign-in over the game, from the UI thread, as it starts an activity of its own; answers
     * whether the player is signed in once it closes. Play Games asks the player again only through this, after
     * they declined the sign-in as the game started (GamesSignInClient.signIn).
     */
    public static void signIn(Reply reply) {
        Abyss.activity().runOnUiThread(() ->
            PlayGames.getGamesSignInClient(Abyss.activity()).signIn().addOnCompleteListener(task ->
                reply.done(task.isSuccessful() && task.getResult().isAuthenticated())));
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

    /** Submits a score to a leaderboard, sent as Play Games syncs; Play Games keeps it where it beats the player's best. */
    public static void submitScore(String id, long score) {
        leaderboardsClient().submitScore(id, score);
    }

    /**
     * Scores of a leaderboard, as JSON, the record PlayScores of scripts/GooglePlayGames.cs: those of a time
     * span (LeaderboardVariant.TIME_SPAN_DAILY, _WEEKLY or _ALL_TIME), the friends' or everyone's, from the
     * top, or as many on each side of the player as asked for, with the player's own and how many there
     * are. Where Play Games needs the player to share their friends list first, it asks them, and loads
     * again once they have.
     */
    public static void scores(String id, int span, boolean friends, boolean around, int count, Reply reply) {
        int collection = friends ? LeaderboardVariant.COLLECTION_FRIENDS : LeaderboardVariant.COLLECTION_PUBLIC;
        new Loading(id, span, collection, around, count, reply).start(true);
    }

    /** Opens Play Games' own screen of a leaderboard, its time span's scores first, or of every leaderboard where the ID is empty. */
    public static void show(String id, int span, Reply reply) {
        Task<Intent> made = id.isEmpty()
            ? leaderboardsClient().getAllLeaderboardsIntent()
            : leaderboardsClient().getLeaderboardIntent(id, span);
        made.addOnCompleteListener(task -> {
            if (!task.isSuccessful()) {
                reply.fail(String.valueOf(task.getException()));
                return;
            }
            Abyss.activity().startActivityForResult(task.getResult(), SHOW_REQUEST);
            reply.done();
        });
    }

    private static AchievementsClient achievementsClient() {
        return PlayGames.getAchievementsClient(Abyss.activity());
    }

    private static LeaderboardsClient leaderboardsClient() {
        return PlayGames.getLeaderboardsClient(Abyss.activity());
    }

    /**
     * One load of a leaderboard's scores: page after page of them, as Play Games gives 25 at most at a time,
     * then the player's own, then the answer. Its steps run on whatever thread Play Games answers on, one
     * after another.
     */
    private static final class Loading {
        private final String id;
        private final int span;
        private final int collection;
        private final boolean around;
        private final int count;
        private final Reply reply;

        // Each player's score, by their ID, as pages overlap.
        private final Map<String, JSONObject> rows = new LinkedHashMap<>();
        private String me = "";
        private String myRank = "";
        private long total = LeaderboardVariant.NUM_SCORES_UNKNOWN;
        private boolean largerIsBetter = true;

        // Paging back from the player, before paging on; the scores Play Games gave last, for the next page.
        private boolean back;
        private LeaderboardsClient.LeaderboardScores last;

        Loading(String id, int span, int collection, boolean around, int count, Reply reply) {
            this.id = id;
            this.span = span;
            this.collection = collection;
            this.around = around;
            this.count = count;
            this.reply = reply;
        }

        /** Loads the first page: from the top, or around the player. Where it may, it asks for the friends list Play Games needs. */
        void start(boolean mayAsk) {
            rows.clear();
            PlayGames.getPlayersClient(Abyss.activity()).getCurrentPlayerId().addOnCompleteListener(player -> {
                if (!player.isSuccessful()) {
                    failed(player.getException(), false);
                    return;
                }
                me = player.getResult();
                back = around;
                int first = Math.min(PAGE, count);
                Task<AnnotatedData<LeaderboardsClient.LeaderboardScores>> loading = around
                    ? leaderboardsClient().loadPlayerCenteredScores(id, span, collection, first)
                    : leaderboardsClient().loadTopScores(id, span, collection, first);
                loading.addOnCompleteListener(task -> {
                    if (!task.isSuccessful()) {
                        failed(task.getException(), mayAsk);
                        return;
                    }
                    paged(task.getResult() == null ? null : task.getResult().get());
                });
            });
        }

        /** Takes a page, and loads the next while more are wanted and Play Games has them. */
        private void paged(LeaderboardsClient.LeaderboardScores scores) {
            int before = rows.size();
            if (scores != null) {
                try {
                    read(scores);
                } catch (JSONException e) {
                    scores.release();
                    release();
                    reply.fail(e);
                    return;
                }
            }

            boolean more = scores != null && rows.size() > before;
            if (last != null && last != scores) {
                last.release();
            }
            last = scores;

            // Around the player: back up the leaderboard first, then on down it, as many on each side as asked for.
            if (back && (!more || above() >= count || !rows.containsKey(me))) {
                back = false;
                more = scores != null;
            }

            int wanted = around ? (back ? count - above() : count - below()) : count - rows.size();
            if (!more || wanted <= 0 || last == null) {
                own();
                return;
            }

            leaderboardsClient().loadMoreScores(last.getScores(), Math.min(PAGE, wanted), back ? PageDirection.PREV : PageDirection.NEXT)
                .addOnCompleteListener(task -> {
                    if (!task.isSuccessful()) {
                        failed(task.getException(), false);
                        return;
                    }
                    paged(task.getResult() == null ? null : task.getResult().get());
                });
        }

        /** Loads the player's own score, which may be on no page, then answers. */
        private void own() {
            release();
            leaderboardsClient().loadCurrentPlayerLeaderboardScore(id, span, collection).addOnCompleteListener(task -> {
                JSONObject player = null;
                try {
                    if (rows.containsKey(me)) {
                        player = rows.get(me);
                    } else if (task.isSuccessful() && task.getResult() != null && task.getResult().get() != null) {
                        player = row(task.getResult().get());
                    }
                    JSONArray entries = new JSONArray();
                    for (JSONObject row : rows.values()) {
                        entries.put(row);
                    }
                    reply.done(answer("", "")
                        .put("entries", entries)
                        .put("player", player == null ? JSONObject.NULL : player)
                        .put("total", total)
                        .put("largerIsBetter", largerIsBetter)
                        .toString());
                } catch (JSONException e) {
                    reply.fail(e);
                }
            });
        }

        /** Reads a page's scores, the leaderboard's order, and how many scores its variant has. */
        private void read(LeaderboardsClient.LeaderboardScores scores) throws JSONException {
            Leaderboard leaderboard = scores.getLeaderboard();
            if (leaderboard != null) {
                largerIsBetter = leaderboard.getScoreOrder() == Leaderboard.SCORE_ORDER_LARGER_IS_BETTER;
                for (LeaderboardVariant variant : leaderboard.getVariants()) {
                    if (variant.getTimeSpan() == span && variant.getCollection() == collection) {
                        total = variant.getNumScores();
                    }
                }
            }

            // A buffer's scores are good only until it is let go, so each is read at once (LeaderboardScoreBuffer).
            LeaderboardScoreBuffer buffer = scores.getScores();
            if (buffer == null) {
                return;
            }
            for (LeaderboardScore score : buffer) {
                String holder = score.getScoreHolder() == null ? "" : score.getScoreHolder().getPlayerId();
                rows.put(holder.isEmpty() ? "rank " + score.getRank() : holder, row(score));
            }
        }

        private JSONObject row(LeaderboardScore score) throws JSONException {
            String holder = score.getScoreHolder() == null ? "" : score.getScoreHolder().getPlayerId();
            return new JSONObject()
                .put("rank", score.getRank())
                .put("name", String.valueOf(score.getScoreHolderDisplayName()))
                .put("score", score.getRawScore())
                .put("isPlayer", !me.isEmpty() && me.equals(holder));
        }

        /** How many scores rank above the player's, of those loaded. */
        private int above() {
            JSONObject mine = rows.get(me);
            long rank = mine == null ? 0 : mine.optLong("rank");
            int found = 0;
            for (JSONObject row : rows.values()) {
                if (row.optLong("rank") < rank) {
                    found++;
                }
            }
            return found;
        }

        /** How many scores rank below the player's, of those loaded; all of them where the player has none. */
        private int below() {
            JSONObject mine = rows.get(me);
            long rank = mine == null ? 0 : mine.optLong("rank");
            int found = 0;
            for (JSONObject row : rows.values()) {
                if (row.optLong("rank") > rank) {
                    found++;
                }
            }
            return found;
        }

        /**
         * What failed: the friends list asked for, where Play Games needs it and the load may ask, else answered
         * as a problem the C# knows - the friends list not shared, no network, the player not signed in - or
         * failed with what Play Games said.
         */
        private void failed(Exception thrown, boolean mayAsk) {
            release();
            Throwable cause = thrown;
            while (cause != null && !(cause instanceof ApiException) && cause.getCause() != cause) {
                cause = cause.getCause();
            }

            if (cause instanceof FriendsResolutionRequiredException) {
                if (mayAsk) {
                    askForFriends(((FriendsResolutionRequiredException) cause).getResolution());
                } else {
                    done(answer("friends", String.valueOf(cause.getMessage())));
                }
                return;
            }

            if (cause instanceof ApiException) {
                int status = ((ApiException) cause).getStatusCode();
                if (status == CommonStatusCodes.NETWORK_ERROR || status == CommonStatusCodes.TIMEOUT) {
                    done(answer("network", String.valueOf(cause.getMessage())));
                    return;
                }
                if (status == CommonStatusCodes.SIGN_IN_REQUIRED) {
                    done(answer("signin", String.valueOf(cause.getMessage())));
                    return;
                }
            }

            reply.fail(String.valueOf(thrown));
        }

        /**
         * Shows Play Games' ask to share the friends list, from the activity's result registry, so its answer
         * comes back here: shared, the load starts again; not, it is answered so.
         */
        private void askForFriends(PendingIntent resolution) {
            Activity activity = Abyss.activity();
            activity.runOnUiThread(() -> {
                AtomicReference<ActivityResultLauncher<IntentSenderRequest>> launcher = new AtomicReference<>();
                launcher.set(((ComponentActivity) activity).getActivityResultRegistry().register(
                    "abyss.googleplaygames.friends." + ASKED.incrementAndGet(),
                    new ActivityResultContracts.StartIntentSenderForResult(),
                    result -> {
                        launcher.get().unregister();
                        if (result.getResultCode() == Activity.RESULT_OK) {
                            start(false);
                        } else {
                            done(answer("friends", "the player did not share their friends list"));
                        }
                    }));
                launcher.get().launch(new IntentSenderRequest.Builder(resolution.getIntentSender()).build());
            });
        }

        private JSONObject answer(String problem, String message) {
            try {
                return new JSONObject()
                    .put("entries", new JSONArray())
                    .put("player", JSONObject.NULL)
                    .put("total", LeaderboardVariant.NUM_SCORES_UNKNOWN)
                    .put("largerIsBetter", largerIsBetter)
                    .put("problem", problem)
                    .put("message", message);
            } catch (JSONException e) {
                throw new IllegalStateException(e);
            }
        }

        private void done(JSONObject answered) {
            reply.done(answered.toString());
        }

        private void release() {
            if (last != null) {
                last.release();
                last = null;
            }
        }
    }
}
