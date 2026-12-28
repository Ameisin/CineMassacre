namespace com.ameisin.cinemassacre;

internal static class Transition
{
    internal static bool TryScale(float elapsed, float entry, float hold, float exit,
        float normal, float slow, out float scale)
    {
        float exitStart = entry + hold;
        if (elapsed >= exitStart + exit)
        {
            scale = normal;
            return false;
        }

        if (entry > 0f && elapsed < entry)
            scale = normal + (slow - normal) * (elapsed / entry);
        else if (exit > 0f && elapsed >= exitStart)
            scale = slow + (normal - slow) * ((elapsed - exitStart) / exit);
        else
            scale = slow;
        return true;
    }
}
