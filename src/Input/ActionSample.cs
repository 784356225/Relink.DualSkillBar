using System.Runtime.InteropServices;
using static DualSkillBar.KeysDown;

namespace DualSkillBar;

// Low word of each 70-action bitset. High words, axes and mouse data are
// untouched. The numbers here are gameplay actions, not key/scan codes.
[StructLayout(LayoutKind.Explicit, Size = 0x68)]
internal struct ActionSample
{
    [FieldOffset(0x00)] internal ulong Held;
    [FieldOffset(0x10)] internal ulong Pressed;
    [FieldOffset(0x20)] internal ulong Released;
    [FieldOffset(0x30)] internal ulong Repeat;
    [FieldOffset(0x58)] internal uint PadHeld;
    [FieldOffset(0x5c)] internal uint PadPressed;
    [FieldOffset(0x63)] internal byte KeyboardGuard;

    // Native slot order left/top/right/bottom = 15/18/16/17.
    internal static ReadOnlySpan<int> Actions => [10, 19, 15, 18, 16, 17];
    internal static ReadOnlySpan<KeysDown> Keys => [LB, RB, X, Y, B, A];

    internal readonly KeysDown Decode(ReadOnlySpan<uint> bindings)
    {
        KeysDown result = None;
        for (int i = 0; i < Actions.Length; i++)
        {
            int id = Actions[i];
            if ((Held & (1UL << id)) == 0) continue;
            // A shoulder preset can reuse the guard button for a primary
            // ability. Guard alone must never be interpreted as a chord.
            if (i >= 2 && (PadHeld & bindings[10] & bindings[id]) != 0) continue;
            result |= Keys[i];
        }
        return result;
    }
}

internal sealed class ActionFilter
{
    private ulong suppressed, forwarded;
    internal void Reset() => suppressed = forwarded = 0;

    // A keyboard ability shortcut also asserts Show Abilities on the same
    // frame. That's not a request to switch bars. A separately held primary
    // modifier or an actual pad primary button still has priority.
    internal KeysDown Process(ref ActionSample sample, ReadOnlySpan<uint> bindings,
                              KeysDown previous, Combat gate, long now)
    {
        var raw = Resolve(sample, bindings, previous);
        bool autoPrimary = (raw & RB) == 0 && (sample.Held & (1UL << 19)) != 0;
        var consumed = raw & ~gate.Filter(raw, now, out int slot);
        if (autoPrimary && (consumed & Faces) != 0) consumed |= RB;
        // Keep the logical ability bit only. Restoring the physical pad
        // button would also restore attack/jump. The first press is already
        // submitted by UpdatePlayer, subsequent taps go to the native combo.
        ulong hold = slot < 0 ? 0 : 1UL << ActionSample.Actions[slot + 2];
        ulong taps = slot == gate.ActiveSlot ? hold : 0;
        ulong pressed = sample.Pressed & taps, repeat = sample.Repeat & taps;
        ulong released = sample.Released & forwarded;
        Apply(ref sample, consumed, bindings);
        sample.Held |= hold;
        sample.Pressed |= pressed;
        sample.Repeat |= repeat;
        sample.Released |= released;
        forwarded = hold;
        return raw;
    }

    private KeysDown Resolve(in ActionSample sample, ReadOnlySpan<uint> bindings, KeysDown previous)
    {
        var keys = sample.Decode(bindings);
        if ((keys & RB) == 0 || (keys & Faces) == 0 || (previous & RB) != 0 ||
            (sample.PadHeld & bindings[19]) != 0) return keys;
        if ((keys & LB) == 0 && (suppressed & (1UL << 19)) == 0) return keys;
        for (int i = 2; i < ActionSample.Actions.Length; i++)
        {
            if ((keys & ActionSample.Keys[i]) != 0 &&
                (sample.PadHeld & bindings[ActionSample.Actions[i]]) == 0)
                return keys & ~RB;
        }
        return keys;
    }

    private void Apply(ref ActionSample sample, KeysDown consumed, ReadOnlySpan<uint> bindings)
    {
        ulong mute = 0;
        uint physical = 0;
        for (int i = 0; i < ActionSample.Actions.Length; i++)
        {
            if ((consumed & ActionSample.Keys[i]) == 0) continue;
            int id = ActionSample.Actions[i];
            mute |= 1UL << id;
            physical |= bindings[id] & (sample.PadHeld | sample.PadPressed);
        }
        // A pad button also maps to attack, jump, etc. Suppress its aliases
        // only if it was physically down. Keyboard slots do not share them.
        if (physical != 0)
        {
            for (int i = 0; i < bindings.Length; i++)
                if ((bindings[i] & physical) != 0) mute |= 1UL << i;
            sample.PadHeld &= ~physical;
            sample.PadPressed &= ~physical;
        }
        if ((consumed & LB) != 0) sample.KeyboardGuard = 0;
        sample.Held &= ~mute;
        sample.Pressed &= ~mute;
        sample.Repeat &= ~mute;
        sample.Released &= ~(mute | suppressed);
        suppressed = mute;
    }
}
