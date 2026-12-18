#pragma warning disable CS0649
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using KingdomThreeIslands.Presenters;

namespace BepInEx.Logging
{
    internal class ManualLogSource { }
    internal enum LogLevel { Info }
}
namespace KingdomThreeIslands.Patches
{
    internal static class CampaignProbePatches
    {
        internal static long SelectionRevision;
        internal static void TryLog(object source, object level, string message) { }
    }
}
namespace KingdomThreeIslands.Core
{
    internal static class PluginInfo { internal const string PLUGIN_GUID = "test"; }
    internal static class MenuProbeSnapshot { internal static bool IsLauncherVisible(object a, object b) => true; }
    internal static class ProfileDrill
    {
        internal static bool PrivateIslandLauncher = true, AwaitingIslandChoice = true;
        internal static int Final;
        internal static FiveIslandCarousel.Selection? Pending;
        internal static bool ConfirmIslandChoice(BiomeSelect menu, FiveIslandCarousel.Selection choice,
            Func<FiveIslandCarousel.Selection?> read, bool final)
        {
            if (choice != read() || !AwaitingIslandChoice) return false;
            if (!final) { Pending = choice; return true; }
            if (Pending != choice) return false;
            Final++;
            AwaitingIslandChoice = false;
            return true;
        }
    }
}
namespace HarmonyLib
{
    internal static class AccessTools { public static MethodInfo? DeclaredMethod(Type t, string name) => t.GetMethod(name); }
    internal sealed class HarmonyMethod { public HarmonyMethod(Type t, string name) { } }
    internal sealed class Harmony(string id)
    {
        public string Id = id;
        public record PatchInfo(string owner);
        public PatchInfo[] Prefixes => [new(Id)];
        public static Harmony GetPatchInfo(MethodInfo target) => new("test.carousel");
        public void Patch(MethodInfo target, HarmonyMethod prefix) { }
        public void UnpatchSelf() { }
    }
}
namespace UnityEngine
{
    internal class Object
    {
        private static int next;
        public static IntPtr Next() => ++next;
        public IntPtr Pointer = Next();
        public static void Destroy(object value) { }
    }
    internal static class Application { internal static bool isFocused = true; }
    internal enum TextureFormat { RGBA32 }
    internal enum FilterMode { Point }
    internal enum SpriteMeshType { FullRect }
    internal record struct Vector2(float x, float y);
    internal record struct Rect(float x, float y, float width, float height);
    internal class Texture2D(int w,int h, TextureFormat f,bool m)
    {
        public int width = w, height = h;
        public FilterMode filterMode;
        public bool Valid => f == TextureFormat.RGBA32 && !m;
    }
    internal static class ImageConversion { public static bool LoadImage(Texture2D t, byte[] b, bool v) => t.Valid; }
    internal class Sprite { public static Sprite Create(params object[] args) => new(); }
    internal sealed class GameObject(string name)
    {
        public string Name = name;
        public int layer;
        public T AddComponent<T>() where T : new() => new();
        public void SetActive(bool value) { }
    }
    internal class RectTransform
    {
        public RectTransform? parent;
        public GameObject gameObject = new("rect");
        public Rect rect;
        public Vector2 sizeDelta;
        public void SetParent(RectTransform p, bool keep) => parent = p;
        public void SetAsLastSibling() { }
    }
}
namespace UnityEngine.UI { internal class Image { public Sprite? sprite; public bool preserveAspect, raycastTarget; } }
namespace Il2CppSystem.Collections.Generic
{
    internal class List<T> : global::System.Collections.Generic.List<T>
    {
        public IntPtr Pointer = UnityEngine.Object.Next();
    }
}
internal static class DifficultyData { public enum DifficultyLevel { Peaceful, Easy, Normal, Hard, Cursed } }
internal enum Side { Left, Right }
internal sealed class BiomeSelector : UnityEngine.Object
{
    public int biomeIndex;
    public RectTransform rectXForm = new();
    public object audioSource = new();
    public object? _biomeMaterial, _lockMaterial, materialCopy, overlayMaterial;
    public Image? _lockIcon;
    public List<Image>? _biomeImages;
    public void Init() { }
}
internal static class BiomeHolder { public const int OakAndBirchBiomeIndex = 0; }
internal class Loader { public static Loader _Inst = new(); public BiomeSelect _biomeSelect = new(); }
internal sealed class BiomeSelect : UnityEngine.Object
{
    public enum Screen { BiomeSelect, DifficultySelect, SkinSelect }
    public sealed record Difficulty(DifficultyData.DifficultyLevel DifficultyIndex);
    public Il2CppSystem.Collections.Generic.List<BiomeSelector> _filteredBiomeSelectors = new();
    public Il2CppSystem.Collections.Generic.List<Difficulty> _difficultySelectorsList = new();
    public List<object> _filteredSkinSelectors = [new()], _lockedSkinSelectors = [];
    public bool isActiveAndEnabled = true, IsShown = true, _pauseInput, _isChallenge, BiomeSelected, SkinSelected;
    public object _rootCanvasGroup = new();
    public RectTransform _biomeSelectScreen = new(), _biomeSelectorParent = new();
    public Screen _activeScreen;
    public float _targetBiomeX, _biomeSelectorWidth, _targetScreenY = 5, _screenScrollDist = 10;
    public int _selectedBiome, _activeSkinSelectorIndex, _activeBiomeSelectorIndex, _activeDifficultySelectorIndex = 2;
    public DifficultyData.DifficultyLevel _selectedDifficultyIndex = DifficultyData.DifficultyLevel.Normal;
    public void PopulateSkins() { }
    public void ChangeSelectedDifficulty(Side side, bool play)
    {
        var list = _difficultySelectorsList;
        if (side == Side.Right) { list.Add(list[0]); list.RemoveAt(0); }
        else { list.Insert(0, list[^1]); list.RemoveAt(list.Count - 1); }
        _selectedDifficultyIndex = list[2].DifficultyIndex;
    }
    public void MoveScreenVertical(int direction) { }
    public void ResetVariables() { }
    public void ShowBiomeSelect() { }
    public void OnDestroy() { }
}
