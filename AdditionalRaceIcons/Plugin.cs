using System;
using System.Collections.Generic;
using System.IO;
using ATS_API.Helpers;
using BepInEx;
using Eremite.Buildings.UI;
using Eremite.Characters.UI;
using Eremite.Characters.Villagers;
using HarmonyLib;
using UnityEngine;

namespace AdditionalRaceIcons
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    // The minimum-version overload is a hard dependency in BepInEx 5.
    [BepInDependency("API", "3.5.0")]
    public class Plugin : BaseUnityPlugin
    {
        private Harmony _harmony;
        private bool _initializationStarted;
        private bool _destroyed;
        private bool _ownsResources;
        private static bool _hasOwner;
        private static bool _isActive;
        private readonly List<UnityEngine.Object> _ownedResources = new List<UnityEngine.Object>();

        // Collection initialization uses Add: duplicate (Race, IsMale) rules fail immediately.
        private static readonly Dictionary<(string Race, bool IsMale), string> IconFiles =
            new Dictionary<(string Race, bool IsMale), string>
            {
                { ("Beaver", false), "ats_beaver_f.png" },
                { ("Foxes", false), "ats_fox.png" },
                { ("Frog", false), "ats_frog_f.png" },
                { ("Human", true), "ats_human_m.png" },
                { ("Lizard", false), "ats_lizard_f.png" },
                { ("Harpy", true), "ats_harpy_m.png" },
                { ("Bat", true), "ats_bat_m.png" }
            };

        private static readonly Dictionary<(string Race, bool IsMale), Sprite> Sprites =
            new Dictionary<(string Race, bool IsMale), Sprite>();

        private void Awake()
        {
            if (_initializationStarted || _destroyed) return;
            _initializationStarted = true;
            if (_hasOwner)
            {
                Logger.LogWarning("Another plugin instance already owns the icon cache; skipping initialization.");
                return;
            }

            // Unity lifecycle callbacks run on the main thread. A rejected instance cannot clean up the owner.
            _hasOwner = true;
            _ownsResources = true;
            Logger.LogInfo($"Plugin {PluginInfo.PLUGIN_GUID} is loading...");

            try
            {
                LoadIcons();

                if (Sprites.Count == 0)
                {
                    Logger.LogWarning("No valid icons loaded; Harmony patches are disabled.");
                    ReleasePluginResources();
                    return;
                }

                // Retain the handle before patching so even a partial PatchAll failure can be rolled back.
                _harmony = new Harmony(PluginInfo.PLUGIN_GUID);
                Logger.LogDebug($"Installing Harmony patches: owner={PluginInfo.PLUGIN_GUID}");
                _harmony.PatchAll(typeof(Plugin));
                _isActive = true;

                Logger.LogInfo($"Plugin {PluginInfo.PLUGIN_GUID} is loaded!");
            }
            catch (Exception e)
            {
                Logger.LogFatal($"Plugin initialization failed: {e}");
                ReleasePluginResources();
            }
        }

        private void OnDestroy()
        {
            _destroyed = true;
            ReleasePluginResources();
        }

        // Avoid Harmony convention names (Cleanup, Prepare, TargetMethod, TargetMethods) in this patch container.
        private void ReleasePluginResources()
        {
            if (!_ownsResources) return;
            Logger.LogDebug(
                $"Releasing plugin resources: remaining={_ownedResources.Count}, patchesPending={_harmony != null}");
            _isActive = false;
            if (_harmony != null)
            {
                try
                {
                    _harmony.UnpatchSelf();
                    _harmony = null;
                }
                catch (Exception e)
                {
                    Logger.LogError($"Failed to remove plugin patches: {e}");
                }
            }

            Sprites.Clear();
            // Reverse allocation order: sprites before their textures. Never infer ownership from sprite.texture.
            for (var i = _ownedResources.Count - 1; i >= 0; i--)
                ReleaseResource(_ownedResources[i]);
            // Keep ownership on failure: OnDestroy may retry, but a new instance must not reactivate old patches.
            if (_harmony == null && _ownedResources.Count == 0)
            {
                _ownsResources = false;
                _hasOwner = false;
                Logger.LogDebug("Plugin cleanup complete.");
            }
        }

        private void ReleaseResource(UnityEngine.Object resource)
        {
            try
            {
                if (resource != null) UnityEngine.Object.Destroy(resource);
                _ownedResources.Remove(resource);
            }
            catch (Exception e)
            {
                Logger.LogError($"Failed to release plugin resource: {e}");
            }
        }

        private void LoadIcons()
        {
            var loaded = 0;
            foreach (var item in IconFiles)
            {
                Texture2D texture = null;
                Sprite sprite = null;
                var cached = false;
                try
                {
                    var path = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "Assets",
                        item.Value);
                    if (!File.Exists(path))
                    {
                        Logger.LogWarning($"Icon file not found in DLL-adjacent Assets: {item.Value} for {item.Key}");
                        continue;
                    }

                    var bytes = File.ReadAllBytes(path);
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    _ownedResources.Add(texture);
                    if (!texture.LoadImage(bytes))
                    {
                        Logger.LogError($"Failed to decode icon {item.Value} for {item.Key}");
                        continue;
                    }

                    if (texture.width != 255 || texture.height != 255)
                    {
                        Logger.LogWarning(
                            $"Invalid icon size for {item.Value}: {texture.width}x{texture.height}; expected 255x255");
                        continue;
                    }

                    texture.name = Path.GetFileNameWithoutExtension(item.Value);
                    sprite = texture.ConvertTexture(TextureHelper.SpriteType.RaceIcon);
                    if (sprite != null) _ownedResources.Add(sprite);
                    if (sprite == null || sprite.texture == null)
                    {
                        Logger.LogError($"Failed to create a valid sprite for {item.Value}");
                        continue;
                    }

                    Sprites.Add(item.Key, sprite);
                    cached = true;
                    loaded++;
                }
                catch (Exception e)
                {
                    Logger.LogError($"Failed to load icon {item.Value} for {item.Key}: {e}");
                }
                finally
                {
                    if (!cached)
                    {
                        ReleaseResource(sprite);
                        ReleaseResource(texture);
                    }
                }
            }

            Logger.LogInfo(
                $"Icon loading complete: loaded={loaded}, skipped={IconFiles.Count - loaded}, total={IconFiles.Count}");
        }

        private static bool TryGetReplacementIcon(Villager villager, out Sprite icon)
        {
            // Missing prerequisites must leave the original game/earlier-mod icon untouched.
            if (!_isActive || villager == null || villager.raceModel == null || villager.state == null)
            {
                icon = null;
                return false;
            }

            var key = (villager.raceModel.name, villager.state.isMale);
            if (Sprites.TryGetValue(key, out icon) && icon != null && icon.texture != null) return true;

            // Drop stale lookup references, but keep ownership until lifecycle cleanup.
            Sprites.Remove(key);
            icon = null;
            return false;
        }

        [HarmonyPatch(typeof(VillagerPanel), nameof(VillagerPanel.SetUpMainPanel))]
        [HarmonyPostfix]
        private static void VillagerPanel_SetUpMainPanel_Postfix(VillagerPanel __instance)
        {
            if (__instance == null || __instance.raceIcon == null) return;
            if (TryGetReplacementIcon(VillagerPanel.current, out var icon))
            {
                __instance.raceIcon.sprite = icon;
            }
        }

        [HarmonyPatch(typeof(HouseResidentButton), nameof(HouseResidentButton.SetUpIcon))]
        [HarmonyPostfix]
        private static void HouseResidentButton_SetUpIcon_Postfix(HouseResidentButton __instance)
        {
            if (__instance == null || __instance.raceIcon == null) return;
            if (__instance.isLocked)
            {
                return;
            }

            if (__instance.villager != null)
            {
                if (TryGetReplacementIcon(__instance.villager, out var icon))
                {
                    __instance.raceIcon.sprite = icon;
                }
            }
        }

        [HarmonyPatch(typeof(Villager), nameof(Villager.GetRoundIcon))]
        [HarmonyPostfix]
        private static void Villager_GetRoundIcon_Postfix(Villager __instance, ref Sprite __result)
        {
            if (TryGetReplacementIcon(__instance, out var icon))
            {
                __result = icon;
            }
        }
    }
}