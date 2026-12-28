using System;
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
