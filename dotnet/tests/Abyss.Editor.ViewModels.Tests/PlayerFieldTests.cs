using System.Reflection;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>The places of Player's fields its rows mark and revert, as a profile's overrides name them.</summary>
public sealed class PlayerFieldTests
{
    /// <summary>Each place a row names is a field of Player's, or a section of them; and every field of Player's is some row's.</summary>
    [Fact]
    public void EveryRowNamesFieldsAndEveryFieldIsARows()
    {
        string[] fields = [.. new PlayerSettings().Fields().Keys];
        string[] rows =
        [
            .. typeof(PlayerField).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral)
                .Select(field => (string)field.GetRawConstantValue()!),
            .. Enum.GetValues<LayeredPlatform>().SelectMany(platform => Enum.GetValues<IconLayer>()
                .Select(layer => PlayerField.IconLayer(platform, layer))
                .Append(PlayerField.IconBackgroundColor(platform))),
        ];

        static bool Covers(string row, string field) => field == row || field.StartsWith(row + ".", StringComparison.Ordinal);
        Assert.All(rows, row => Assert.Contains(fields, field => Covers(row, field)));
        Assert.All(fields, field => Assert.Contains(rows, row => Covers(row, field)));
    }
}
