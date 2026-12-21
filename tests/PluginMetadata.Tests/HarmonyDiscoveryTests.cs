using System;
using System.Reflection;

internal static class HarmonyDiscoveryTests
{
    // Deliberately broken fixture proves that the actual library detects convention-based hooks.
    private class CollisionFixture
    {
        private void Cleanup() { }
    }

    internal static void Run(string harmonyPath, string linkedPluginPath)
    {
        var harmony = Assembly.LoadFrom(harmonyPath);
        var discover = harmony.GetType("HarmonyLib.PatchTools", true)
            .GetMethod("GetPatchMethod", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo Find(Type type, string name) => (MethodInfo)discover.Invoke(null,
            new object[] { type, "HarmonyLib.Harmony" + name });
        var collision = Find(typeof(CollisionFixture), "Cleanup");
        if (collision == null || collision.IsStatic) throw new Exception("Collision fixture was not discovered");
        try
        {
            collision.Invoke(null, Array.Empty<object>());
            throw new Exception("Instance hook unexpectedly accepted a null target");
        }
        catch (TargetException)
        {
            Console.WriteLine("PASS: real Harmony discovery reproduces the non-static Cleanup collision");
        }

        // The linked source has game doubles, but discovery runs in the real resolved Harmony DLL.
        var plugin = Assembly.LoadFrom(linkedPluginPath).GetType("AdditionalRaceIcons.Plugin", true);
        foreach (var name in new[] { "Prepare", "Cleanup", "TargetMethod", "TargetMethods" })
        {
            var method = Find(plugin, name);
            if (method != null)
                throw new Exception("Unintended Harmony auxiliary hook: " + method.DeclaringType.FullName + "." + method.Name);
        }
        Console.WriteLine("PASS: Plugin lifecycle helpers are not discovered as Harmony auxiliary hooks");
    }
}
