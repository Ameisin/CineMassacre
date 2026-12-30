using UnityEngine;

namespace com.ameisin.cinemassacre;

public enum CameraView
{
    Impact,
    RightShoulder,
    BehindTarget,
    LeftShoulderFar
}

internal static class CameraViews
{
    private const float Radius = 0.2f;

    /// <param name="eye">Player camera position when the sequence started.</param>
    /// <param name="aim">Horizontal direction from the player to the target.</param>
    /// <param name="impactDirection">Direction from the impact towards the player's eye.</param>
    internal static void Apply(Camera camera, CameraView view, Vector3 point, Vector3 eye, Vector3 aim,
        Vector3 impactDirection, float distance, Transform player, Transform target)
    {
        var right = Vector3.Cross(Vector3.up, aim);
        Vector3 pivot;
        Vector3 desired;
        switch (view)
        {
            case CameraView.RightShoulder:
                pivot = eye;
                desired = eye - aim * 0.8f + right * 0.4f + Vector3.up * 0.1f;
                break;
            case CameraView.LeftShoulderFar:
                pivot = eye;
                desired = eye - aim * 2f - right * 0.8f + Vector3.up * 0.35f;
                break;
            case CameraView.BehindTarget:
                pivot = point;
                desired = point + aim * distance + Vector3.up * 0.5f;
                break;
            default:
                pivot = point;
                desired = point + impactDirection * distance + Vector3.up * 0.25f;
                break;
        }

        var position = Resolve(pivot, desired, player, target);
        var look = point - position;
        camera.transform.position = position;
        camera.transform.rotation = Quaternion.LookRotation(
            look.sqrMagnitude > 0.001f ? look : (pivot - desired), Vector3.up);
    }

    /// <summary>
    /// Pulls the camera towards the pivot so that it does not go through walls or objects.
    /// </summary>
    internal static Vector3 Resolve(Vector3 pivot, Vector3 desired, Transform player, Transform target)
    {
        var offset = desired - pivot;
        float length = offset.magnitude;
        if (length < 0.001f)
            return desired;

        var direction = offset / length;
        // The thin cast covers surfaces that already overlap the wide sphere at the pivot.
        float allowed = Mathf.Min(Cast(pivot, direction, length, Radius, player, target),
            Cast(pivot, direction, length, 0.02f, player, target));
        return pivot + direction * allowed;
    }

    private static float Cast(Vector3 pivot, Vector3 direction, float length, float radius,
        Transform player, Transform target)
    {
        int mask = LayersMaskController.HighPolyWithTerrainMask.value;
        float travelled = 0f;
        // SphereCastAll cannot be used: its result array fails to unmarshal under IL2CPP.
        for (int i = 0; i < 8 && travelled < length; i++)
        {
            if (!Physics.SphereCast(pivot + direction * travelled, radius, direction, out var hit,
                    length - travelled, mask, QueryTriggerInteraction.Ignore))
                break;

            var collider = hit.collider;
            if (collider != null && !collider.transform.IsChildOf(player) && !collider.transform.IsChildOf(target))
                return Mathf.Max(0f, travelled + hit.distance - 0.02f);

            // Restart inside the ignored collider, which the next cast no longer reports.
            travelled += hit.distance + 0.01f;
        }
        return length;
    }
}
