using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Adapters;

internal static class CampaignPlayerStatus
{
    internal readonly record struct Snapshot(string Wallet, string Mount);
    internal readonly record struct MountSample(int Scene, IntPtr Player, IntPtr Steed, float Stamina);

    private const string MountUnknown = "坐骑体力 —";
    private static readonly Snapshot Unknown = new(CampaignWalletStatus.Unknown, MountUnknown);

    internal static Snapshot Read(Player? player, ref MountSample previous)
    {
        var last = previous;
        previous = default;
        try
        {
            var active = SceneManager.GetActiveScene();
            int scene = active.handle;
            if (scene == 0 || !active.IsValid() || !active.isLoaded || player == null || !Live(player, scene)) return Unknown;
            string wallet = CampaignWalletStatus.Read(player, scene);
            string mount = ReadMount(player, scene, last, out var sample);
            var current = SceneManager.GetActiveScene();
            if (current.handle != scene || !current.IsValid() || !current.isLoaded || !Live(player, scene)) return Unknown;
            previous = sample;
            return new(wallet, mount);
        }
        catch (Exception) { return Unknown; }
    }

    private static bool Live(Behaviour component, int scene) => component != null && component.isActiveAndEnabled &&
        component.gameObject.activeInHierarchy && component.gameObject.scene.handle == scene;

    private static string ReadMount(Player player, int scene, MountSample last, out MountSample sample)
    {
        sample = default;
        try
        {
            var steed = player._steed;
            if (steed == null) return "坐骑 无";
            bool Bound() => Live(steed, scene) && steed._Rider_k__BackingField == player && player._steed == steed;
            if (!Bound()) return MountUnknown;
            float stamina = steed._Stamina_k__BackingField;
            float tiredTimer = steed._tiredTimer;
            float now = Time.time;
            float threshold = steed.PuffThreshold;
            bool puff = steed._puffActive;
            if (!Bound() || !float.IsFinite(stamina) ||
                player.Pointer == IntPtr.Zero || steed.Pointer == IntPtr.Zero) return MountUnknown;
            stamina = Math.Clamp(stamina, 0f, 1f);
            sample = new(scene, player.Pointer, steed.Pointer, stamina);
            bool increasing = last.Scene == scene && last.Player == sample.Player && last.Steed == sample.Steed &&
                stamina > last.Stamina + .0005f;
            // Exhaustion blocks sprint until the deadline. Stamina and the
            // puff animation can already be changing while the timer runs.
            string state = float.IsFinite(now) && float.IsFinite(tiredTimer) && tiredTimer > now
                ? $"  疲惫 {Math.Ceiling(tiredTimer - (double)now):0}s"
                : increasing && stamina < 1f ? "  恢复中" :
                puff ? "  喘息" : float.IsFinite(threshold) && threshold > 0 && stamina <= threshold ? "  体力低" : "";
            int percent = (int)MathF.Round(stamina * 100f);
            return $"坐骑体力 {percent}%{state}";
        }
        catch (Exception) { return MountUnknown; }
    }
}
