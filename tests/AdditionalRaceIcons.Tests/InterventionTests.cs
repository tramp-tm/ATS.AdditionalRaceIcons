using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AdditionalRaceIcons;
using Eremite.Buildings.UI;
using Eremite.Characters.UI;
using Eremite.Characters.Villagers;
using UnityEngine;

internal static class InterventionTests
{
    private static void Patch(string name, params object[] args)
    {
        typeof(Plugin).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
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
            Check(null, null);
            Check(new Villager { raceModel = null }, null);
            Check(new Villager { state = null }, null);
            Check(new Villager(), null);
            var villager = new Villager();
            villager.raceModel.name = "Human";
            villager.state.isMale = true;
            var sprites = (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
                .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Check(villager, sprites[("Human", true)]);
            villager.state.isMale = false;
            Check(villager, null);
            villager.state.isMale = true;
            var replacement = sprites[("Human", true)];
            sprites.Remove(("Human", true));
            Check(villager, null);
            sprites[("Human", true)] = replacement;

            VillagerPanel.current = villager;
            Patch("VillagerPanel_SetUpMainPanel_Postfix", new object[] { null });
            Patch("VillagerPanel_SetUpMainPanel_Postfix", new VillagerPanel { raceIcon = null });
            Patch("HouseResidentButton_SetUpIcon_Postfix", new object[] { null });
            Patch("HouseResidentButton_SetUpIcon_Postfix", new HouseResidentButton { villager = villager, raceIcon = null });
            LifecycleTests.Call(plugin, "OnDestroy");
            Check(villager, null);
            Check(null, null);
        }
        finally
        {
            VillagerPanel.current = null;
            LifecycleTests.Call(plugin, "OnDestroy");
        }
        Console.WriteLine("PASS: missing prerequisites preserve existing results; patches change only supported icons, not shared race/state");
    }

    private static void Check(Villager villager, Sprite replacement)
    {
        // A non-null prior icon can originate in the game or an earlier mod patch.
        var previous = new Sprite();
        var race = villager?.raceModel;
        var state = villager?.state;
        var name = race?.name;
        var male = state?.isMale;
        var sharedIcon = new Sprite();
        if (race != null) race.roundIcon = sharedIcon;
        var args = new object[] { villager, previous };
        Patch("Villager_GetRoundIcon_Postfix", args);
        var panel = new VillagerPanel();
        panel.raceIcon.sprite = previous;
        VillagerPanel.current = villager;
        Patch("VillagerPanel_SetUpMainPanel_Postfix", panel);
        var house = new HouseResidentButton { villager = villager };
        house.raceIcon.sprite = previous;
        Patch("HouseResidentButton_SetUpIcon_Postfix", house);
        var expected = replacement ?? previous;
        if (!ReferenceEquals(args[1], expected) || !ReferenceEquals(panel.raceIcon.sprite, expected)
            || !ReferenceEquals(house.raceIcon.sprite, expected))
            throw new Exception("A postfix replaced an unrelated icon or missed a supported replacement");
        if (villager != null && (!ReferenceEquals(villager.raceModel, race) || !ReferenceEquals(villager.state, state)))
            throw new Exception("Postfix changed the villager model/state reference");
        if (race != null && (!ReferenceEquals(race.roundIcon, sharedIcon) || race.name != name))
            throw new Exception("Postfix changed the shared race model");
        if (state != null && state.isMale != male)
            throw new Exception("Postfix changed villager state");
    }
}
