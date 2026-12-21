// Minimal dependency doubles: these tests do not exercise Unity or Harmony runtime behavior.
namespace UnityEngine
{
    public class Object
    {
        public static readonly System.Collections.Generic.List<Object> Destroyed = new System.Collections.Generic.List<Object>();
        public static Object ThrowOnDestroy;
        // Model completed native destruction, not Unity deferred end-of-frame timing.
        private bool _destroyed;
        public static bool operator ==(Object left, Object right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (ReferenceEquals(left, null)) return right._destroyed;
            if (ReferenceEquals(right, null)) return left._destroyed;
            return false;
        }
        public static bool operator !=(Object left, Object right) => !(left == right);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, ThrowOnDestroy)) throw new System.InvalidOperationException("Simulated destroy failure");
            Destroyed.Add(value);
            value._destroyed = true;
        }
    }
    public enum TextureFormat { RGBA32 }
    public class Texture2D : Object
    {
        public static int CreatedCount;
        public string name;
        public int width;
        public int height;
        public string Mode;
        public Texture2D(int width, int height, TextureFormat format, bool mipChain)
        { CreatedCount++; this.width = width; this.height = height; }
        public bool LoadImage(byte[] bytes)
        {
            Mode = System.Text.Encoding.UTF8.GetString(bytes);
            if (Mode == "cleanup-failure") { Object.ThrowOnDestroy = this; return false; }
            if (Mode == "throw") throw new System.IO.IOException("Simulated decode failure");
            if (Mode == "corrupt") return false;
            width = Mode == "wide" ? 256 : 255;
            height = Mode == "short" ? 254 : 255;
            return true;
        }
    }
    public class Sprite : Object
    {
        public static int CreatedCount;
        public Sprite() { CreatedCount++; }
        public string name;
        public Texture2D texture;
    }
}
namespace BepInEx
{
    public class BepInPlugin : System.Attribute
    {
        public BepInPlugin(string guid, string name, string version) { }
    }
    // Compilation double only; real dependency metadata is checked by PluginMetadata.Tests.
    public class BepInDependency : System.Attribute
    {
        public BepInDependency(string guid, string minimumVersion) { }
    }
    public class BaseUnityPlugin { public TestLogger Logger = new TestLogger(); }
    public static class Paths { public static string PluginPath; }
    public class TestLogger
    {
        public readonly System.Collections.Generic.List<string> Entries = new System.Collections.Generic.List<string>();
        public void LogDebug(object value) { Entries.Add("DEBUG " + value); }
        public void LogInfo(object value) { Entries.Add("INFO " + value); }
        public void LogWarning(object value) { Entries.Add("WARN " + value); }
        public void LogError(object value) { Entries.Add("ERROR " + value); }
        public void LogFatal(object value) { Entries.Add("FATAL " + value); }
    }
}
namespace HarmonyLib
{
    public class Harmony
    {
        public static int PatchCalls;
        public static int UnpatchCalls;
        public static System.Type LastPatchedType;
        public readonly string Id;
        public static bool ThrowOnPatch;
        public static bool ThrowOnUnpatch;
        public static System.Action DuringPatch;
        public static System.Action DuringUnpatch;
        public static readonly System.Collections.Generic.HashSet<string> Owners = new System.Collections.Generic.HashSet<string>();
        public Harmony(string id) { Id = id; }
        public void PatchAll(System.Type type)
        {
            PatchCalls++;
            LastPatchedType = type;
            Owners.Add(Id);
            DuringPatch?.Invoke();
            if (ThrowOnPatch) throw new System.InvalidOperationException("Simulated partial patch failure");
        }
        public void UnpatchSelf()
        {
            UnpatchCalls++;
            DuringUnpatch?.Invoke();
            if (ThrowOnUnpatch) throw new System.InvalidOperationException("Simulated unpatch failure");
            Owners.Remove(Id);
        }
    }
    public class HarmonyPatch : System.Attribute
    {
        public HarmonyPatch(System.Type type, string method) { }
    }
    public class HarmonyPostfix : System.Attribute { }
}
namespace ATS_API.Helpers
{
    public static class TextureHelper
    {
        public enum SpriteType { RaceIcon }
        public static UnityEngine.Sprite ConvertTexture(this UnityEngine.Texture2D texture, SpriteType type)
        {
            if (texture.Mode == "sprite-throw") throw new System.InvalidOperationException("Simulated sprite failure");
            if (texture.Mode == "sprite-null") return null;
            return new UnityEngine.Sprite { name = texture.name, texture = texture.Mode == "texture-null" ? null : texture };
        }
    }
}
namespace Eremite.Characters.Villagers
{
    public class RaceModel : UnityEngine.Object { public string name; public UnityEngine.Sprite roundIcon; }
    public class VillagerState { public bool isMale; }
    public class Villager : UnityEngine.Object
    {
        public RaceModel raceModel = new RaceModel();
        public VillagerState state = new VillagerState();
        public UnityEngine.Sprite GetRoundIcon() => raceModel.roundIcon;
    }
}
namespace Eremite.Characters.UI
{
    public class Icon : UnityEngine.Object { public UnityEngine.Sprite sprite; }
    public class VillagerPanel : UnityEngine.Object
    {
        public static Eremite.Characters.Villagers.Villager current;
        public Icon raceIcon = new Icon();
        public void SetUpMainPanel() { }
    }
}
namespace Eremite.Buildings.UI
{
    public class HouseResidentButton : UnityEngine.Object
    {
        public bool isLocked;
        public Eremite.Characters.Villagers.Villager villager;
        public Eremite.Characters.UI.Icon raceIcon = new Eremite.Characters.UI.Icon();
        public void SetUpIcon() { }
    }
}
namespace AdditionalRaceIcons
{
    public static class PluginInfo
    {
        public const string PLUGIN_GUID = "test";
        public const string PLUGIN_NAME = "test";
        public const string PLUGIN_VERSION = "test";
    }
}
