namespace DualSkillBar;

// Values are XINPUT_GAMEPAD.wButtons bits, not the order of native slots.
[Flags]
internal enum KeysDown : ushort
{
    None = 0, LB = 0x100, RB = 0x200,
    X = 0x4000, Y = 0x8000, A = 0x1000, B = 0x2000,
    Faces = X | Y | A | B
}

internal sealed class Chords
{
    private KeysDown? previous;

    // Start neutral after disconnect, focus changes or a menu transition. A held
    // attack must not become a new press when the player adds LB afterwards.
    internal KeysDown Update(KeysDown? sample)
    {
        var last = previous;
        previous = sample;
        if (last is null || sample is not { } now || (now & (KeysDown.LB | KeysDown.RB)) != KeysDown.LB)
            return KeysDown.None;
        var face = now & KeysDown.Faces;
        return face is KeysDown.X or KeysDown.Y or KeysDown.A or KeysDown.B && (last.Value & face) == 0
            ? face : KeysDown.None;
    }
}
