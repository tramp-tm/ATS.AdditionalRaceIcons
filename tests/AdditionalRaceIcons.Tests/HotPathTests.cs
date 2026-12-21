using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AdditionalRaceIcons;
using Eremite.Buildings.UI;
using Eremite.Characters.UI;
using Eremite.Characters.Villagers;
using UnityEngine;

internal static class HotPathTests
{
    private delegate bool Selector(Villager villager, out Sprite icon);
    private delegate void RoundPatch(Villager villager, ref Sprite result);

    private static T Bind<T>(string name) where T : Delegate => (T)typeof(Plugin)
        .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate(typeof(T));

    internal static void Run()
    {
        var rules = (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var sprites = (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
            .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        foreach (var file in rules.Values) File.WriteAllText(Path.Combine(Program.AssetsPath, file), "valid");
        var select = Bind<Selector>("TryGetReplacementIcon");
        var round = Bind<RoundPatch>("Villager_GetRoundIcon_Postfix");
        var panelPatch = Bind<Action<VillagerPanel>>("VillagerPanel_SetUpMainPanel_Postfix");
        var housePatch = Bind<Action<HouseResidentButton>>("HouseResidentButton_SetUpIcon_Postfix");
        var villager = new Villager();
        villager.raceModel.name = "Human";
        villager.state.isMale = true;
        var previous = new Sprite();
        var panel = new VillagerPanel();
        var house = new HouseResidentButton();
        var plugin = new Plugin();
        LifecycleTests.Call(plugin, "Awake");
        try
        {
            var replacement = sprites[("Human", true)];
            void Scenario(string name, Villager current, Sprite expected, bool locked = false)
            {
                VillagerPanel.current = current;
                house.villager = current;
                house.isLocked = locked;
                var expectedIcon = expected ?? previous;
                Measure(name, plugin, () =>
                {
                    var found = select(current, out var selected);
                    var result = previous;
                    panel.raceIcon.sprite = previous;
                    house.raceIcon.sprite = previous;
                    round(current, ref result);
                    panelPatch(panel);
                    housePatch(house);
                    if (found != (expected != null) || !ReferenceEquals(selected, expected)
                        || !ReferenceEquals(result, expectedIcon) || !ReferenceEquals(panel.raceIcon.sprite, expectedIcon)
                        || !ReferenceEquals(house.raceIcon.sprite, locked ? previous : expectedIcon))
                        throw new Exception("Hot-path behavior changed");
                });
            }
            Scenario("cache hit", villager, replacement);
            Scenario("locked house", villager, replacement, true);
            villager.raceModel.name = "Unknown";
            Scenario("cache miss", villager, null);
            Scenario("missing resident", null, null);
            villager.raceModel.name = "Human";
            LifecycleTests.Call(plugin, "OnDestroy");
            Scenario("inactive plugin", villager, null);
        }
        finally
        {
            VillagerPanel.current = null;
            LifecycleTests.Call(plugin, "OnDestroy");
        }
    }

    private static void Measure(string name, Plugin plugin, Action action)
    {
        var textures = Texture2D.CreatedCount;
        var sprites = Sprite.CreatedCount;
        var logs = plugin.Logger.Entries.Count;
        // Delegate binding, setup and JIT warm-up are outside the measured interval.
        for (var i = 0; i < 2048; i++) action();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) action();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (allocated != 0 || textures != Texture2D.CreatedCount || sprites != Sprite.CreatedCount
            || logs != plugin.Logger.Entries.Count)
            throw new Exception("Hot path allocated resources/memory or logged: " + name + ", bytes=" + allocated);
        Console.WriteLine("PASS: " + name + ": 10000 iterations of selector + 3 postfix; managed bytes=" + allocated
            + "; no new textures/sprites/logs (.NET doubles, not Unity profiling)");
    }
}
