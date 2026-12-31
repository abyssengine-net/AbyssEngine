using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <remarks>
/// Build Settings' Publishing, under an Android, iOS or macOS profile's settings: the keys its builds are signed and
/// published with. For Android, the release key - its keystore, chosen or made, its key and their passwords - the
/// Google Play key and Cloud Key; for iOS, the team, the App Store Connect API key and Cloud Key; for macOS, the team,
/// and whether the app is notarized, with the API key it is.
/// </remarks>
internal sealed partial class Panels
{
    /// <summary>What is being typed into a Publishing box, by the box and the profile it is for, until it is left.</summary>
    private readonly Draft<string, string> _publishingDraft = new();

    /// <summary>What a keystore's or a key's password field holds while it is typed into, before it is taken.</summary>
    private string _keystorePassword = string.Empty;
    private string _keyPassword = string.Empty;
    private bool _rememberKeystore = true;
    private bool _rememberKey = true;

    // The keystore, Google Play key and .p8 file a picker chose, taken in on the interface thread as Publishing is drawn next.
    private string? _chosenKeystore;
    private string? _chosenPlayKey;
    private string? _chosenApiKey;

    /// <summary>The New Keystore window's fields.</summary>
    private string _newKeystore = string.Empty;
    private string _newAlias = string.Empty;
    private string _newPassword = string.Empty;
    private string _newConfirm = string.Empty;
    private string _newOwner = string.Empty;
    private bool _newRemember = true;
    private string? _newProblem;
    private bool _openNewKeystore;
    private string? _chosenNewKeystore;
    private bool _makingKeystore;

    /// <summary>The shown profile's Publishing, for an Android, iOS or macOS profile; nothing for others.</summary>
    private void DrawProfilePublishing(BuildSettingsViewModel build, float em)
    {
        GamePlatform? platform = BuildProfiles.PlatformOf(build.Shown);
        if (platform != GamePlatform.Android && platform != GamePlatform.IOS && platform != GamePlatform.Mac)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.SeparatorText("Publishing");
        BuildPlaced("publishing");
        float column = em * 9f;
        if (platform == GamePlatform.Android)
        {
            DrawAndroidPublishing(build.Publishing, column);
        }
        else if (platform == GamePlatform.Mac)
        {
            DrawMacPublishing(build.Publishing, column);
        }
        else
        {
            DrawIOSPublishing(build.Publishing, column);
        }
    }

    /// <summary>macOS's Publishing: the team the app is signed for, and whether it is notarized, with which API key.</summary>
    private void DrawMacPublishing(PublishingViewModel publishing, float column)
    {
        if (Interlocked.Exchange(ref _chosenApiKey, null) is { } chosen)
        {
            publishing.SetMacApiKey(chosen);
        }

        PublishingLabel("Team ID", column);
        if (PublishingTyped("mac-team", publishing.MacTeam, 16, out string team))
        {
            _buildLater += () => publishing.SetMacTeam(team);
        }

        Tooltips.ForItem("Your Apple Developer team's Team ID: the app is signed with the team's Developer ID Application certificate on this Mac, else its Apple Development one, so the Keychain keeps its private settings from one version to the next. Empty, it is signed ad hoc, and keeps them in the player's folder");
        Warned(publishing.MacTeamProblem);

        PublishingLabel("Notarize", column);
        bool notarize = publishing.MacNotarize;
        if (ImGui.Checkbox("##mac-notarize", ref notarize))
        {
            _buildLater += () => publishing.MacNotarize = notarize;
        }

        BuildPlaced("mac-notarize");
        Tooltips.ForItem("Sent to Apple's notary service once built, so macOS opens a copy downloaded on another Mac rather than refusing it: it needs the team's Developer ID Application certificate on this Mac and an App Store Connect API key, and takes minutes. Build And Run never notarizes");

        ImGui.BeginDisabled(!publishing.MacNotarize);
        DrawApiKey(
            "mac",
            column,
            (publishing.MacApiKey, publishing.MacApiKeyProblem, publishing.SetMacApiKey),
            (publishing.MacApiKeyId, publishing.MacApiKeyIdProblem, publishing.SetMacApiKeyId),
            (publishing.MacApiIssuer, publishing.MacApiIssuerProblem, publishing.SetMacApiIssuer),
            "The App Store Connect API key's .p8 file, from Users and Access > Integrations: the app is sent to Apple's notary service with it. Keep it out of version control");
        ImGui.EndDisabled();
    }

