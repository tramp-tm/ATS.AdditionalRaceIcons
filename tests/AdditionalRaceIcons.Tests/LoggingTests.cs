using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AdditionalRaceIcons;
using UnityEngine;

internal static class LoggingTests
{
    internal static void Run()
    {
        var rules = (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var sprites = (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
            .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        foreach (var file in rules.Values) File.WriteAllText(Path.Combine(Program.AssetsPath, file), "valid");
        var path = Path.Combine(Program.AssetsPath, "ats_beaver_f.png");
        File.Delete(path);
        var plugin = new Plugin();
        try
        {
            LifecycleTests.Call(plugin, "Awake");
            var warnings = plugin.Logger.Entries.Where(e => e.StartsWith("WARN ")).ToArray();
            if (warnings.Length != 1 || !warnings[0].Contains("ats_beaver_f.png") || warnings[0].Contains(Program.AssetsPath))
                throw new Exception("Missing-icon warning must identify the file without exposing the installation path");
            if (plugin.Logger.Entries.Any(e => e.StartsWith("ERROR ")))
                throw new Exception("An absent optional icon is a warning, not an error");
        }
        finally { LifecycleTests.Call(plugin, "OnDestroy"); }

        File.WriteAllText(path, "throw");
        plugin = new Plugin();
        try
        {
            LifecycleTests.Call(plugin, "Awake");
            var errors = plugin.Logger.Entries.Where(e => e.StartsWith("ERROR ")).ToArray();
            if (errors.Length != 1 || !errors[0].Contains("System.IO.IOException") ||
                !errors[0].Contains("Simulated decode failure") || !errors[0].Contains("Texture2D.LoadImage"))
                throw new Exception("One failed load must log one full exception including its stack");
        }
        finally { LifecycleTests.Call(plugin, "OnDestroy"); }

        File.WriteAllText(path, "valid");
        plugin = new Plugin();
        HarmonyLib.Harmony.ThrowOnPatch = true;
        try
        {
            LifecycleTests.Call(plugin, "Awake");
            var failures = plugin.Logger.Entries.Where(e => e.Contains("Simulated partial patch failure")).ToArray();
            if (failures.Length != 1 || !failures[0].StartsWith("FATAL ") ||
                !failures[0].Contains("Harmony.PatchAll") || plugin.Logger.Entries.Any(e => e.Contains("is loaded!")))
                throw new Exception("Failed plugin initialization requires one Fatal exception, without success");
        }
        finally
        {
            HarmonyLib.Harmony.ThrowOnPatch = false;
            LifecycleTests.Call(plugin, "OnDestroy");
        }
        plugin = new Plugin();
        try
        {
            LifecycleTests.Call(plugin, "Awake");
            if (plugin.Logger.Entries.Count(e => e.StartsWith("INFO ")) != 3 ||
                plugin.Logger.Entries.Any(e => e.StartsWith("WARN ") || e.StartsWith("ERROR ")))
                throw new Exception("Normal startup should emit only three Info milestones and optional Debug details");
            var before = plugin.Logger.Entries.Count;
            for (var i = 0; i < 100; i++)
            {
                Program.Check("Human", true, sprites[("Human", true)]);
                Program.Check("Unknown", false, null);
            }
            LifecycleTests.Call(plugin, "Awake");
            if (plugin.Logger.Entries.Count != before) throw new Exception("Hot paths and repeated Awake must not spam logs");
        }
        finally { LifecycleTests.Call(plugin, "OnDestroy"); }
        if (!plugin.Logger.Entries.Any(e => e.StartsWith("DEBUG ") && e.Contains("cleanup complete")))
            throw new Exception("Successful cleanup needs a Debug completion diagnostic");
        var after = plugin.Logger.Entries.Count;
        LifecycleTests.Call(plugin, "OnDestroy");
        if (plugin.Logger.Entries.Count != after) throw new Exception("Repeated completed cleanup must stay silent");
        Console.WriteLine("PASS: logging levels, one full exception, path minimization and quiet hot paths");
    }
}
