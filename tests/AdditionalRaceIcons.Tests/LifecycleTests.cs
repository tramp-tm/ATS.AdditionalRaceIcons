using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AdditionalRaceIcons;
using HarmonyLib;
using UnityEngine;

internal static class LifecycleTests
{
    private static readonly Dictionary<(string Race, bool IsMale), Sprite> Sprites =
        (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
            .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

    internal static void Call(Plugin plugin, string method)
    {
        typeof(Plugin).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, null);
    }

    internal static void Run()
    {
        var rules = (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        foreach (var file in rules.Values) File.WriteAllText(Path.Combine(Program.AssetsPath, file), "valid");
        Harmony.PatchCalls = 0;
        UnityEngine.Object.Destroyed.Clear();
        var plugin = new Plugin();
        Call(plugin, "Awake");
        var owned = Sprites.Values.SelectMany(s => new UnityEngine.Object[] { s, s.texture }).ToArray();
        Call(plugin, "Awake");
        if (Harmony.PatchCalls != 1 || UnityEngine.Object.Destroyed.Count != 0)
            throw new Exception("Repeated Awake must not reload resources or reinstall patches");
        var duplicate = new Plugin();
        Call(duplicate, "Awake");
        Call(duplicate, "OnDestroy");
        if (Harmony.PatchCalls != 1 || Sprites.Count != rules.Count || UnityEngine.Object.Destroyed.Count != 0)
            throw new Exception("Duplicate instance must not initialize or destroy owner resources");
        Call(plugin, "OnDestroy");
        if (Sprites.Count != 0 || owned.Any(o => UnityEngine.Object.Destroyed.Count(d => ReferenceEquals(d, o)) != 1))
            throw new Exception("OnDestroy must clear cache and release every owned sprite/texture exactly once");
        Program.Check("Human", true, null);
        Call(plugin, "OnDestroy");
        Call(plugin, "Awake");
        if (UnityEngine.Object.Destroyed.Count != owned.Length || Harmony.PatchCalls != 1)
            throw new Exception("Destroyed instance must not restart or release resources twice");
        var reloaded = new Plugin();
        Call(reloaded, "Awake");
        if (Sprites.Count != rules.Count || Harmony.PatchCalls != 2)
            throw new Exception("New instance must initialize after previous owner cleanup");
        Call(reloaded, "OnDestroy");
        Console.WriteLine("PASS: repeated Awake, duplicate instance, idempotent cleanup and new-instance reload");
        VerifyRollback();
        VerifyCleanupFailure();
        VerifyRejectedResourceCleanup();
        VerifyPatchOwnership();
    }

    private static void VerifyPatchOwnership()
    {
        foreach (var rollback in new[] { false, true })
        {
            var plugin = new Plugin();
            var patchCalls = Harmony.PatchCalls;
            var unpatchCalls = Harmony.UnpatchCalls;
            var destroyed = UnityEngine.Object.Destroyed.Count;
            var installedWithGuid = false;
            var inactiveBeforeUnpatch = false;
            Harmony.Owners.Add("foreign.mod");
            Harmony.ThrowOnPatch = rollback;
            Harmony.DuringPatch = () =>
            {
                var handle = (Harmony)typeof(Plugin).GetField("_harmony", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(plugin);
                installedWithGuid = handle != null && handle.Id == PluginInfo.PLUGIN_GUID
                    && Harmony.LastPatchedType == typeof(Plugin);
            };
            Harmony.DuringUnpatch = () =>
            {
                Program.Check("Human", true, null);
                inactiveBeforeUnpatch = Sprites.Count > 0 && UnityEngine.Object.Destroyed.Count == destroyed;
            };
            try
            {
                Call(plugin, "Awake");
                Call(plugin, "Awake");
                if (!rollback)
                {
                    Program.Check("Human", true, Sprites[("Human", true)]);
                    var duplicate = new Plugin();
                    Call(duplicate, "Awake");
                    Call(duplicate, "OnDestroy");
                    if (Harmony.UnpatchCalls != unpatchCalls)
                        throw new Exception("Rejected instance must not unpatch the active owner");
                }
                Call(plugin, "OnDestroy");
                Call(plugin, "OnDestroy");
                if (!installedWithGuid || !inactiveBeforeUnpatch || Harmony.PatchCalls != patchCalls + 1
                    || Harmony.UnpatchCalls != unpatchCalls + 1 || !Harmony.Owners.SetEquals(new[] { "foreign.mod" }))
                    throw new Exception("Owner ID, patch scope, cleanup ordering or exactly-once contract failed");
            }
            finally
            {
                Harmony.ThrowOnPatch = false;
                Harmony.DuringPatch = null;
                Harmony.DuringUnpatch = null;
                Call(plugin, "OnDestroy");
                Harmony.Owners.Remove("foreign.mod");
            }
        }
        Console.WriteLine("PASS: GUID-owned scoped patching; inactive before unpatch/resource disposal; own-only exactly-once cleanup and rollback");
    }

    private static void VerifyRollback()
    {
        Harmony.Owners.Add("foreign.mod");
        UnityEngine.Object.Destroyed.Clear();
        UnityEngine.Object[] owned = null;
        Harmony.DuringPatch = () =>
        {
            owned = Sprites.Values.SelectMany(s => new UnityEngine.Object[] { s, s.texture }).ToArray();
            Program.Check("Human", true, null);
        };
        Harmony.ThrowOnPatch = true;
        var failed = new Plugin();
        try { Call(failed, "Awake"); }
        finally { Harmony.ThrowOnPatch = false; Harmony.DuringPatch = null; }
        if (Sprites.Count != 0 || Harmony.Owners.Contains(PluginInfo.PLUGIN_GUID) || !Harmony.Owners.Contains("foreign.mod"))
            throw new Exception("Partial initialization must roll back only its own patches and clear the cache");
        if (owned == null || owned.Any(o => UnityEngine.Object.Destroyed.Count(d => ReferenceEquals(d, o)) != 1))
            throw new Exception("Failed initialization must release every loaded resource");
        if (failed.Logger.Entries.Any(e => e.Contains("is loaded!")) ||
            !failed.Logger.Entries.Any(e => e.StartsWith("FATAL ") && e.Contains("InvalidOperationException")))
            throw new Exception("Failed startup must log full error, not success");
        Program.Check("Human", true, null);
        var patchCalls = Harmony.PatchCalls;
        Call(failed, "Awake");
        Call(failed, "OnDestroy");
        if (Harmony.PatchCalls != patchCalls || UnityEngine.Object.Destroyed.Count != owned.Length)
            throw new Exception("Failed instance must neither retry automatically nor double-destroy");
        var recovered = new Plugin();
        Call(recovered, "Awake");
        if (Sprites.Count == 0) throw new Exception("Rollback must permit a new instance to initialize");
        Call(recovered, "OnDestroy");
        if (!Harmony.Owners.SetEquals(new[] { "foreign.mod" }))
            throw new Exception("Cleanup removed foreign patches or left owned patches");
        Harmony.Owners.Clear();
        Console.WriteLine("PASS: partial patch failure rolls back resources/own patches; callbacks inactive until ready");
    }

    private static void VerifyCleanupFailure()
    {
        foreach (var rollback in new[] { false, true })
        {
            UnityEngine.Object.Destroyed.Clear();
            UnityEngine.Object[] owned = null;
            Harmony.DuringPatch = () =>
            {
                owned = Sprites.Values.SelectMany(s => new UnityEngine.Object[] { s, s.texture }).ToArray();
                UnityEngine.Object.ThrowOnDestroy = owned[0];
            };
            Harmony.ThrowOnPatch = rollback;
            Harmony.ThrowOnUnpatch = true;
            var plugin = new Plugin();
            try
            {
                Call(plugin, "Awake");
                Harmony.ThrowOnPatch = false;
                Harmony.DuringPatch = null;
                if (!rollback) Call(plugin, "OnDestroy");
                if (Sprites.Count != 0 || UnityEngine.Object.Destroyed.Count != owned.Length - 1)
                    throw new Exception("Cleanup must continue after unpatch/destroy failure and clear cache");
                Program.Check("Human", true, null);
                if (!plugin.Logger.Entries.Any(e => e.Contains("Simulated unpatch failure")) ||
                    !plugin.Logger.Entries.Any(e => e.Contains("Simulated destroy failure")))
                    throw new Exception("Cleanup errors must be logged");
                var blocked = new Plugin();
                var calls = Harmony.PatchCalls;
                Call(blocked, "Awake");
                Call(blocked, "OnDestroy");
                if (Harmony.PatchCalls != calls) throw new Exception("Unfinished cleanup must block new activation");
            }
            finally
            {
                Harmony.ThrowOnPatch = false;
                Harmony.ThrowOnUnpatch = false;
                Harmony.DuringPatch = null;
                UnityEngine.Object.ThrowOnDestroy = null;
                Call(plugin, "OnDestroy");
            }
            if (Harmony.Owners.Count != 0 || owned.Any(o => UnityEngine.Object.Destroyed.Count(d => ReferenceEquals(d, o)) != 1))
                throw new Exception("Retried cleanup must release only pending patches/resources");
        }
        Console.WriteLine("PASS: cleanup failures remain inactive, continue releasing resources and allow safe retry");
    }

    private static void VerifyRejectedResourceCleanup()
    {
        var path = Path.Combine(Program.AssetsPath, "ats_beaver_f.png");
        File.WriteAllText(path, "cleanup-failure");
        var plugin = new Plugin();
        UnityEngine.Object failedResource = null;
        try
        {
            Call(plugin, "Awake");
            failedResource = UnityEngine.Object.ThrowOnDestroy;
            if (failedResource == null || Sprites.Count != 6 || Sprites.ContainsKey(("Beaver", false)))
                throw new Exception("Rejected resource cleanup failure must not stop loading other icons");
            Call(plugin, "OnDestroy");
        }
        finally
        {
            UnityEngine.Object.ThrowOnDestroy = null;
            Call(plugin, "OnDestroy");
            File.WriteAllText(path, "valid");
        }
        if (UnityEngine.Object.Destroyed.Count(o => ReferenceEquals(o, failedResource)) != 1)
            throw new Exception("Rejected resource must remain owned until successfully released");
        Console.WriteLine("PASS: rejected resource cleanup failure retains ownership without aborting other icons");
    }
}
