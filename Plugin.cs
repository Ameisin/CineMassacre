using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Ballistics;
using EFT.CameraControl;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace com.ameisin.cinemassacre;

[BepInPlugin("com.ameisin.cinemassacre", "CineMassacre", "0.4.0")]
[BepInDependency("com.sptushonka.core")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger = null!;
    internal static ConfigEntry<bool> Enabled = null!;
    internal static ConfigEntry<float> SlowScale = null!;
    internal static ConfigEntry<float> Duration = null!;
    internal static ConfigEntry<float> Cooldown = null!;
    internal static ConfigEntry<float> CameraDistance = null!;
    internal static ConfigEntry<bool> CameraEnabled = null!;
    internal static ConfigEntry<bool> CheckNearbyEnemies = null!;
    internal static ConfigEntry<float> EnemyRadius = null!;
    internal static ConfigEntry<float> FadeIn = null!;
    internal static ConfigEntry<float> FadeOut = null!;
    internal static ConfigEntry<bool> SlowAudio = null!;
    internal static ConfigEntry<KeyCode> CancelKey = null!;

    public override void Load()
    {
        Logger = Log;
        Enabled = Config.Bind("General", "Enabled", true, "Enable CineMassacre.");
        SlowScale = Config.Bind("General", "Slow motion scale", 0.15f,
            new ConfigDescription("Time scale during the shot.", new AcceptableValueRange<float>(0.05f, 0.8f)));
        Duration = Config.Bind("General", "Duration seconds", 2f,
            new ConfigDescription("Time at full slow motion in real seconds, excluding transitions.", new AcceptableValueRange<float>(0.25f, 8f)));
        Cooldown = Config.Bind("General", "Cooldown seconds", 5f,
            new ConfigDescription("Minimum real seconds between sequences.", new AcceptableValueRange<float>(0f, 60f)));
        CameraDistance = Config.Bind("Camera", "Distance", 2.5f,
            new ConfigDescription("Distance in metres from the impact.", new AcceptableValueRange<float>(0.75f, 8f)));
        CameraEnabled = Config.Bind("Camera", "Enable cinematic camera", true,
            "When disabled, lethal hits trigger slow motion without changing the camera.");
        CheckNearbyEnemies = Config.Bind("Safety", "Block near enemies", false,
            "Prevent the sequence when another potentially hostile NPC is near the player.");
        EnemyRadius = Config.Bind("Safety", "Enemy radius metres", 40f,
            new ConfigDescription("Radius centred on the player; ignores walls and the killed NPC.", new AcceptableValueRange<float>(0f, 500f)));
        FadeIn = Config.Bind("Transitions", "Slow motion entry seconds", 0.25f,
            new ConfigDescription("Entry transition in real seconds; 0 is immediate.", new AcceptableValueRange<float>(0f, 5f)));
        FadeOut = Config.Bind("Transitions", "Slow motion exit seconds", 0.35f,
            new ConfigDescription("Exit transition in real seconds; 0 is immediate.", new AcceptableValueRange<float>(0f, 5f)));
        SlowAudio = Config.Bind("Audio", "Slow audio", true,
            "Change the pitch and playback speed of active Unity audio sources during the sequence.");
        CancelKey = Config.Bind("General", "Cancel key", KeyCode.F9, "Cancel an active sequence.");

        new RaidStartPatch().Enable();
        new KillPatch().Enable();
        new LocalKillPatch().Enable();
        new CameraPatch().Enable();
        ModulePatch.Summarise("CineMassacre");
        Logger.LogInfo("CineMassacre 0.4.0 loaded. F9 cancels an active sequence.");
    }
}

public sealed class RaidStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(GameWorld), nameof(GameWorld.OnGameStarted));

    [PatchPostfix]
    private static void Postfix(GameWorld __instance)
    {
        ImpactController.Attach(__instance);
    }
}

public sealed class KillPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player), nameof(Player.OnBeenKilledByAggressor));

    [PatchPrefix]
    private static void Prefix(Player __instance, IPlayer aggressor, DamageInfo damageInfo, EDamageType lethalDamageType)
    {
        StartForKill(__instance, aggressor, damageInfo, lethalDamageType);
    }

    internal static void StartForKill(Player victim, IPlayer aggressor, DamageInfo damageInfo, EDamageType lethalDamageType)
    {
        const EDamageType supportedDamage = EDamageType.Bullet | EDamageType.GrenadeFragment |
            EDamageType.Explosion | EDamageType.ThermobaricExplosion;
        if (Plugin.Enabled.Value && victim != null && victim.IsAI && aggressor != null &&
            aggressor.IsYourPlayer && damageInfo != null &&
            (lethalDamageType & supportedDamage) != 0)
        {
            var hitPoint = (lethalDamageType & (EDamageType.Explosion | EDamageType.ThermobaricExplosion)) != 0
                ? victim.transform.position + Vector3.up
                : damageInfo.HitPoint;
            ImpactController.Current?.TryStart(victim, hitPoint);
        }
    }
}

