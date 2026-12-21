using System;
using System.Collections.Generic;
using System.Reflection;
using AdditionalRaceIcons;
using Eremite.Characters.Villagers;
using UnityEngine;

internal static class Program
{
    internal static readonly string AssetsPath = System.IO.Path.Combine(
        System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "Assets");

    private static void Main()
    {
        if (System.IO.Directory.Exists(AssetsPath))
            throw new Exception("Test Assets directory already exists; refusing to overwrite it: " + AssetsPath);
        BepInEx.Paths.PluginPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ari-tests-" + Guid.NewGuid());
        System.IO.Directory.CreateDirectory(BepInEx.Paths.PluginPath);
        System.IO.Directory.CreateDirectory(AssetsPath);
        var originalDirectory = System.IO.Directory.GetCurrentDirectory();
        System.IO.Directory.SetCurrentDirectory(BepInEx.Paths.PluginPath);
        try
        {
            VerifyPluginStructure();
            ArchitectureTests.Run();
            LifecycleTests.Run();
            LoadingTests.Run();
            LoggingTests.Run();
            InterventionTests.Run();
            ResourceLifetimeTests.Run();
            UnityNullTests.Run();
            HotPathTests.Run();
            RunReplacementTests();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Environment.ExitCode = 1;
        }
        finally
        {
            System.IO.Directory.SetCurrentDirectory(originalDirectory);
            System.IO.Directory.Delete(AssetsPath, true);
            System.IO.Directory.Delete(BepInEx.Paths.PluginPath, true);
        }
    }

    private static void RunReplacementTests()
    {
        var field = typeof(Plugin).GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static);
        if (!(field.GetValue(null) is Dictionary<(string Race, bool IsMale), Sprite>))
            throw new Exception("The sprite cache must distinguish race and gender.");

        var plugin = new Plugin();
        typeof(Plugin).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, null);
        var sprites = (Dictionary<(string Race, bool IsMale), Sprite>)field.GetValue(null);
        var expected = new (string Race, bool IsMale, string Filename)[]
        {
            ("Beaver", false, "ats_beaver_f.png"),
            ("Foxes", false, "ats_fox.png"),
            ("Frog", false, "ats_frog_f.png"),
            ("Human", true, "ats_human_m.png"),
            ("Lizard", false, "ats_lizard_f.png"),
            ("Harpy", true, "ats_harpy_m.png"),
            ("Bat", true, "ats_bat_m.png")
        };
        if (sprites.Count != expected.Length) throw new Exception("Unexpected rule count.");
        foreach (var rule in expected)
        {
            Check(rule.Race, rule.IsMale, sprites[(rule.Race, rule.IsMale)]);
            if (sprites[(rule.Race, rule.IsMale)].name != System.IO.Path.GetFileNameWithoutExtension(rule.Filename))
                throw new Exception("Wrong icon file for " + rule.Race);
            Check(rule.Race, !rule.IsMale, null);
        }
        Check("Unknown", false, null);
        Check("Unknown", true, null);
        sprites[("Human", true)] = null;
        Check("Human", true, null);
        Console.WriteLine("PASS: existing race/gender rules, filenames, unknown races and missing sprites");

        var rules = (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var originalFile = rules[("Human", true)];
        var rejected = false;
        try { rules.Add(("Human", true), "duplicate.png"); }
        catch (ArgumentException) { rejected = true; }
        if (!rejected || rules[("Human", true)] != originalFile)
            throw new Exception("Duplicate rules must be rejected without overwriting the original.");
        rules.Add(("TestRace", false), "test_f.png");
        rules.Add(("TestRace", true), "test_m.png");
        System.IO.File.WriteAllText(System.IO.Path.Combine(AssetsPath, "test_f.png"), "valid");
        System.IO.File.WriteAllText(System.IO.Path.Combine(AssetsPath, "test_m.png"), "valid");
        sprites.Clear();
        typeof(Plugin).GetMethod("LoadIcons", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, null);
        Check("TestRace", false, sprites[("TestRace", false)]);
        Check("TestRace", true, sprites[("TestRace", true)]);
        if (sprites[("TestRace", false)].name != "test_f" || sprites[("TestRace", true)].name != "test_m")
            throw new Exception("Both genders must load distinct files from rules alone.");
        Console.WriteLine("PASS: duplicate rejection and both genders of a new race from rules alone");

        var previous = new Sprite();
        var house = new Eremite.Buildings.UI.HouseResidentButton();
        house.raceIcon.sprite = previous;
        var housePatch = typeof(Plugin).GetMethod("HouseResidentButton_SetUpIcon_Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        housePatch.Invoke(null, new object[] { house });
        if (!ReferenceEquals(house.raceIcon.sprite, previous)) throw new Exception("Empty slot changed.");
        house.isLocked = true;
        house.villager = new Villager();
        house.villager.raceModel.name = "Human";
        house.villager.state.isMale = true;
        housePatch.Invoke(null, new object[] { house });
        if (!ReferenceEquals(house.raceIcon.sprite, previous)) throw new Exception("Locked slot changed.");
        Console.WriteLine("PASS: all three postfix paths preserve unrelated icons; locked and empty slots unchanged");
        LifecycleTests.Call(plugin, "OnDestroy");
    }

    private static void VerifyPluginStructure()
    {
        var type = typeof(Plugin);
        if (type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static) != null)
            throw new Exception("Plugin must not expose an unused singleton.");
        if (type.GetMethod("LogInfo", BindingFlags.Public | BindingFlags.Static) != null)
            throw new Exception("Plugin must use its instance logger directly.");
        var loader = type.GetMethod("LoadIcons", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (loader == null || !loader.IsPrivate)
            throw new Exception("LoadIcons must be private.");
        foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            if (field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(Dictionary<,>)
                && (!field.IsPrivate || !field.IsInitOnly))
                throw new Exception("Plugin dictionaries must be private readonly fields.");
        Console.WriteLine("PASS: plugin internals are private and no unused singleton/log wrapper remains");
    }

    internal static void Check(string race, bool isMale, Sprite expected)
    {
        var villager = new Villager();
        villager.raceModel.name = race;
        villager.state.isMale = isMale;
        var args = new object[] { villager, null };
        var method = typeof(Plugin).GetMethod("TryGetReplacementIcon", BindingFlags.NonPublic | BindingFlags.Static);
        var found = (bool)method.Invoke(null, args);
        if (found != (expected != null) || !ReferenceEquals(args[1], expected))
            throw new Exception("Wrong replacement for " + race + " / " + isMale);

        var previous = new Sprite();
        var expectedResult = expected ?? previous;
        var roundArgs = new object[] { villager, previous };
        typeof(Plugin).GetMethod("Villager_GetRoundIcon_Postfix", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, roundArgs);
        var panel = new Eremite.Characters.UI.VillagerPanel();
        Eremite.Characters.UI.VillagerPanel.current = villager;
        panel.raceIcon.sprite = previous;
        typeof(Plugin).GetMethod("VillagerPanel_SetUpMainPanel_Postfix", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { panel });
        var house = new Eremite.Buildings.UI.HouseResidentButton { villager = villager };
        house.raceIcon.sprite = previous;
        typeof(Plugin).GetMethod("HouseResidentButton_SetUpIcon_Postfix", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { house });
        if (!ReferenceEquals(roundArgs[1], expectedResult) || !ReferenceEquals(panel.raceIcon.sprite, expectedResult)
            || !ReferenceEquals(house.raceIcon.sprite, expectedResult))
            throw new Exception("Postfix did not preserve or replace the icon correctly for " + race + " / " + isMale);
    }
}
