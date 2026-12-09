using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Rulers;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using ItemType = ItemOfPower.ItemType;
using ItemAbility = Rulers.ItemBasedRulerAbility;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// Opt-in behavioral probe for the two systems that cannot be covered by the read-only
/// interaction scan: ruler abilities after a ruler swap, and every artifact's activation.
/// It only runs when SandboxPaySelfTest is enabled, after the payment cycle has finished.
/// </summary>
internal static class SandboxFeatureSelfTest
{
    private enum Phase { Idle, Abilities, Artifacts, Done }

    private const float SceneDelaySeconds = 45f;
    private const float StepSeconds = 1.1f;
    private const float ObserveSeconds = 1.6f;
    private const float TestCooldownSeconds = 6f;
    private const float StartupWatchSeconds = 3.8f;

    private static readonly MonarchType[] Models = { MonarchType.Miriam, MonarchType.Gebel, MonarchType.Zangetsu };

    private static int _sceneHandle = int.MinValue;
    private static float _sceneEnteredAt;
    private static float _nextAt;
    private static bool _started;
    private static bool _finished;
    private static Phase _phase;
    private static int _playerIndex;
    private static int _abilityStage;
    private static Player? _player;
    private static RulerAbility? _ability;
    private static MonarchType _originalModel;
    private static float _originalCooldown;
    private static float _firstCastAt;
    private static float _firstCastRealtime;
    private static float _firstNext;
    private static float _secondCastAt;
    private static float _secondNext;
    private static bool _startupCleared;
    private static int _abilityPass;
    private static int _abilityFail;
    private static int _itemIndex;
    private static int _artifactPass;
    private static int _artifactFail;
    private static ItemAbility? _artifactHost;
    private static ItemType _originalItem;
    private static bool _artifactObserving;

    internal static void Tick()
    {
        if (!RuntimeServices.IsInGameplay || !ClassicBlockInjector.IsSandboxIsland(0) ||
            RuntimeServices.Config?.SandboxPaySelfTest.Value != true)
        {
            Reset(int.MinValue);
            return;
        }

        var scene = SceneManager.GetActiveScene().handle;
        if (scene != _sceneHandle)
        {
            Reset(scene);
            _sceneEnteredAt = Time.realtimeSinceStartup;
            _nextAt = _sceneEnteredAt + SceneDelaySeconds;
        }

        if (_finished || SceneManager.GetActiveScene().handle != _sceneHandle) return;
        if (!_started)
        {
            if (Time.realtimeSinceStartup < _nextAt) return;
            if (SandboxPaySelfTest.IsRunning) return;
            if (!InteropAccessor.IsAlive(AbilityPatches.FindPlayerOne())) return;
            _started = true;
            _phase = Phase.Abilities;
            BeginPlayer();
            return;
        }

        if (Time.realtimeSinceStartup < _nextAt) return;
        if (_phase == Phase.Abilities) StepAbility();
        else if (_phase == Phase.Artifacts) StepArtifact();
    }

