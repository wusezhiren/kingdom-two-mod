namespace KingdomThreeIslands.Adapters;

internal static class CampaignWalletStatus
{
    internal const string Unknown = "金币 —  宝石 —";

    internal static string Read(Player player, int scene)
    {
        try
        {
            var wallet = player._wallet_k__BackingField;
            bool Bound()
            {
                if (wallet == null || player == null || !player.isActiveAndEnabled ||
                    !wallet.isActiveAndEnabled || wallet.gameObject.scene.handle != scene ||
                    player.gameObject.scene.handle != scene || player._wallet_k__BackingField != wallet)
                    return false;
                var owner = wallet._playerRef;
                return owner == null ? wallet.gameObject == player.gameObject : owner == player;
            }
            if (!Bound()) return Unknown;
            // The generated CurrencyMap<int> member wrappers don't return reliable
            // values. Read the concrete native getters used by the player instead.
            int coins = wallet.Coins, gems = wallet.Gems;
            return coins >= 0 && gems >= 0 && Bound() ? $"金币 {coins}  宝石 {gems}" : Unknown;
        }
        catch (Exception) { return Unknown; }
    }
}
