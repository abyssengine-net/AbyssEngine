using System.Reflection;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The engine's Purchases package, as the repository keeps it, in a game built for real: the game's
/// code names its products by the keys its list in Project Settings gives, a page of their own; the
/// package's editor plugin gives the Test Store's window; and played as the editor plays it, the
/// game's purchase shows that window, is answered there, and is granted by the game's own handler.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class PurchasesPackageTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-purchases-" + Guid.NewGuid().ToString("N"));

    public PurchasesPackageTests()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, GameProject.ScriptsFolder));
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(
            Path.Combine(_game, "Shop Game.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Shop.Game</RootNamespace>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(engine, "src", "Abyss.Core", "Abyss.Core.csproj")}" />
                <ProjectReference Include="{Path.Combine(engine, "src", "Abyss.SourceGenerators", "Abyss.SourceGenerators.csproj")}"
                                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
              </ItemGroup>
              <Import Project="{Path.Combine(engine, "build", "Abyss.Game.targets")}" />
            </Project>
            """);
        File.WriteAllText(Path.Combine(_game, GameProject.ScriptsFolder, "Program.cs"), """
            namespace Shop.Game;

            /// <summary>Starts it.</summary>
            public static class Program
            {
                /// <summary>What the game exits with.</summary>
                [System.STAThread]
                public static int Main(string[] args) => AbyssGame.Run(args);
            }
            """);
        File.WriteAllText(Path.Combine(_game, GameProject.ScriptsFolder, "Shop.cs"), """
            using Abyss.Core;
            using Abyss.Purchases;

            [assembly: AbyssPlugin<Shop.Game.Shop>]

            namespace Shop.Game;

            /// <summary>Grants what is bought, and buys gems as the game starts.</summary>
            public sealed class Shop : IPlugin
            {
                /// <summary>The gems granted.</summary>
                public static int Gems;

                /// <summary>How the purchase ended.</summary>
                public static string Bought = "";

                /// <inheritdoc/>
                public void Build(Schedule schedule)
                {
                    Purchases purchases = schedule.World.Services.Get<Purchases>();
                    purchases.OnBought(purchase => Gems += purchase.AmountOf(Rewards.Gems));
                    schedule.AddFlow("Buy", async _ => Bought = (await purchases.Buy(Products.Gems100)).Outcome.ToString());
                }
            }

            /// <summary>The product the shop puts first.</summary>
            [ProjectSettings("Featured")]
            public sealed partial class FeaturedSettings
            {
                /// <summary>The product.</summary>
                public ProductKey Product { get; set; }
            }
            """);
        File.WriteAllText(Path.Combine(_game, "settings", "purchases.json"), """
            {
              "abyssSettings": 1,
              "fields": {
                "Products": [
                  { "Name": "Gems100", "Id": "gems_100", "Kind": "Consumable", "Gives": [{ "Reward": "Gems", "Amount": 100 }], "Test": { "Title": "100 Gems", "Price": 0.99, "Currency": "USD" } },
                  { "Name": "NoAds", "Id": "no_ads", "Kind": "NonConsumable", "Gives": [{ "Reward": "NoAds", "Amount": 1 }], "Test": { "Title": "", "Price": 2.99, "Currency": "USD" } }
                ],
                "Rewards": [{ "Name": "Gems" }, { "Name": "NoAds" }]
              }
            }
            """);

        string purchases = Path.Combine(Repository(), "packages", "abyss.purchases");
        foreach (string file in Directory.EnumerateFiles(purchases, "*", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.EndsWith(".csproj", StringComparison.Ordinal)))
        {
            string to = Path.Combine(_game, "packages", "abyss.purchases", Path.GetRelativePath(purchases, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (Exception busy) when (busy is IOException or UnauthorizedAccessException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    [Fact]
    public void AGamesProductsAreKeysAndItBuysInTheTestStore()
    {
        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));

        Assembly game = GameAssembly.Read(built.Assembly!);
        List<string> notes = [];
        IReadOnlyList<Assembly> packages = GameAssembly.PackagesOf(game, notes);
        Assert.Equal(["Abyss.Purchases"], packages.Select(package => package.GetName().Name));

        // The game's keys, of the package's key type, made from the game's own list.
        Type products = game.GetType("Shop.Game.Products", throwOnError: true)!;
        Assert.Equal(
            [("Gems100", "Abyss.Purchases.ProductKey"), ("NoAds", "Abyss.Purchases.ProductKey")],
            products.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(field => field.FieldType.Name == "ProductKey")
                .Select(field => (field.Name, field.FieldType.FullName!)));

        Type rewards = game.GetType("Shop.Game.Rewards", throwOnError: true)!;
        Assert.Equal(
            ["Gems", "NoAds"],
            rewards.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(field => field.FieldType.Name == "RewardKey").Select(field => field.Name));

        using World world = World.Create();
        GameAssembly.RegisterAll(game, packages, world, notes);
        Assert.Empty(notes);
        SettingsType page = Assert.Single(world.SettingsTypes(), type => type.Title == "Purchases");
        Assert.Empty(world.UseSettings(page.File, File.ReadAllText(Path.Combine(_game, "settings", "purchases.json"))));
        world.CheckSettings(page.File);
        Assert.Empty(world.SettingsProblems(page.File));

        // The game's own settings name one of the package's keys, which must be a product.
        SettingsMember featured = Assert.Single(world.SettingsTypes(), type => type.Title == "Featured").Shape!.Members[0];
        Assert.Equal((SettingsValueKind.Key, "Products"), (featured.Kind, featured.KeyOf));
        world.UseSettings("featured", """{"abyssSettings": 1, "fields": {"Product": "Gold"}}""");
        Assert.Equal([new SettingsProblem("Product", "Products has no Gold.")], world.CheckSettings("featured"));
        world.UseSettings("featured", """{"abyssSettings": 1, "fields": {"Product": "NoAds"}}""");
        Assert.Empty(world.CheckSettings("featured"));

        // The editor's own plugins, built as it opens the game: the Test Store and its window.
        using var editor = new Schedule(world);
        foreach (AbyssPluginAttribute plugin in packages.SelectMany(AbyssPluginAttribute.In).Where(plugin => plugin.IsEditorOnly))
        {
            editor.AddPlugin(plugin.Create());
        }

        EditorWindowItem window = Assert.Single(world.EditorWindows);
        Assert.Equal(("Test Store", "TestStorePlugin"), (window.Path, window.Plugin!.Name));

        // Played as the editor plays it: the game's purchase shows the window, is bought there, and is granted.
        world.SceneLoader.Database = AssetDatabase.Open(Path.Combine(_game, "assets"));
        world.Preferences.UseFolder(Preferences.InProject(_game));
        world.Application.Start(new PlayerSettings(), "Shop", inEditor: true);
        Type shop = game.GetType("Shop.Game.Shop", throwOnError: true)!;
        using var playing = new Schedule(world);
        playing.AddPlugins(game, packages);
        Task starting = playing.Begin(null, inEditor: true, out _);
        Step(world, () => starting.IsCompleted);
        playing.Started();

        List<EditorWindowItem> shown = [];
        Step(world, () =>
        {
            shown.AddRange(world.TakeEditorWindowsToShow());
            return shown.Count > 0;
        });
        Assert.Equal([window], shown);
        var buy = new Pressing("Buy");
        Assert.True(world.DrawEditorWindow(window, buy, []));
        Assert.Contains("heading Buying 100 Gems", buy.Said);

        Step(world, () => (string)shop.GetField("Bought")!.GetValue(null)! != "");
        Assert.Equal(("Bought", 100), ((string)shop.GetField("Bought")!.GetValue(null)!, (int)shop.GetField("Gems")!.GetValue(null)!));
        Assert.True(File.Exists(Path.Combine(_game, ModelImporter.CacheFolder, "test-store.json")));
    }

    private static void Step(World world, Func<bool> done)
    {
        for (int frame = 0; frame < 600 && !done(); frame++)
        {
            world.StepAsync(1f / 60f);
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("the repository was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>A window's draw, as a list of what it was asked for, pressing the one button named.</summary>
    private sealed class Pressing(string pressed) : EditorUi
    {
        public List<string> Said { get; } = [];

        public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

        public override bool Number(string label, ref float value) => Done($"number {label}");

        public override bool Number(string label, ref int value) => Done($"number {label}");

        public override bool Toggle(string label, ref bool value) => Done($"toggle {label}");

        public override bool Text(string label, ref string value) => Done($"text {label}");

        public override bool Button(string label)
        {
            Said.Add($"button {label}");
            return label == pressed;
        }

        public override void Command(string label, Action<World> run) => Done($"command {label}");

        public override void Heading(string text) => Done($"heading {text}");

        public override void Label(string text) => Done($"label {text}");

        public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text}");

        public override void Separator() => Done("separator");

        private bool Done(string what)
        {
            Said.Add(what);
            return false;
        }
    }
}
