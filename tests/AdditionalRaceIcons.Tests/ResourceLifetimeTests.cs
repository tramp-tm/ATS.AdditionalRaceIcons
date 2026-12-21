using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AdditionalRaceIcons;
using Eremite.Characters.Villagers;
using UnityEngine;

internal static class ResourceLifetimeTests
{
    internal static void Run()
    {
        var rules = (Dictionary<(string Race, bool IsMale), string>)typeof(Plugin)
            .GetField("IconFiles", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var sprites = (Dictionary<(string Race, bool IsMale), Sprite>)typeof(Plugin)
            .GetField("Sprites", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        foreach (var file in rules.Values) File.WriteAllText(Path.Combine(Program.AssetsPath, file), "valid");
        foreach (var mode in new[] { "destroyed-texture", "destroyed-sprite", "missing-texture" })
        {
            var plugin = new Plugin();
            LifecycleTests.Call(plugin, "Awake");
            var owned = ((List<UnityEngine.Object>)typeof(Plugin)
                .GetField("_ownedResources", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(plugin)).ToArray();
            var foreignTexture = new Texture2D(255, 255, TextureFormat.RGBA32, false);
            var foreignSprite = new Sprite { texture = foreignTexture };
            try
            {
                var replacement = sprites[("Human", true)];
                var texture = replacement.texture;
                var textureCount = Texture2D.CreatedCount;
                var spriteCount = Sprite.CreatedCount;
                // Different villager instances reuse plugin resources; no scene events are simulated here.
                for (var i = 0; i < 50; i++)
                {
                    var villager = new Villager();
                    villager.raceModel.name = "Human";
                    villager.raceModel.roundIcon = foreignSprite;
                    villager.state.isMale = true;
                    var args = new object[] { villager, foreignSprite };
                    typeof(Plugin).GetMethod("Villager_GetRoundIcon_Postfix", BindingFlags.NonPublic | BindingFlags.Static)
                        .Invoke(null, args);
                    if (!ReferenceEquals(args[1], replacement)) throw new Exception("Cached sprite not reused");
                }
                LifecycleTests.Call(plugin, "Awake");
                if (Texture2D.CreatedCount != textureCount || Sprite.CreatedCount != spriteCount)
                    throw new Exception("Repeated access/Awake allocated Unity resources");
                if (mode == "destroyed-texture") UnityEngine.Object.Destroy(texture);
                else if (mode == "destroyed-sprite") UnityEngine.Object.Destroy(replacement);
                else replacement.texture = null;
                if (mode == "destroyed-texture" && (ReferenceEquals(texture, null) || texture != null))
                    throw new Exception("Test double must distinguish CLR references from Unity null");
                Program.Check("Human", true, null);
                if (sprites.ContainsKey(("Human", true))) throw new Exception("Stale sprite cache entry retained");
                Program.Check("Beaver", false, sprites[("Beaver", false)]);
                // Ownership must not be inferred from a sprite texture that another caller changed.
                sprites[("Beaver", false)].texture = foreignTexture;
            }
            finally
            {
                LifecycleTests.Call(plugin, "OnDestroy");
            }
            if (sprites.Count != 0 || owned.Any(o => UnityEngine.Object.Destroyed.Count(d => ReferenceEquals(d, o)) != 1))
                throw new Exception("Cleanup must release original owned resources once, even after cache eviction");
            if (mode == "missing-texture")
                for (var i = 0; i < owned.Length; i += 2)
                    if (UnityEngine.Object.Destroyed.IndexOf(owned[i + 1]) >= UnityEngine.Object.Destroyed.IndexOf(owned[i]))
                        throw new Exception("Owned sprites must be released before their original textures");
            if (foreignSprite == null || foreignTexture == null)
                throw new Exception("Cleanup destroyed a foreign resource");
            var count = UnityEngine.Object.Destroyed.Count;
            LifecycleTests.Call(plugin, "OnDestroy");
            if (UnityEngine.Object.Destroyed.Count != count) throw new Exception("Cleanup is not idempotent");
        }
        Console.WriteLine("PASS: cached resource reuse, Unity-null sprite/texture eviction, original ownership and foreign-resource preservation");
    }
}
