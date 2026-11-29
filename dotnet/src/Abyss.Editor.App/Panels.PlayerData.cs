using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>The question Edit > Player Data asks before it clears.</summary>
internal sealed partial class Panels
{
    /// <summary>What the question about clearing the player's data is known as.</summary>
    internal const string PlayerDataTitle = "###player-data-clear";

    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _playerDataPlaces = new(StringComparer.Ordinal);

    /// <summary>Whether the last frame asked about clearing the player's data; see <see cref="DrawPlayerDataQuestion"/>.</summary>
    internal bool PlayerDataShown { get; private set; }

    /// <summary>Where a button of the question about clearing the player's data was during the last frame drawn: <c>cancel</c>, <c>clear</c>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfPlayerDataButton(string key) =>
        _playerDataPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// The question asked before Edit > Player Data clears the game's preferences or all of its player data: Cancel,
    /// which Escape gives, or Clear, lit, which Enter gives. See <see cref="EditorQuestions.AskClearPlayerData"/>.
    /// </summary>
    private void DrawPlayerDataQuestion()
    {
        if (_editor.Questions.PlayerDataQuestion is not { } question)
        {
            return;
        }

        if (Waits())
        {
            return;
        }

        string icon = question.What == PlayerDataClear.Preferences ? Icons.Eraser : Icons.Trash;
        (bool drawn, bool? answer) = TwoAnswerQuestion(
            PlayerDataTitle,
            $"{icon} {question.Title}",
            $"{question.Question} {question.Detail}",
            where: null,
            ("Cancel", "cancel", false),
            ("Clear", "clear", true),
            enter: true,
            escape: false,
            _playerDataPlaces);
        PlayerDataShown |= drawn;
        if (answer is { } said)
        {
            question.Answer(said);
        }
    }
}
