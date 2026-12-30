using System;
using System.Collections.Generic;
using System.Numerics;

namespace com.ameisin.cinemassacre;

internal sealed class FlightPath
{
    private readonly List<Vector3> _points = new();
    private readonly List<float> _distances = new();

    internal float Length => _distances[_distances.Count - 1];

    /// <summary>
    /// Segments are ordered from the muzzle; each one starts where the previous one ricocheted or fragmented.
    /// </summary>
    internal FlightPath(IReadOnlyList<IReadOnlyList<Vector3>> segments, Vector3 hit)
    {
        for (int i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (segment.Count == 0)
                continue;

            var start = segment[0];
            var end = i + 1 < segments.Count && segments[i + 1].Count > 0 ? segments[i + 1][0] : hit;
            float limit = Vector3.Distance(start, end);
            Add(start);
            // The history may hold positions simulated beyond the impact.
            for (int j = 1; j < segment.Count && Vector3.Distance(start, segment[j]) < limit; j++)
                Add(segment[j]);
        }
        Add(hit);
    }

    private void Add(Vector3 point)
    {
        if (_points.Count == 0)
        {
            _points.Add(point);
            _distances.Add(0f);
            return;
        }

        float step = Vector3.Distance(_points[_points.Count - 1], point);
        if (step < 0.001f)
            return;
        _distances.Add(Length + step);
        _points.Add(point);
    }

    /// <summary>
    /// Camera offset from the projectile: on its right at progress 0, swinging to behind it at progress 1.
    /// </summary>
    internal Vector3 CameraOffset(float distance, float radius, float progress)
    {
        var point = At(distance, out var tangent);
        // Following the path, rather than the current segment, avoids a jump at ricochets.
        var forward = point - At(distance - radius, out _);
        forward = forward.LengthSquared() > 0.000001f ? Vector3.Normalize(forward) : tangent;
        var right = Vector3.Cross(Vector3.UnitY, forward);
        right = right.LengthSquared() > 0.000001f ? Vector3.Normalize(right) : Vector3.UnitX;

        float t = Math.Clamp(progress, 0f, 1f);
        float angle = (1f - t * t * (3f - 2f * t)) * MathF.PI / 2f;
        return (right * MathF.Sin(angle) - forward * MathF.Cos(angle)) * radius;
    }

    internal Vector3 At(float distance, out Vector3 direction)
    {
        direction = Vector3.UnitZ;
        if (_points.Count < 2)
            return _points[0];

        distance = Math.Clamp(distance, 0f, Length);
        int i = 1;
        while (i < _points.Count - 1 && _distances[i] < distance)
            i++;

        var from = _points[i - 1];
        var to = _points[i];
        direction = Vector3.Normalize(to - from);
        return Vector3.Lerp(from, to, (distance - _distances[i - 1]) / (_distances[i] - _distances[i - 1]));
    }
}