public sealed class LocalKillPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(LocalPlayer), nameof(LocalPlayer.OnBeenKilledByAggressor));

    [PatchPrefix]
    private static void Prefix(LocalPlayer __instance, IPlayer aggressor, DamageInfo damageInfo, EDamageType lethalDamageType)
    {
        KillPatch.StartForKill(__instance, aggressor, damageInfo, lethalDamageType);
    }
}

public sealed class CameraPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(PlayerCameraController), nameof(PlayerCameraController.LateUpdate));

    [PatchPostfix]
    private static void Postfix(PlayerCameraController __instance)
    {
        ImpactController.Current?.UpdateCamera(__instance);
    }
}

public sealed class ImpactController : MonoBehaviour
{
    internal static ImpactController? Current;

    private GameWorld? _world;
    private Player? _target;
    private PlayerCameraController? _cameraController;
    private Camera? _camera;
    private Vector3 _localImpact;
    private Vector3 _viewDirection;
    private Vector3 _previousLocalPosition;
    private Quaternion _previousLocalRotation;
    private readonly AudioPitch _audio = new();
    private float _startTime;
    private float _entryDuration;
    private float _holdDuration;
    private float _exitDuration;
    private float _slowScale;
    private float _nextStartTime;
    private float _previousScale;
    private float _appliedScale;
    private float _previousFixedDeltaTime;
    private float _appliedFixedDeltaTime;
    private PhysicsExtensions.Simulation.UpdateModeType _previousPhysicsMode;
    private bool _changedPhysicsMode;
    private bool _previousExternalControl;
    private bool _usingCamera;
    private bool _active;

    public ImpactController(IntPtr pointer) : base(pointer) { }

    internal static void Attach(GameWorld world)
    {
        if (Current != null)
            Current.Finish();

        var controller = world.gameObject.AddComponent<ImpactController>();
        controller._world = world;
        Current = controller;
        Plugin.Logger.LogInfo("CineMassacre ready for this raid.");
    }

    internal void TryStart(Player target, Vector3 hitPoint)
    {
        if (_active || Time.realtimeSinceStartup < _nextStartTime || _world == null ||
            _world.MainPlayer == null || target == null)
            return;

        try
        {
            if (Plugin.CheckNearbyEnemies.Value && HasNearbyThreat(_world, target))
            {
                Plugin.Logger.LogInfo("Cinematic skipped: potentially hostile NPC nearby.");
                return;
            }
        }
        catch (Exception exception)
        {
            Plugin.Logger.LogWarning($"Cannot check nearby NPCs; cinematic skipped: {exception}");
            return;
        }

        if (Time.timeScale <= 0f)
        {
            Plugin.Logger.LogWarning("Impact ignored: time is paused.");
            return;
        }

        _usingCamera = Plugin.CameraEnabled.Value;
        if (_usingCamera)
        {
            var cameraController = _world.MainPlayer.GetComponent<PlayerCameraController>();
            if (cameraController == null || cameraController.Camera == null)
            {
                Plugin.Logger.LogWarning("Impact ignored: player camera is unavailable.");
                return;
            }
            if (cameraController.ExternalControl)
            {
                Plugin.Logger.LogWarning("Impact ignored: camera is externally controlled.");
                return;
            }

            var camera = cameraController.Camera;
            var direction = camera.transform.position - hitPoint;
            if (direction.sqrMagnitude < 0.01f)
                direction = -camera.transform.forward;
            _cameraController = cameraController;
            _camera = camera;
            _target = target;
            _localImpact = target.transform.InverseTransformPoint(hitPoint);
            _viewDirection = direction.normalized;
            _previousExternalControl = cameraController.ExternalControl;
            _previousLocalPosition = camera.transform.localPosition;
            _previousLocalRotation = camera.transform.localRotation;
        }
        _previousScale = Time.timeScale;
        _previousFixedDeltaTime = Time.fixedDeltaTime;
        _slowScale = Mathf.Clamp(Plugin.SlowScale.Value, 0.05f, 0.8f);
        _appliedScale = _previousScale;
        _appliedFixedDeltaTime = _previousFixedDeltaTime;
        _previousPhysicsMode = PhysicsExtensions.Simulation.UpdateMode;
        _changedPhysicsMode = !PhysicsExtensions.Simulation.UpdateControlledByUnity &&
            _previousPhysicsMode != PhysicsExtensions.Simulation.UpdateModeType.FixedUpdate;
        _startTime = Time.realtimeSinceStartup;
        _entryDuration = Mathf.Clamp(Plugin.FadeIn.Value, 0f, 5f);
        _holdDuration = Mathf.Clamp(Plugin.Duration.Value, 0.25f, 8f);
        _exitDuration = Mathf.Clamp(Plugin.FadeOut.Value, 0f, 5f);
        _nextStartTime = _startTime + _entryDuration + _holdDuration + _exitDuration +
            Mathf.Clamp(Plugin.Cooldown.Value, 0f, 60f);
        _active = true;

        try
        {
            if (_usingCamera && _cameraController != null)
                _cameraController.ExternalControl = true;
            if (_changedPhysicsMode)
                PhysicsExtensions.Simulation.UpdateMode = PhysicsExtensions.Simulation.UpdateModeType.FixedUpdate;
            ApplyScale(_entryDuration <= 0f ? _slowScale : _previousScale);
            if (_usingCamera && _cameraController != null)
                UpdateCamera(_cameraController);
            Plugin.Logger.LogInfo($"Lethal impact sequence started. Camera={_usingCamera}. Physics: unityMode={Physics.simulationMode}, " +
                $"gameMode={_previousPhysicsMode}, changedMode={_changedPhysicsMode}, " +
                $"fixedStep={_previousFixedDeltaTime:F4}.");
        }
        catch (Exception exception)
        {
            Plugin.Logger.LogError($"Could not start impact camera: {exception}");
            Finish();
        }
    }

