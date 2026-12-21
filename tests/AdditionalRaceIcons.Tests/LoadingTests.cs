using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AdditionalRaceIcons;
using UnityEngine;

internal static class LoadingTests
{
    private static Plugin _current;
    private static readonly Dictionary<(string Race, bool IsMale), Sprite> Sprites =
        (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
            .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
    private static readonly Dictionary<(string Race, bool IsMale), string> Rules =
        (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

    public static void Run()
    {
        ResetFiles();
        File.WriteAllText(Path.Combine(Program.AssetsPath, "ats_beaver_f.png"), "throw");
        Start();
        if (Sprites.Count != Rules.Count - 1 || Sprites.ContainsKey(("Beaver", false)))
            throw new Exception("A failed file must not prevent other icons from loading.");
        Console.WriteLine("PASS: per-file exception does not abort icon loading");
        foreach (var mode in new[] { "missing", "corrupt", "wide", "short", "sprite-null", "sprite-throw", "texture-null" })
        {
            ResetFiles();
            var path = Path.Combine(Program.AssetsPath, "ats_beaver_f.png");
            if (mode == "missing") File.Delete(path);
            else File.WriteAllText(path, mode);
            UnityEngine.Object.Destroyed.Clear();
            var plugin = Start();
            if (Sprites.Count != Rules.Count - 1 || Sprites.ContainsKey(("Beaver", false)))
                throw new Exception("Invalid resource was cached or interrupted loading: " + mode);
            if (!plugin.Logger.Entries.Exists(e => e.Contains("ats_beaver_f.png")))
                throw new Exception("Missing diagnostic for " + mode);
            var level = mode == "missing" || mode == "wide" || mode == "short" ? "WARN " : "ERROR ";
            if (!plugin.Logger.Entries.Exists(e => e.StartsWith(level) && e.Contains("ats_beaver_f.png")))
                throw new Exception("Wrong diagnostic severity for " + mode);
            if (!plugin.Logger.Entries.Exists(e => e.Contains("loaded=6, skipped=1, total=7")))
                throw new Exception("Missing loading summary for " + mode);
            if (mode != "missing" && UnityEngine.Object.Destroyed.Count == 0)
                throw new Exception("Rejected texture was not released: " + mode);
            foreach (var sprite in Sprites.Values)
                if (UnityEngine.Object.Destroyed.Contains(sprite) || UnityEngine.Object.Destroyed.Contains(sprite.texture))
                    throw new Exception("A successfully cached resource was destroyed.");
            Program.Check("Beaver", false, null);
            if (HarmonyLib.Harmony.PatchCalls != 1)
                throw new Exception("Partial loading must still activate patches.");
        }
        Console.WriteLine("PASS: missing/corrupt/wrong-sized resources and invalid sprites are skipped with diagnostics and cleanup");
        foreach (var missing in new[] { true, false })
        {
            ResetFiles();
            foreach (var filename in Rules.Values)
            {
                var path = Path.Combine(Program.AssetsPath, filename);
                if (missing) File.Delete(path);
                else File.WriteAllText(path, "corrupt");
            }
            var plugin = Start();
            if (Sprites.Count != 0 || HarmonyLib.Harmony.PatchCalls != 0)
                throw new Exception("No valid icons: Harmony must not be activated.");
            if (plugin.Logger.Entries.Exists(e => e.Contains("is loaded!")))
                throw new Exception("No valid icons: success must not be logged.");
            if (!plugin.Logger.Entries.Exists(e => e.Contains("loaded=0, skipped=7, total=7")))
                throw new Exception("Missing zero-resource summary.");
        }
        ResetFiles();
        var full = Start();
        if (Sprites.Count != Rules.Count || HarmonyLib.Harmony.PatchCalls != 1)
            throw new Exception("All valid files must load and enable patches.");
        if (!full.Logger.Entries.Exists(e => e.Contains("loaded=7, skipped=0, total=7")))
            throw new Exception("Missing successful loading summary.");
        Console.WriteLine("PASS: all-valid loading enables Harmony; all-missing/all-corrupt loading leaves Harmony inactive");
        Directory.Delete(Program.AssetsPath, true);
        var absentDirectory = Start();
        if (Sprites.Count != 0 || HarmonyLib.Harmony.PatchCalls != 0)
            throw new Exception("Missing adjacent Assets directory must not load other mod resources.");
        Directory.CreateDirectory(Program.AssetsPath);
        Console.WriteLine("PASS: only DLL-adjacent Assets are used, independent of current directory and other mods");
        LifecycleTests.Call(_current, "OnDestroy");
        _current = null;
        ResetFiles();
    }

    private static Plugin Start()
    {
        if (_current != null) LifecycleTests.Call(_current, "OnDestroy");
        HarmonyLib.Harmony.PatchCalls = 0;
        var plugin = new Plugin();
        _current = plugin;
        typeof(Plugin).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, null);
        return plugin;
    }

    private static void ResetFiles()
    {
        foreach (var filename in Rules.Values)
        {
            File.WriteAllText(Path.Combine(Program.AssetsPath, filename), "valid");
            // Valid names in an unrelated plugin/CWD must never mask a missing or invalid local icon.
            File.WriteAllText(Path.Combine(BepInEx.Paths.PluginPath, filename), "valid");
        }
    }
}
