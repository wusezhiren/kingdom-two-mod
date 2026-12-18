using System.Globalization;
using KingdomThreeIslands.Adapters;
using UnityEngine.SceneManagement;
using Status = KingdomThreeIslands.Adapters.CampaignPlayerStatus.Snapshot;

const string noWallet = "金币 —  宝石 —";
const string noMount = "坐骑体力 —";
int checks = 0;
void Check(Player player, string wallet, string mount, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    CampaignPlayerStatus.MountSample previous = default;
    var actual = CampaignPlayerStatus.Read(player, ref previous);
    if (actual != new Status(wallet, mount))
        throw new InvalidOperationException($"HUD player status line {line}: {actual}");
    checks++;
}

Player Make(int coins, int gems, float stamina)
{
    var player = new Player();
    player._wallet_k__BackingField = new() { gameObject = player.gameObject, _playerRef = player,
        CoinsValue = coins, Gems = gems };
    player._steed = new() { _Rider_k__BackingField = player, Stamina = stamina, PuffThreshold = .3f };
    return player;
}

var p1 = Make(12, 3, 1.15f);
var p2 = Make(4, 1, .42f);
const string one = "金币 12  宝石 3", two = "金币 4  宝石 1";
var p1mount = p1._steed;
var p2mount = p2._steed;
Check(p1, one, "坐骑体力 100%");
Check(p2, two, "坐骑体力 42%");
p2mount.Stamina = .2f;
Check(p2, two, "坐骑体力 20%  体力低");
p2mount._puffActive = true;
Check(p2, two, "坐骑体力 20%  喘息");
p2mount._tiredTimer = 102;
Check(p2, two, "坐骑体力 20%  疲惫 2s");
UnityEngine.Time.time = 102;
Check(p2, two, "坐骑体力 20%  喘息");
UnityEngine.Time.time = 100;
Check(p1, one, "坐骑体力 100%");
p2mount._puffActive = false;
p2mount._tiredTimer = float.NaN;
p2mount.PuffThreshold = float.PositiveInfinity;
Check(p2, two, "坐骑体力 20%");
foreach (float bad in new[] { float.NaN, float.PositiveInfinity })
{
    p2mount.Stamina = bad;
    Check(p2, two, noMount);
}
p2mount.Stamina = -.001f;
Check(p2, two, "坐骑体力 0%");
p2mount.Stamina = .77f;
var culture = CultureInfo.CurrentCulture;
try
{
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
    Check(p2, two, "坐骑体力 77%");
}
finally { CultureInfo.CurrentCulture = culture; }
p1._steed = p2mount;
Check(p1, one, noMount);
Check(p2, two, "坐骑体力 77%");
p2mount._Rider_k__BackingField = p1;
p2._steed = p1mount;
p1mount._Rider_k__BackingField = p2;
Check(p1, one, "坐骑体力 77%");
Check(p2, two, "坐骑体力 100%");
p2._steed = null!;
Check(p2, two, "坐骑 无");
p2._steed = p1mount;
p1mount.ReadingStamina = () => p2._steed = null!;
Check(p2, two, noMount);
p1mount.ReadingStamina = null;
p2._steed = p1mount;
p1mount.isActiveAndEnabled = false;
Check(p2, two, noMount);
p1mount.isActiveAndEnabled = true;
p1mount.gameObject.scene = new(8, true, true);
Check(p2, two, noMount);
p1mount.gameObject.scene = new(7, true, true);
var mine = p2._wallet_k__BackingField;
p2._wallet_k__BackingField = p1._wallet_k__BackingField;
Check(p2, noWallet, "坐骑体力 100%");
p2._wallet_k__BackingField = mine;
var amounts = mine;
amounts.CoinsValue = 0;
amounts.Gems = 0;
Check(p2, "金币 0  宝石 0", "坐骑体力 100%");
amounts.Gems = -1;
Check(p2, noWallet, "坐骑体力 100%");
amounts.Gems = 1;
amounts._playerRef = p1;
Check(p2, noWallet, "坐骑体力 100%");
amounts._playerRef = null;
Check(p2, "金币 0  宝石 1", "坐骑体力 100%");
amounts._playerRef = p2;
amounts.ReadingCoins = () => throw new InvalidOperationException();
Check(p2, noWallet, "坐骑体力 100%");
amounts.ReadingCoins = () => p2._wallet_k__BackingField = new() { _playerRef = p2, CoinsValue = 1000 };
Check(p2, noWallet, "坐骑体力 100%");
p2._wallet_k__BackingField = mine;
amounts.ReadingCoins = () => SceneManager.Active = new(7, false, true);
Check(p2, noWallet, noMount);
SceneManager.Active = new(7, true, true);
amounts.ReadingCoins = () => SceneManager.Active = new(9, true, true);
Check(p2, noWallet, noMount);
SceneManager.Active = new(7, true, true);
amounts.ReadingCoins = null;
p2.isActiveAndEnabled = false;
Check(p2, noWallet, noMount);
Check(p1, one, "坐骑体力 77%");
var rejoined = Make(2, 0, .5f);
Check(rejoined, "金币 2  宝石 0", "坐骑体力 50%");
Check(null!, noWallet, noMount);
var runner = Make(1, 2, .5f);
var partner = Make(3, 4, .2f);
CampaignPlayerStatus.MountSample runnerLast = default, partnerLast = default;
void Mount(Player? player, ref CampaignPlayerStatus.MountSample previous, string expected)
{
    if (CampaignPlayerStatus.Read(player, ref previous).Mount != expected)
        throw new InvalidOperationException($"Expected mount status {expected}");
    checks++;
}
Mount(runner, ref runnerLast, "坐骑体力 50%");
Mount(partner, ref partnerLast, "坐骑体力 20%  体力低");
runner._steed.Stamina = .31f;
partner._steed.Stamina = .27f;
Mount(runner, ref runnerLast, "坐骑体力 31%");
Mount(partner, ref partnerLast, "坐骑体力 27%  恢复中");
partner._steed.Stamina = .35f;
partner._steed._puffActive = true;
Mount(partner, ref partnerLast, "坐骑体力 35%  恢复中");
partner._steed.Stamina = 0f;
partner._steed._tiredTimer = 103f;
Mount(partner, ref partnerLast, "坐骑体力 0%  疲惫 3s");
UnityEngine.Time.time = 102.5f;
partner._steed.Stamina = .19f;
Mount(partner, ref partnerLast, "坐骑体力 19%  疲惫 1s");
UnityEngine.Time.time = 103f;
partner._steed.Stamina = .28f;
Mount(partner, ref partnerLast, "坐骑体力 28%  恢复中");
UnityEngine.Time.time = 104f;
partner._steed.Stamina = 1f;
partner._steed._puffActive = false;
Mount(partner, ref partnerLast, "坐骑体力 100%");
Mount(null, ref partnerLast, noMount);
partner._steed._puffActive = false;
partner._steed.Stamina = .7f;
Mount(partner, ref partnerLast, "坐骑体力 70%");
var mountBeforeDismount = runner._steed;
runner._steed = null!;
Mount(runner, ref runnerLast, "坐骑 无");
runner._steed = mountBeforeDismount;
Mount(runner, ref runnerLast, "坐骑体力 31%");
runner._steed = new() { _Rider_k__BackingField = runner, Stamina = 1.15f };
Mount(runner, ref runnerLast, "坐骑体力 100%");
Mount(runner, ref partnerLast, "坐骑体力 100%");
Console.WriteLine($"PASS {checks} HUD player status checks, split identity, currency, mounted stamina and transitions");