    public void Update()
    {
        if (!_active)
            return;

        if (!Plugin.Enabled.Value || Input.GetKeyDown(Plugin.CancelKey.Value) ||
            _world == null ||
            _world.MainPlayer == null || _world.MainPlayer.HealthController == null ||
            !_world.MainPlayer.HealthController.IsAlive ||
            (_usingCamera && (_target == null || _camera == null || _cameraController == null)) ||
            !Mathf.Approximately(Time.timeScale, _appliedScale))
        {
            Finish();
            return;
        }

        float elapsed = Time.realtimeSinceStartup - _startTime;
        if (!Transition.TryScale(elapsed, _entryDuration, _holdDuration, _exitDuration,
                _previousScale, _slowScale, out float scale))
        {
            Finish();
            return;
        }

        try
        {
            ApplyScale(scale);
        }
        catch (Exception exception)
        {
            Plugin.Logger.LogError($"CineMassacre update failed: {exception}");
            Finish();
        }
    }

    private void ApplyScale(float scale)
    {
        _appliedScale = scale;
        _appliedFixedDeltaTime = _previousFixedDeltaTime * (scale / _previousScale);
        Time.fixedDeltaTime = _appliedFixedDeltaTime;
        Time.timeScale = _appliedScale;
        if (Plugin.SlowAudio.Value)
            _audio.Update(scale / _previousScale);
        else
            _audio.Reset();
    }

    private static bool HasNearbyThreat(GameWorld world, Player victim)
    {
        var players = world.AllAlivePlayersList;
        var local = world.MainPlayer;
        if (players == null || local == null)
        {
            Plugin.Logger.LogWarning("Cannot check nearby NPCs; cinematic skipped.");
            return true;
        }

        float radius = Mathf.Clamp(Plugin.EnemyRadius.Value, 0f, 500f);
        float radiusSquared = radius * radius;
        foreach (var player in players)
        {
            if (player == null || !player.IsAI || player == victim || player.IsYourPlayer ||
                player.HealthController == null || !player.HealthController.IsAlive ||
                (player.transform.position - local.transform.position).sqrMagnitude > radiusSquared)
                continue;

            var group = player.AIData?.BotOwner?.BotsGroup;
            if (group == null || !group.IsAlly(local))
                return true;
        }
        return false;
    }

    internal void UpdateCamera(PlayerCameraController controller)
    {
        if (!_active || !_usingCamera || _cameraController != controller || _camera == null || _target == null)
            return;

        var point = _target.transform.TransformPoint(_localImpact);
        var position = point + _viewDirection * Mathf.Clamp(Plugin.CameraDistance.Value, 0.75f, 8f)
            + Vector3.up * 0.25f;
        _camera.transform.position = position;
        _camera.transform.rotation = Quaternion.LookRotation(point - position, Vector3.up);
    }

    private void Finish()
    {
        if (!_active)
            return;

        _active = false;
        _audio.Reset();
        if (_changedPhysicsMode &&
            PhysicsExtensions.Simulation.UpdateMode == PhysicsExtensions.Simulation.UpdateModeType.FixedUpdate)
            PhysicsExtensions.Simulation.UpdateMode = _previousPhysicsMode;
        if (Mathf.Approximately(Time.fixedDeltaTime, _appliedFixedDeltaTime))
            Time.fixedDeltaTime = _previousFixedDeltaTime;
        if (Mathf.Approximately(Time.timeScale, _appliedScale))
            Time.timeScale = _previousScale;
        if (_usingCamera && _camera != null)
        {
            _camera.transform.localPosition = _previousLocalPosition;
            _camera.transform.localRotation = _previousLocalRotation;
        }
        if (_usingCamera && _cameraController != null && _cameraController.ExternalControl)
            _cameraController.ExternalControl = _previousExternalControl;
        _target = null;
        _camera = null;
        _cameraController = null;
        _usingCamera = false;
        Plugin.Logger.LogInfo("Impact camera ended.");
    }

    public void OnDisable() => Finish();

    public void OnDestroy()
    {
        Finish();
        if (Current == this)
            Current = null;
    }
}
