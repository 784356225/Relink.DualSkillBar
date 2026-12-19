namespace DualSkillBar;

// The game has already filtered the primary entries. It will make its own
// draw over that list on return. Predict the same draw over the combined list.
internal static class AiChoice
{
    internal static uint Next(uint state) => unchecked(state * 1664525u + 1013904223u);
    internal static int Index(uint draw, int count) => (int)(((ulong)draw * (uint)count) >> 32);

    // Negative means leave the game's selection untouched. No extra RNG draw
    // for priorities, and a tie always keeps the earlier (native) entry.
    internal static int Pick(uint mode, uint draw, ReadOnlySpan<float> seconds, int primary)
    {
        if (primary < 0 || primary >= seconds.Length || seconds.Length > 8) return -1;
        if (mode == 0) return Index(draw, seconds.Length);
        if (mode != 1) return -1;
        int best = -1;
        float high = 0;
        for (int i = 0; i < seconds.Length; ++i)
            if (seconds[i] > high) { high = seconds[i]; best = i; }
        return best;
    }
}
