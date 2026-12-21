using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AdditionalRaceIcons;
using Eremite.Buildings.UI;
using Eremite.Characters.UI;
using Eremite.Characters.Villagers;
using UnityEngine;

internal static class UnityNullTests
{
    private static void Patch(string name, params object[] args)
        => typeof(Plugin).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);

    private static Villager Resident()
    {
        var villager = new Villager();
        villager.raceModel.name = "Human";
        villager.state.isMale = true;
        return villager;
    }

    internal static void Run()
    {
        var rules = (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        foreach (var file in rules.Values) File.WriteAllText(Path.Combine(Program.AssetsPath, file), "valid");
        var plugin = new Plugin();
        LifecycleTests.Call(plugin, "Awake");
        try
        {
            foreach (var destroyRace in new[] { false, true })
            {
                var villager = Resident();
                UnityEngine.Object target = destroyRace ? (UnityEngine.Object)villager.raceModel : villager;
                UnityEngine.Object.Destroy(target);
                if (ReferenceEquals(target, null) || target != null) throw new Exception("Invalid Unity-null fixture");
                var previous = new Sprite();
                var args = new object[] { villager, previous };
                Patch("Villager_GetRoundIcon_Postfix", args);
                var panel = new VillagerPanel();
                panel.raceIcon.sprite = previous;
                VillagerPanel.current = villager;
                Patch("VillagerPanel_SetUpMainPanel_Postfix", panel);
                var house = new HouseResidentButton { villager = villager };
                house.raceIcon.sprite = previous;
                Patch("HouseResidentButton_SetUpIcon_Postfix", house);
                if (!ReferenceEquals(args[1], previous) || !ReferenceEquals(panel.raceIcon.sprite, previous)
                    || !ReferenceEquals(house.raceIcon.sprite, previous))
                    throw new Exception("Destroyed resident/race changed an existing icon");
            }
            foreach (var destroyImage in new[] { false, true })
            {
                var villager = Resident();
                var previous = new Sprite();
                var panel = new VillagerPanel();
                panel.raceIcon.sprite = previous;
                VillagerPanel.current = villager;
                UnityEngine.Object.Destroy(destroyImage ? (UnityEngine.Object)panel.raceIcon : panel);
                Patch("VillagerPanel_SetUpMainPanel_Postfix", panel);
                var house = new HouseResidentButton { villager = villager };
                house.raceIcon.sprite = previous;
                UnityEngine.Object.Destroy(destroyImage ? (UnityEngine.Object)house.raceIcon : house);
                Patch("HouseResidentButton_SetUpIcon_Postfix", house);
                if (!ReferenceEquals(panel.raceIcon.sprite, previous) || !ReferenceEquals(house.raceIcon.sprite, previous))
                    throw new Exception("Destroyed UI component was written to");
            }
            // New live residents/UI still work after stale current/instance references.
            var sprites = (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
                .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Program.Check("Human", true, sprites[("Human", true)]);
        }
        finally
        {
            VillagerPanel.current = null;
            LifecycleTests.Call(plugin, "OnDestroy");
        }
        Console.WriteLine("PASS: destroyed residents, race models and UI preserve prior icons; new live objects still work");
    }
}