    /// <summary>
    /// An App Store Connect API key's rows, their boxes named after <paramref name="platform"/>: its <c>.p8</c> file,
    /// typed or chosen, its Key ID and its Issuer ID, each its value, what is wrong with it and how it is set.
    /// </summary>
    private void DrawApiKey(string platform, float column, (string Value, string? Problem, Action<string> Set) file, (string Value, string? Problem, Action<string> Set) id, (string Value, string? Problem, Action<string> Set) issuer, string fileTooltip)
    {
        float em = ImGui.GetFontSize();
        PublishingLabel("API Key", column);
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - (em * 2.2f) - ImGui.GetStyle().ItemSpacing.X));
        if (PublishingTyped($"{platform}-api-key", file.Value, 1024, out string typedFile))
        {
            _buildLater += () => file.Set(typedFile);
        }

        Tooltips.ForItem(fileTooltip);
        ImGui.SameLine();
        if (Buttons.Text($"…##{platform}-api-key-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskForApiKey(_editor.Project.Home, picked => Volatile.Write(ref _chosenApiKey, picked));
        }

        BuildPlaced($"{platform}-api-key-pick");
        Tooltips.ForItem("Choose the .p8 file");
        Warned(file.Problem);

        PublishingLabel("Key ID", column);
        if (PublishingTyped($"{platform}-api-key-id", id.Value, 16, out string typedId))
        {
            _buildLater += () => id.Set(typedId);
        }

        Tooltips.ForItem("The key's Key ID, shown beside it in App Store Connect");
        Warned(id.Problem);

        PublishingLabel("Issuer ID", column);
        if (PublishingTyped($"{platform}-api-issuer", issuer.Value, 64, out string typedIssuer))
        {
            _buildLater += () => issuer.Set(typedIssuer);
        }

        Tooltips.ForItem("The Issuer ID, shown over the keys in App Store Connect");
        Warned(issuer.Problem);
    }

    /// <summary>A Publishing field's label, and the field after it at <paramref name="column"/>, as wide as there is room.</summary>
    private static void PublishingLabel(string label, float column)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(column);
        ImGui.SetNextItemWidth(-1f);
    }

    /// <summary>
    /// A Publishing text box of the profile shown, <c>##</c><paramref name="box"/>, showing what is typed while it is typed
    /// into; true as it is left after an edit, with what was typed.
    /// </summary>
    private bool PublishingTyped(string box, string value, uint limit, out string typed)
    {
        string key = box + ":" + _editor.BuildSettings.Shown.Id;
        string shown = _publishingDraft.Shown(key, value);
        if (ImGui.InputText("##" + box, ref shown, limit))
        {
            _publishingDraft.Type(key, shown);
        }

        BuildPlaced(box);
        if (_publishingDraft.Finished(key, out string? finished))
        {
            typed = finished;
            return true;
        }

        typed = string.Empty;
        return false;
    }

    /// <summary>
    /// Android's Publishing: whether a build is signed with the game's release key; the keystore it
    /// is in, chosen or made; its password and the key's, each held while the editor runs and
    /// remembered on this computer where ticked, or said to be given by the environment; the key,
    /// from those the keystore holds once it is opened; the Google Play key; and Cloud Key.
    /// </summary>
    private void DrawAndroidPublishing(PublishingViewModel publishing, float column)
    {
        publishing.Poll();
        if (Interlocked.Exchange(ref _chosenKeystore, null) is { } chosen)
        {
            publishing.SetAndroidKeystore(chosen);
        }

        PublishingLabel("Release Key", column);
        bool release = publishing.AndroidReleaseKey;
        if (ImGui.Checkbox("##android-release-key", ref release))
        {
            _buildLater += () => publishing.AndroidReleaseKey = release;
        }

        BuildPlaced("android-release-key");
        Tooltips.ForItem("Signed with the game's own release key, which Google Play takes; off, with this computer's debug key, which a phone installs and Play refuses");

        ImGui.BeginDisabled(!publishing.AndroidReleaseKey);
        float em = ImGui.GetFontSize();
        PublishingLabel("Keystore", column);
        float buttons = (em * 2.2f) + (em * 4.2f) + (ImGui.GetStyle().ItemSpacing.X * 2f);
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - buttons));
        if (PublishingTyped("android-keystore", publishing.AndroidKeystore, 1024, out string keystore))
        {
            _buildLater += () => publishing.SetAndroidKeystore(keystore);
        }

        Tooltips.ForItem("The file the release key is in, under the game's folder or anywhere: keep it out of version control and backed up, as an app signed with a key lost can never be updated");
        ImGui.SameLine();
        if (Buttons.Text("…##android-keystore-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskForKeystore(_editor.Project.Home, picked => Volatile.Write(ref _chosenKeystore, picked));
        }

        BuildPlaced("android-keystore-pick");
        Tooltips.ForItem("Choose a keystore");
        ImGui.SameLine();
        if (Buttons.Text("New…##android-keystore-new", new Vector2(em * 4.2f, 0f)))
        {
            ProjectSettingsViewModel player = _editor.ProjectSettings;
            string product = player.Product.Length > 0 ? player.Product : "game";
            _openNewKeystore = true;
            _newKeystore = Path.Combine(_editor.Project.Home, $"{product}.keystore");
            _newAlias = product.ToLowerInvariant().Replace(' ', '-');
            _newPassword = _newConfirm = string.Empty;
            _newOwner = player.Company;
            _newProblem = null;
        }

        BuildPlaced("android-keystore-new");
        Tooltips.ForItem("Make a keystore with a key in it, with Java's keytool");

        DrawPasswordRow(
            column,
            "Keystore Password",
            "android-keystore-password",
            ref _keystorePassword,
            ref _rememberKeystore,
            publishing.KeystorePasswordHeld,
            publishing.KeystorePasswordRemembered,
            publishing.KeystorePasswordGiven ? AndroidSigning.KeystorePasswordVariable : null,
            publishing.SetKeystorePassword,
            publishing.RememberKeystorePassword,
            "The keystore's password, held while the editor runs; ticked, remembered on this computer in its own store of passwords, never in the project");

        PublishingLabel("Key Alias", column);
        string alias = publishing.AndroidKeyAlias;
        if (publishing.KeyAliases.Count > 0)
        {
            if (ImGui.BeginCombo("##android-key-alias", alias.Length > 0 ? alias : "None"))
            {
                foreach (string key in publishing.KeyAliases)
                {
                    if (Buttons.Selectable(key, key == alias))
                    {
                        _buildLater += () => publishing.SetAndroidKeyAlias(key);
                    }
                }

                ImGui.EndCombo();
            }

            BuildPlaced("android-key-alias");
        }
        else if (PublishingTyped("android-key-alias", alias, NameLimit, out string typed))
        {
            _buildLater += () => publishing.SetAndroidKeyAlias(typed);
        }

        Tooltips.ForItem("The key in the keystore the app is signed with, listed once the keystore's password opens it");

        DrawPasswordRow(
            column,
            "Key Password",
            "android-key-password",
            ref _keyPassword,
            ref _rememberKey,
            publishing.KeyPasswordHeld,
            publishing.KeyPasswordRemembered,
            publishing.KeyPasswordGiven ? AndroidSigning.KeyPasswordVariable : null,
            publishing.SetKeyPassword,
            publishing.RememberKeyPassword,
            "The key's own password, where it has one; empty, the key is opened with the keystore's, as a keystore New… makes is");

        DrawGooglePlayKey(publishing, column);
        DrawCloudKey(column, GamePlatform.Android, watched: publishing.AndroidReleaseKey);
        if (publishing.KeytoolBusy)
        {
            Said("Opening the keystore…");
        }

        Warned(publishing.KeystoreProblem);
        ImGui.EndDisabled();
        DrawNewKeystore(publishing);
    }

    /// <summary>Android's Google Play Key: the service account's JSON file an App Bundle is uploaded with, typed or chosen.</summary>
    private void DrawGooglePlayKey(PublishingViewModel publishing, float column)
    {
        if (Interlocked.Exchange(ref _chosenPlayKey, null) is { } chosen)
        {
            publishing.SetAndroidGooglePlayKey(chosen);
        }

        float em = ImGui.GetFontSize();
        PublishingLabel("Google Play Key", column);
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - (em * 2.2f) - ImGui.GetStyle().ItemSpacing.X));
        if (PublishingTyped("android-play-key", publishing.AndroidGooglePlayKey, 1024, out string file))
        {
            _buildLater += () => publishing.SetAndroidGooglePlayKey(file);
        }

        Tooltips.ForItem("The JSON key of a Google Play service account with access to the app in Play Console: an App Bundle is uploaded to Google Play with it. Keep it out of version control");
        ImGui.SameLine();
        if (Buttons.Text("…##android-play-key-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskForGooglePlayKey(_editor.Project.Home, picked => Volatile.Write(ref _chosenPlayKey, picked));
        }

        BuildPlaced("android-play-key-pick");
        Tooltips.ForItem("Choose the JSON key");
        Warned(publishing.AndroidGooglePlayKeyProblem);
    }

    /// <summary>
    /// iOS's Publishing: the team an app for a device is signed for; the App Store Connect API key Xcode signs and uploads
    /// the app with, its file chosen and its IDs typed; and Cloud Key, which sends it to the online project's secrets.
    /// </summary>
    private void DrawIOSPublishing(PublishingViewModel publishing, float column)
    {
        if (Interlocked.Exchange(ref _chosenApiKey, null) is { } chosen)
        {
            publishing.SetIOSApiKey(chosen);
        }

        PublishingLabel("Team ID", column);
        if (PublishingTyped("ios-team", publishing.IOSTeam, 16, out string team))
        {
            _buildLater += () => publishing.SetIOSTeam(team);
        }

        Tooltips.ForItem("Your Apple Developer team's Team ID, as your account's Membership details show it: what an app for an iPhone or an iPad is signed for. The Simulator needs none");
        Warned(publishing.IOSTeamProblem);

        DrawApiKey(
            "ios",
            column,
            (publishing.IOSApiKey, publishing.IOSApiKeyProblem, publishing.SetIOSApiKey),
            (publishing.IOSApiKeyId, publishing.IOSApiKeyIdProblem, publishing.SetIOSApiKeyId),
            (publishing.IOSApiIssuer, publishing.IOSApiIssuerProblem, publishing.SetIOSApiIssuer),
            "The App Store Connect API key's .p8 file, from Users and Access > Integrations: Xcode signs the app and uploads it to TestFlight with it. Keep it out of version control");

        DrawCloudKey(column, GamePlatform.IOS, watched: true);
    }

    /// <summary>
    /// A password's row: a field that never shows what is held, saying so in its hint, which takes
    /// what is typed as Enter is pressed or it is left; Remember beside it; or, where the environment
    /// gives it, which variable.
    /// </summary>
    private void DrawPasswordRow(float column, string label, string key, ref string typed, ref bool remember, bool held, bool remembered, string? given, Action<string, bool> take, Action<bool> keep, string tooltip)
    {
        PublishingLabel(label, column);
        if (given is not null)
        {
            Said($"given in {given}");
            BuildPlaced(key);
            return;
        }

        float em = ImGui.GetFontSize();
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - (em * 7f)));
        string hint = held ? (remembered ? "remembered on this computer" : "held until the editor closes") : string.Empty;
        ImGui.InputTextWithHint($"##{key}", hint, ref typed, 256, ImGuiInputTextFlags.Password);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            string password = typed;
            bool remembering = remember;
            _buildLater += () => take(password, remembering);
            typed = string.Empty;
        }

        BuildPlaced(key);
        Tooltips.ForItem(tooltip);
        ImGui.SameLine();
        bool ticked = held ? remembered : remember;
        if (ImGui.Checkbox($"Remember##{key}-remember", ref ticked))
        {
            remember = ticked;
            if (held)
            {
                // The password held, remembered on this computer or forgotten there, still held.
                _buildLater += () => keep(ticked);
            }
        }

        BuildPlaced($"{key}-remember");
        Tooltips.ForItem("Remembered on this computer, in its own store of passwords, so it is not typed again; never written into the project");
    }

    /// <summary>
    /// The New Keystore window: where it is made, its key's alias, its password twice, who its
    /// certificate says made it, and Remember; Make makes it with Java's keytool and chooses it for the profile shown.
    /// </summary>
    private void DrawNewKeystore(PublishingViewModel publishing)
    {
        if (_openNewKeystore)
        {
            _openNewKeystore = false;
            ImGui.OpenPopup("New Keystore##android");
        }

        bool open = true;
        ImGui.SetNextWindowSize(new Vector2(ImGui.GetFontSize() * 30f, 0f), ImGuiCond.Appearing);
        if (!Dialogs.Begin("New Keystore##android", ref open, ImGuiWindowFlags.NoResize))
        {
            return;
        }

        float em = ImGui.GetFontSize();
        float column = em * 8f;
        if (Interlocked.Exchange(ref _chosenNewKeystore, null) is { } chosen)
        {
            _newKeystore = chosen;
        }

        InputLabel("File", column);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (em * 2.2f) - ImGui.GetStyle().ItemSpacing.X);
        ImGui.InputText("##new-keystore-file", ref _newKeystore, 1024);
        BuildPlaced("new-keystore-file");
        ImGui.SameLine();
        if (Buttons.Text("…##new-keystore-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskToSaveKeystore(Path.GetDirectoryName(_newKeystore), Path.GetFileName(_newKeystore), picked => Volatile.Write(ref _chosenNewKeystore, picked));
        }

        InputLabel("Key Alias", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-alias", ref _newAlias, NameLimit);
        BuildPlaced("new-keystore-alias");

        InputLabel("Password", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-password", ref _newPassword, 256, ImGuiInputTextFlags.Password);
        BuildPlaced("new-keystore-password");

        InputLabel("Confirm", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-confirm", ref _newConfirm, 256, ImGuiInputTextFlags.Password);
        BuildPlaced("new-keystore-confirm");

        InputLabel("Name", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-owner", ref _newOwner, NameLimit);
        BuildPlaced("new-keystore-owner");
        Tooltips.ForItem("Who the key's certificate says made the app: your name, or your company's");

        ImGui.Checkbox("Remember the password on this computer##new-keystore-remember", ref _newRemember);
        BuildPlaced("new-keystore-remember");

        if (_newProblem is { } problem)
        {
            Wrapped(problem, WarningColor);
        }

        ImGui.Spacing();
        bool busy = publishing.KeytoolBusy;
        ImGui.BeginDisabled(busy);
        if (Buttons.Text(busy ? "Making…" : "Make"))
        {
            _newProblem = _newPassword != _newConfirm ? "the two passwords are not the same"
                : publishing.MakeKeystore(_newKeystore, _newAlias, _newPassword, _newOwner, _newRemember);
            if (_newProblem is null)
            {
                _newPassword = _newConfirm = string.Empty;
                _makingKeystore = true;
            }
        }

        BuildPlaced("new-keystore-make");
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            open = false;
        }

        // Made, the keystore is chosen and the window closes; refused, it says why.
        if (_makingKeystore && !busy)
        {
            _makingKeystore = false;
            if (publishing.KeystoreProblem is { } refused)
            {
                _newProblem = refused;
            }
            else
            {
                open = false;
            }
        }

        if (!open)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }
}
