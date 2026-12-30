using System;
using System.Numerics;
using com.ameisin.cinemassacre;

static void Check(float elapsed, float entry, float hold, float exit, bool active, float expected)
{
    bool actual = Transition.TryScale(elapsed, entry, hold, exit, 1f, 0.2f, out float scale);
    if (actual != active || Math.Abs(scale - expected) > 0.0001f)
        throw new Exception($"At {elapsed}: active={actual}, scale={scale}, expected={active}/{expected}");
}

Check(0f, 2f, 3f, 2f, true, 1f);
Check(1f, 2f, 3f, 2f, true, 0.6f);
Check(2f, 2f, 3f, 2f, true, 0.2f);
Check(4.99f, 2f, 3f, 2f, true, 0.2f);
Check(6f, 2f, 3f, 2f, true, 0.6f);
Check(7f, 2f, 3f, 2f, false, 1f);
Check(0f, 0f, 2f, 0f, true, 0.2f);
Check(2f, 0f, 2f, 0f, false, 1f);
Console.WriteLine("Transition cases passed.");

static void CheckPoint(FlightPath path, float distance, Vector3 expected)
{
    var actual = path.At(distance, out _);
    if (Vector3.Distance(actual, expected) > 0.001f)
        throw new Exception($"At {distance} m: {actual}, expected {expected}");
}

// History beyond the impact is discarded.
var direct = new FlightPath(new[] { new[] { Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(12f, 0f, 0f) } },
    new Vector3(10f, 0f, 0f));
if (Math.Abs(direct.Length - 10f) > 0.001f)
    throw new Exception($"Direct length: {direct.Length}");
CheckPoint(direct, 7f, new Vector3(7f, 0f, 0f));
CheckPoint(direct, 50f, new Vector3(10f, 0f, 0f));
CheckPoint(direct, -1f, Vector3.Zero);

var ricochet = new FlightPath(new[]
{
    new[] { Vector3.Zero, new Vector3(8f, 0f, 0f) },
    new[] { new Vector3(5f, 0f, 0f) }
}, new Vector3(5f, 5f, 0f));
if (Math.Abs(ricochet.Length - 10f) > 0.001f)
    throw new Exception($"Ricochet length: {ricochet.Length}");
CheckPoint(ricochet, 7f, new Vector3(5f, 2f, 0f));
static void CheckOffset(FlightPath path, float progress, Vector3 expected)
{
    var actual = path.CameraOffset(5f, 1f, progress);
    if (Vector3.Distance(actual, expected) > 0.001f)
        throw new Exception($"Camera at progress {progress}: {actual}, expected {expected}");
}

var forward = new FlightPath(new[] { new[] { Vector3.Zero } }, new Vector3(0f, 0f, 10f));
float diagonal = MathF.Sqrt(0.5f);
CheckOffset(forward, 0f, new Vector3(1f, 0f, 0f));
CheckOffset(forward, 0.5f, new Vector3(diagonal, 0f, -diagonal));
CheckOffset(forward, 1f, new Vector3(0f, 0f, -1f));
Console.WriteLine("Flight path cases passed.");
