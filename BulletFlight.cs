using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using UnityEngine;
using NumericsVector = System.Numerics.Vector3;

namespace com.ameisin.cinemassacre;

/// <summary>
/// Replays the path of a bullet that has already hit, with a placeholder projectile.
/// </summary>
internal sealed class BulletFlight
{
    private const float FollowDistance = 0.7f;
    private const float MinimumLength = 3f;
    private const float ReplaySpeed = 60f;
    private const float MinimumSeconds = 0.4f;
    private const float ImpactDistance = 2f;
    private const float ImpactPullBackSeconds = 0.75f;

    private readonly FlightPath _path;
    private readonly Transform? _hitPart;
    private readonly Vector3 _localHit;
    private GameObject? _bullet;
    private bool _bulletRequested;

    internal float Seconds { get; }
    internal float ImpactSeconds { get; }

    private BulletFlight(FlightPath path, DamageInfo damageInfo)
    {
        _path = path;
        Seconds = Mathf.Max(MinimumSeconds, path.Length / ReplaySpeed);
        ImpactSeconds = Mathf.Clamp(Plugin.BulletImpactSeconds.Value, 0f, 5f);
        var collider = damageInfo.HitCollider;
        if (collider != null)
        {
            _hitPart = collider.transform;
            _localHit = _hitPart.InverseTransformPoint(damageInfo.HitPoint);
        }
    }

    internal static BulletFlight? Create(GameWorld world, DamageInfo damageInfo, Vector3 eye)
    {
        var hit = damageInfo.HitPoint;
        var shot = FindShot(world.ClientBallisticCalculator, damageInfo) ??
            FindShot(world.SharedBallisticsCalculator, damageInfo);
        var segments = new List<IReadOnlyList<NumericsVector>>();
        for (var current = shot; current != null && segments.Count < 8; current = current.Parent)
        {
            var points = new List<NumericsVector> { ToNumerics(current.StartPosition) };
            var history = current.PositionHistory;
            if (history != null)
            {
                for (int i = 0; i < history.Count; i++)
                    points.Add(ToNumerics(history[i]));
            }
            segments.Insert(0, points);
        }

        if (segments.Count == 0)
        {
            var origin = damageInfo.MasterOrigin;
            // A missing or implausible origin falls back to the player's eye.
            if (origin == Vector3.zero || (origin - hit).sqrMagnitude > 2000f * 2000f)
                origin = eye;
            segments.Add(new[] { ToNumerics(origin) });
        }

        var path = new FlightPath(segments, ToNumerics(hit));
        Plugin.Logger.LogInfo($"Bullet path: source={(shot != null ? "shot history" : "straight line")}, " +
            $"segments={segments.Count}, length={path.Length:F1} m.");
        return path.Length < MinimumLength ? null : new BulletFlight(path, damageInfo);
    }

    private static Shot? FindShot(IBallisticsCalculator? calculator, DamageInfo damageInfo)
    {
        if (calculator == null)
            return null;

        Shot? best = null;
        float bestDistance = float.MaxValue;
        int count = calculator.ActiveShotsCount;
        for (int i = 0; i < count; i++)
        {
            var shot = calculator.GetActiveShot(i);
            if (shot == null || shot.FireIndex != damageInfo.FireIndex ||
                (shot.MasterOrigin - damageInfo.MasterOrigin).sqrMagnitude > 0.25f)
                continue;

            // Pellets and fragments share the fire index; keep the one closest to the impact.
            float distance = Mathf.Min((shot.HitPoint - damageInfo.HitPoint).sqrMagnitude,
                (shot.CurrentPosition - damageInfo.HitPoint).sqrMagnitude);
            if (distance < bestDistance)
            {
                best = shot;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <param name="time">Real seconds since the replay started.</param>
    internal void Apply(Camera camera, float time, Transform player, Transform target)
    {
        if (time >= Seconds)
        {
            ApplyImpact(camera, time - Seconds, player, target);
            return;
        }

        float progress = Mathf.Clamp01(time / Seconds);
        float start = Mathf.Min(FollowDistance, _path.Length * 0.5f);
        float distance = Mathf.Lerp(start, _path.Length, progress);
        var point = ToUnity(_path.At(distance, out var tangent));
        var direction = ToUnity(tangent);
        var offset = ToUnity(_path.CameraOffset(distance, FollowDistance, progress));

        if (!_bulletRequested)
        {
            _bulletRequested = true;
            try
            {
                _bullet = CreateBullet();
            }
            catch (Exception exception)
            {
                Plugin.Logger.LogWarning($"Cannot show the projectile: {exception}");
            }
        }
        if (_bullet != null)
        {
            _bullet.transform.position = point;
            _bullet.transform.rotation = Quaternion.FromToRotation(Vector3.up, direction);
        }

        var position = CameraViews.Resolve(point, point + offset + Vector3.up * 0.1f, player, target);
        LookAt(camera, position, point, direction);
    }

    private void ApplyImpact(Camera camera, float time, Transform player, Transform target)
    {
        Destroy();
        float blend = Mathf.SmoothStep(0f, 1f, time / ImpactPullBackSeconds);
        var hit = ToUnity(_path.At(_path.Length, out var tangent));
        var behind = ToUnity(_path.CameraOffset(_path.Length, FollowDistance, 1f)) / FollowDistance;
        var desired = hit + behind * Mathf.Lerp(FollowDistance, ImpactDistance, blend) +
            Vector3.up * Mathf.Lerp(0.1f, 0.5f, blend);
        var position = CameraViews.Resolve(hit, desired, player, target);
        var subject = _hitPart != null ? Vector3.Lerp(hit, _hitPart.TransformPoint(_localHit), blend) : hit;
        LookAt(camera, position, subject, ToUnity(tangent));
    }

    private static void LookAt(Camera camera, Vector3 position, Vector3 subject, Vector3 fallback)
    {
        var look = subject - position;
        camera.transform.position = position;
        camera.transform.rotation = Quaternion.LookRotation(look.sqrMagnitude > 0.001f ? look : fallback, Vector3.up);
    }

    private static GameObject CreateBullet()
    {
        var bullet = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        var collider = bullet.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            UnityEngine.Object.Destroy(collider);
        }
        bullet.layer = 2;
        bullet.transform.localScale = new Vector3(0.02f, 0.03f, 0.02f);

        var renderer = bullet.GetComponent<Renderer>();
        var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
        if (renderer != null && shader != null)
        {
            renderer.material.shader = shader;
            renderer.material.color = new Color(0.85f, 0.6f, 0.25f);
        }
        return bullet;
    }

    internal void Destroy()
    {
        if (_bullet != null)
            UnityEngine.Object.Destroy(_bullet);
        _bullet = null;
    }

    private static NumericsVector ToNumerics(Vector3 value) => new(value.x, value.y, value.z);

    private static Vector3 ToUnity(NumericsVector value) => new(value.X, value.Y, value.Z);
}
