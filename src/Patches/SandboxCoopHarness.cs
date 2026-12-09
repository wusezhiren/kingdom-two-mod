using System;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// The automated payment probe needs a real player two, but the coop prompt only accepts
/// controller navigation. When the probe is enabled, answer the prompt through the same
/// native button callback instead of trying to synthesize Rewired input.
/// </summary>
internal static class SandboxCoopHarness
{
    private static float _nextAttemptAt;
    private static int _sceneHandle = int.MinValue;
    private static int _attempts;
    private static bool _wasVisible;
    private static float _visibleSince;

    internal static void Tick()
    {
        if (RuntimeServices.Config?.SandboxPaySelfTest.Value != true)
        {
            Reset();
            return;
        }

        var scene = SceneManager.GetActiveScene().handle;
        if (scene != _sceneHandle)
        {
            _sceneHandle = scene;
            _attempts = 0;
            _wasVisible = false;
            _visibleSince = 0f;
            _nextAttemptAt = 0f;
        }

        if (Time.unscaledTime < _nextAttemptAt) return;
        _nextAttemptAt = Time.unscaledTime + 0.5f;
        try
        {
            var found = 0;
            var answered = 0;
            foreach (var menu in UnityEngine.Object.FindObjectsOfType<Menu>(true))
            {
                if (!InteropAccessor.IsAlive(menu) || !menu.gameObject.activeInHierarchy) continue;
                var panel = menu.coopPromptPanel;
                if (!InteropAccessor.IsAlive(panel) || panel!.alpha < 0.5f) continue;
                found++;
                if (answered > 0) continue;
                _attempts++;
                if (!_wasVisible)
                {
                    _wasVisible = true;
                    _visibleSince = Time.unscaledTime;
                }
                RuntimeServices.Log?.LogInfo(
                    $"[CoopHarness] auto-answering coop prompt attempt={_attempts} instance={menu.GetInstanceID()} " +
                    $"alpha={panel.alpha:0.###} timeScale={Time.timeScale:0.###} " +
                    $"visibleFor={Time.unscaledTime - _visibleSince:0.###}s");
                menu.OnButtonCoopPromptStartCoop();
                answered++;
            }

            if (found == 0)
            {
                if (_wasVisible)
                {
                    RuntimeServices.Log?.LogInfo(
                        $"[CoopHarness] coop prompt dismissed attempts={_attempts} timeScale={Time.timeScale:0.###}");
                }
                _wasVisible = false;
                _visibleSince = 0f;
                _attempts = 0;
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("SandboxCoopHarness",
                $"Could not auto-answer the coop prompt ({exception.GetType().Name}).");
        }
    }

    private static void Reset()
    {
        _sceneHandle = int.MinValue;
        _attempts = 0;
        _wasVisible = false;
        _visibleSince = 0f;
        _nextAttemptAt = 0f;
    }
}