    private static void BeginPlayer()
    {
        _player = _playerIndex == 0 ? AbilityPatches.FindPlayerOne() : AbilityPatches.FindPlayerTwo();
        if (!InteropAccessor.IsAlive(_player) || !_player!.gameObject.activeInHierarchy)
        {
            RuntimeServices.Log?.LogInfo($"[FeatureSelfTest] ability skip player=P{_playerIndex + 1} reason=missing");
            NextPlayer();
            return;
        }

        _originalModel = _player.model;
        _ability = FindAbility(_player);
        if (!InteropAccessor.IsAlive(_ability))
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] ability skip player=P{_playerIndex + 1} model={_player.model} reason=no-ability");
            _abilityFail++;
            NextPlayer();
            return;
        }

        try { _originalCooldown = _ability!.cooldown; } catch (Exception) { _originalCooldown = 0f; }
        RuntimeServices.Log?.LogInfo(
            $"[FeatureSelfTest] ability begin player=P{_playerIndex + 1} model={_player.model} " +
            $"ability={InteropAccessor.GetNativeTypeName(_ability)} cooldown={_originalCooldown:0.###}");
        _abilityStage = 0;
        if (!PrepareFirstCast("first"))
        {
            _abilityFail++;
            FinishAbility();
            return;
        }
        _nextAt = Time.realtimeSinceStartup + StartupWatchSeconds;
    }

    private static void StepAbility()
    {
        switch (_abilityStage)
        {
            case 0:
                LogAbility("first-done");
                EvaluateStartup("first");
                if (!PrepareSecondCast("second"))
                {
                    _abilityFail++;
                    LogRepeatVerdict("repeat", false, "second-cast-not-ready");
                }
                else
                {
                    _abilityStage = 1;
                    _nextAt = Time.realtimeSinceStartup + StepSeconds;
                    break;
                }
                SwitchModel();
                _abilityStage = 2;
                _nextAt = Time.realtimeSinceStartup + StepSeconds;
                break;
            case 1:
                LogAbility("second-done");
                var repeated = SecondCastSucceeded();
                if (repeated) _abilityPass++;
                else _abilityFail++;
                LogRepeatVerdict("repeat", repeated, SecondCastDetail());
                SwitchModel();
                _abilityStage = 2;
                _nextAt = Time.realtimeSinceStartup + StepSeconds;
                break;
            case 2:
                _ability = FindAbility(_player!);
                if (!InteropAccessor.IsAlive(_ability))
                {
                    RuntimeServices.Log?.LogWarning(
                        $"[FeatureSelfTest] ability after-switch player=P{_playerIndex + 1} " +
                        $"model={_player!.model} reason=no-ability verdict=FAIL");
                    _abilityFail++;
                    FinishAbility();
                    return;
                }
                RulerPatches.RepairActiveAbility(_ability!, _player!);
                RuntimeServices.Log?.LogInfo(
                    $"[FeatureSelfTest] ability after-switch player=P{_playerIndex + 1} model={_player!.model} " +
                    $"ability={InteropAccessor.GetNativeTypeName(_ability!)}");
                _abilityStage = 3;
                if (!PrepareFirstCast("after-switch-first"))
                {
                    _abilityFail++;
                    LogRepeatVerdict("after-switch", false, "first-cast-not-ready");
                    FinishAbility();
                    return;
                }
                _nextAt = Time.realtimeSinceStartup + StartupWatchSeconds;
                break;
            case 3:
                LogAbility("after-switch-first-done");
                EvaluateStartup("after-switch-first");
                if (!PrepareSecondCast("after-switch-second"))
                {
                    _abilityFail++;
                    LogRepeatVerdict("after-switch", false, "second-cast-not-ready");
                    FinishAbility();
                    return;
                }
                _abilityStage = 4;
                _nextAt = Time.realtimeSinceStartup + StepSeconds;
                break;
            case 4:
                LogAbility("after-switch-second-done");
                var afterSwitch = SecondCastSucceeded();
                if (afterSwitch) _abilityPass++;
                else _abilityFail++;
                LogRepeatVerdict("after-switch", afterSwitch, SecondCastDetail());
                FinishAbility();
                return;
        }
    }

    private static void FinishAbility()
    {
        try
        {
            if (InteropAccessor.IsAlive(_ability)) _ability!.cooldown = _originalCooldown;
            if (InteropAccessor.IsAlive(_player) && _player!.model != _originalModel)
                _player.model = _originalModel;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] ability restore failed reason={exception.GetType().Name}:{exception.Message}");
        }
        NextPlayer();
    }

    private static void NextPlayer()
    {
        _playerIndex++;
        if (_playerIndex < 2)
        {
            BeginPlayer();
            return;
        }
        _phase = Phase.Artifacts;
        BeginArtifact();
    }

    private static bool PrepareFirstCast(string tag)
    {
        if (!InteropAccessor.IsAlive(_ability))
        {
            RuntimeServices.Log?.LogWarning($"[FeatureSelfTest] activate {tag} player=P{_playerIndex + 1} reason=no-ability");
            return false;
        }
        try
        {
            RulerPatches.RepairActiveAbility(_ability!, _player!);
            _ability!.cooldown = TestCooldownSeconds;
            _ability.nextActivationTime = 0f;
            _ability.isCooldownAnimationOver = true;
            if (_ability.CanCancel()) _ability.CancelRulerAbility();
            _startupCleared = false;
            _firstCastAt = Time.timeSinceLevelLoad;
            _firstCastRealtime = Time.realtimeSinceStartup;
            _ability!.Activate();
            _firstNext = _ability.nextActivationTime;
            var valid = _firstNext >= _firstCastAt + TestCooldownSeconds * 0.5f;
            RuntimeServices.Log?.LogInfo(
                $"[FeatureSelfTest] ability {tag} player=P{_playerIndex + 1} " +
                $"firstNext={_firstNext - _firstCastAt:0.###}s valid={valid}");
            LogAbility("activated-" + tag);
            return valid;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] activate {tag} player=P{_playerIndex + 1} " +
                $"exception={exception.GetType().Name}:{exception.Message}");
            return false;
        }
    }

    private static bool PrepareSecondCast(string tag)
    {
        if (!InteropAccessor.IsAlive(_ability)) return false;
        try
        {
            RulerPatches.RepairActiveAbility(_ability!, _player!);
            // Simulate the cooldown elapsing without touching the startup-animation flag.
            _ability!.nextActivationTime = 0f;
            var canActivate = _ability.CanActivate();
            var startupCleared = _ability.isCooldownAnimationOver;
            if (!startupCleared || !canActivate)
            {
                RuntimeServices.Log?.LogWarning(
                    $"[FeatureSelfTest] ability {tag} player=P{_playerIndex + 1} " +
                    $"reason=not-ready startupCleared={startupCleared} canActivate={canActivate}");
                return false;
            }
            _secondCastAt = Time.timeSinceLevelLoad;
            _ability.Activate();
            _secondNext = _ability.nextActivationTime;
            LogAbility("activated-" + tag);
            return true;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] activate {tag} player=P{_playerIndex + 1} " +
                $"exception={exception.GetType().Name}:{exception.Message}");
            return false;
        }
    }

    private static void EvaluateStartup(string tag)
    {
        try
        {
            _startupCleared = InteropAccessor.IsAlive(_ability) && _ability!.isCooldownAnimationOver;
            RuntimeServices.Log?.LogInfo(
                $"[FeatureSelfTest] ability {tag} startup elapsed={Time.realtimeSinceStartup - _firstCastRealtime:0.###}s " +
                $"cleared={_startupCleared} firstNext={_firstNext - _firstCastAt:0.###}s");
        }
        catch (Exception)
        {
        }
    }

    private static bool SecondCastSucceeded()
    {
        try
        {
            return InteropAccessor.IsAlive(_ability) && _startupCleared &&
                _secondNext >= _secondCastAt + TestCooldownSeconds * 0.5f;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string SecondCastDetail()
    {
        var canActivate = false;
        var startupCleared = false;
        try
        {
            canActivate = _ability!.CanActivate();
            startupCleared = _ability.isCooldownAnimationOver;
        }
        catch (Exception)
        {
        }
        return $"startupCleared={startupCleared} first={_firstNext - _firstCastAt:0.###}s " +
               $"second={_secondNext - _secondCastAt:0.###}s canActivate={canActivate}";
    }

    private static void LogRepeatVerdict(string tag, bool passed, string detail)
    {
        RuntimeServices.Log?.LogInfo(
            $"[FeatureSelfTest] ability {tag} player=P{_playerIndex + 1} " +
            $"verdict={(passed ? "PASS" : "FAIL")} detail={detail}");
    }

    private static void LogAbility(string tag)
    {
        if (!InteropAccessor.IsAlive(_ability)) return;
        var remaining = 0f;
        var canActivate = false;
        var canCancel = false;
        var animationOver = false;
        var failure = "none";
        try
        {
            remaining = Math.Max(0f, _ability!.nextActivationTime - Time.timeSinceLevelLoad);
            animationOver = _ability.isCooldownAnimationOver;
            canActivate = _ability.CanActivate();
            canCancel = _ability.CanCancel();
        }
        catch (Exception exception)
        {
            failure = exception.GetType().Name + ":" + exception.Message;
        }
        RuntimeServices.Log?.LogInfo(
            $"[FeatureSelfTest] ability {tag} player=P{_playerIndex + 1} model={_player?.model} " +
            $"ability={InteropAccessor.GetNativeTypeName(_ability!)} remaining={remaining:0.###} " +
            $"cdAnimOver={animationOver} canActivate={canActivate} canCancel={canCancel} failure={failure}");
    }

    private static RulerAbility? FindAbility(Player player)
    {
        if (!InteropAccessor.IsAlive(player) || !player.gameObject.activeInHierarchy) return null;
        if (AbilityPatches.IsPlayerTwo(player))
        {
            var p2 = RulerPatches.GetPlayerTwoAbility(player);
            if (InteropAccessor.IsAlive(p2)) return p2;
        }
        var rider = player._activeRider;
        if (!InteropAccessor.IsAlive(rider)) rider = player.steed?.activeRider;
        if (!InteropAccessor.IsAlive(rider)) return null;
        foreach (var ability in rider!.GetComponentsInChildren<RulerAbility>(true))
        {
            if (!InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled) continue;
            if (ability.TryCast<Rulers.ItemBasedRulerAbility>() is not null) continue;
            return ability;
        }
        return null;
    }

    private static void SwitchModel()
    {
        try
        {
            var current = _player!.model;
            var target = Models[0];
            foreach (var model in Models)
            {
                if (model == current) continue;
                target = model;
                break;
            }
            RuntimeServices.Log?.LogInfo(
                $"[FeatureSelfTest] ability switch player=P{_playerIndex + 1} from={current} to={target}");
            _player.model = target;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] ability switch failed reason={exception.GetType().Name}:{exception.Message}");
        }
    }

    private static void BeginArtifact()
    {
        var player = AbilityPatches.FindPlayerOne();
        if (!InteropAccessor.IsAlive(player) || RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign)
        {
            FinishArtifacts();
            return;
        }
        _originalItem = campaign.Artifacts.ActiveItem;
        _itemIndex = 0;
        BeginItem();
    }

    private static void BeginItem()
    {
        var player = AbilityPatches.FindPlayerOne();
        var campaign = RuntimeServices.Campaign;
        if (!InteropAccessor.IsAlive(player) || campaign is not { IsClassicCampaign: true })
        {
            FinishArtifacts();
            return;
        }

        var item = ArtifactRosterModel.AllArtifacts[_itemIndex];
        try
        {
            var save = CampaignSaveData.current;
            if (InteropAccessor.IsAlive(save))
            {
                save!.SetRulerItemLockState(item, Player.LockState.Unlocked);
                var appearance = save.player1Appearance;
                appearance.rulerItem = item;
                save.player1Appearance = appearance;
            }
            ArtifactPatches.EnsurePlayerOneArtifactReady(player, createHost: true);
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] artifact prepare {item} failed reason={exception.GetType().Name}:{exception.Message}");
            _artifactFail++;
            NextItem();
            return;
        }

        var hostTransform = player!.transform.Find(ArtifactRosterModel.ClassicAbilityHostName);
        _artifactHost = InteropAccessor.IsAlive(hostTransform) ? hostTransform!.GetComponent<ItemAbility>() : null;
        if (!InteropAccessor.IsAlive(_artifactHost))
        {
            RuntimeServices.Log?.LogWarning($"[FeatureSelfTest] artifact {item} host=missing verdict=FAIL");
            _artifactFail++;
            NextItem();
            return;
        }

        var equipped = ItemType.None;
        try { equipped = _artifactHost!.CurrentItemType; } catch (Exception) { }
        RuntimeServices.Log?.LogInfo(
            $"[FeatureSelfTest] artifact begin item={item} equipped={equipped} " +
            $"host={_artifactHost!.gameObject.name}");
        try
        {
            _artifactHost.Activate();
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[FeatureSelfTest] artifact {item} activate exception={exception.GetType().Name}:{exception.Message}");
            _artifactFail++;
            NextItem();
            return;
        }
        _artifactObserving = false;
        _nextAt = Time.realtimeSinceStartup + ObserveSeconds;
    }

    private static void StepArtifact()
    {
        if (!InteropAccessor.IsAlive(_artifactHost))
        {
            _artifactFail++;
            NextItem();
            return;
        }

        var item = ArtifactRosterModel.AllArtifacts[_itemIndex];
        var equipped = ItemType.None;
        var actual = ItemType.None;
        var running = false;
        var channeling = false;
        var canCancel = false;
        var remaining = 0f;
        var failure = "none";
        try
        {
            equipped = _artifactHost!.CurrentItemType;
            var current = _artifactHost.CurrentItem;
            actual = InteropAccessor.IsAlive(current) ? current.itemType : ItemType.None;
            running = _artifactHost._isAbilityAnimationRunning;
            channeling = _artifactHost._channelingStarted;
            canCancel = _artifactHost.CanCancel();
            if (InteropAccessor.IsAlive(current))
                remaining = Math.Max(0f, current._nextActivationTime - Time.timeSinceLevelLoad);
        }
        catch (Exception exception)
        {
            failure = exception.GetType().Name + ":" + exception.Message;
        }

        if ((running || channeling) && !_artifactObserving)
        {
            _artifactObserving = true;
            _nextAt = Time.realtimeSinceStartup + ObserveSeconds;
            RuntimeServices.Log?.LogInfo(
                $"[FeatureSelfTest] artifact active item={item} equipped={equipped} actual={actual} " +
                $"running={running} channeling={channeling} canCancel={canCancel} remaining={remaining:0.###}");
            return;
        }

        if (running || channeling)
        {
            try { _artifactHost.CancelRulerAbility(); } catch (Exception) { }
            try
            {
                if (_artifactHost._isAbilityAnimationRunning) _artifactHost._isAbilityAnimationRunning = false;
                if (_artifactHost._channelingStarted) _artifactHost._channelingStarted = false;
            }
            catch (Exception) { }
        }

        var passed = equipped == item && (actual == item || actual == ItemType.None) && failure == "none";
        if (passed) _artifactPass++;
        else _artifactFail++;
        RuntimeServices.Log?.LogInfo(
            $"[FeatureSelfTest] artifact result item={item} equipped={equipped} actual={actual} " +
            $"running={running} channeling={channeling} remaining={remaining:0.###} failure={failure} " +
            $"verdict={(passed ? "PASS" : "FAIL")}");
        NextItem();
    }

    private static void NextItem()
    {
        _itemIndex++;
        if (_itemIndex >= ArtifactRosterModel.AllArtifacts.Length)
        {
            FinishArtifacts();
            return;
        }
        BeginItem();
    }

    private static void FinishArtifacts()
    {
        try
        {
            if (RuntimeServices.Campaign is { IsClassicCampaign: true } campaign)
                campaign.Artifacts.SetActive(_originalItem);
            var player = AbilityPatches.FindPlayerOne();
            if (InteropAccessor.IsAlive(player)) ArtifactPatches.EnsurePlayerOneArtifactReady(player, createHost: true);
        }
        catch (Exception)
        {
        }
        _finished = true;
        _phase = Phase.Done;
        var verdict = _abilityFail == 0 && _artifactFail == 0 ? "PASS" : "FAIL";
        RuntimeServices.Log?.LogInfo(
            $"[FeatureSelfTest] summary abilityPass={_abilityPass} abilityFail={_abilityFail} " +
            $"artifactPass={_artifactPass} artifactFail={_artifactFail} verdict={verdict}");
    }

    private static void Reset(int scene)
    {
        _sceneHandle = scene;
        _started = false;
        _finished = false;
        _phase = Phase.Idle;
        _playerIndex = 0;
        _abilityStage = 0;
        _player = null;
        _ability = null;
        _abilityPass = 0;
        _abilityFail = 0;
        _itemIndex = 0;
        _artifactPass = 0;
        _artifactFail = 0;
        _artifactHost = null;
        _artifactObserving = false;
        _nextAt = 0f;
    }
}
