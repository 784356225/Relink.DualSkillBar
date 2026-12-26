using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.Enums;
using X64 = Reloaded.Hooks.Definitions.X64;
using static DualSkillBar.GameMemory;

namespace DualSkillBar;

public sealed partial class Mod
{
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate byte Available(nint actor, uint mask, byte full);
    [X64.Function(X64.CallingConventions.Microsoft), UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate byte InReach(nint component, uint mask);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint SelectCallback(nint a, nint b, nint c, nint d);
    private IHook<Available>? availableHook;
    private IHook<InReach>? rangeHook;
    private readonly List<(IAsmHook Hook, SelectCallback Callback)> aiSites = new();

    private void EnableAi(IReloadedHooks hooks)
    {
        // Each site begins with exactly one seven-byte load. The registers
        // listed below are live at these locations on the pinned 2.1.1 EXE.
        void Site(int offset, string expected, string setup, SelectCallback callback, bool replaceEnd = false)
        {
            var bytes = Convert.FromHexString(expected);
            for (int i = 0; i < bytes.Length; ++i)
                if (Marshal.ReadByte(image + offset + i) != bytes[i]) throw new InvalidOperationException($"AI site {offset:X} changed");
            nint target = Marshal.GetFunctionPointerForDelegate(callback);
            var hook = hooks.CreateAsmHook(CallbackAsm(target, setup, replaceEnd), image + offset,
                AsmHookBehaviour.ExecuteFirst, bytes.Length);
            aiSites.Add((hook, callback));
        }
        Site(0xC97AF4, "498B96A8000000", "mov rcx, rbx\nmov rdx, r14", ExecuteRequest);
        Site(0xCA006F, "4C8B8500070000", "mov rcx, rbp", SelectRequest);
        Site(0xCB476B, "4C8BB548030000", "mov rcx, rdi\nmov rdx, rsi\nmov r8, [rbp+0x348]\nmov r9, rbx", SelectDirect, true);
        availableHook = hooks.CreateHook<Available>(HasAbility, image + 0xBEDC00);
        rangeHook = hooks.CreateHook<InReach>(HasInRange, image + 0xA56460);
        foreach (var site in aiSites)
        {
            site.Hook.Activate();
            // Reloaded.Hooks 4.3.2 installs the patch in Activate but only
            // updates its public IsEnabled flag in Enable or Disable.
            if (!site.Hook.IsEnabled) site.Hook.Enable();
        }
        availableHook.Activate();
        rangeHook.Activate();
        aiEnabled = true;
    }

    // At all three instruction boundaries RSP is 16-byte aligned. Reserve
    // shadow space and save the volatile Win64 registers. Subsequent CMP/ADD
    // instructions overwrite flags before any conditional branch.
    internal static string CallbackAsm(nint target, string setup, bool replaceEnd) => $"""
        use64
        sub rsp, 0xC0
        mov [rsp+0x20], rax
        mov [rsp+0x28], rcx
        mov [rsp+0x30], rdx
        mov [rsp+0x38], r8
        mov [rsp+0x40], r9
        mov [rsp+0x48], r10
        mov [rsp+0x50], r11
        movdqu [rsp+0x60], xmm0
        movdqu [rsp+0x70], xmm1
        movdqu [rsp+0x80], xmm2
        movdqu [rsp+0x90], xmm3
        movdqu [rsp+0xA0], xmm4
        movdqu [rsp+0xB0], xmm5
        {setup}
        mov rax, 0x{target:X}
        call rax
        {(replaceEnd ? "mov rbx, rax" : "")}
        movdqu xmm5, [rsp+0xB0]
        movdqu xmm4, [rsp+0xA0]
        movdqu xmm3, [rsp+0x90]
        movdqu xmm2, [rsp+0x80]
        movdqu xmm1, [rsp+0x70]
        movdqu xmm0, [rsp+0x60]
        mov r11, [rsp+0x50]
        mov r10, [rsp+0x48]
        mov r9, [rsp+0x40]
        mov r8, [rsp+0x38]
        mov rdx, [rsp+0x30]
        mov rcx, [rsp+0x28]
        mov rax, [rsp+0x20]
        add rsp, 0xC0
        """;

    private byte HasAbility(nint actor, uint mask, byte full)
    {
        byte original = availableHook!.OriginalFunction(actor, mask, full);
        return original != 0 || Evaluate(actor, AiStage.Available, mask, full: (full & 1) != 0) ? (byte)1 : (byte)0;
    }

    private byte HasInRange(nint component, uint mask)
    {
        byte original = rangeHook!.OriginalFunction(component, mask);
        return original != 0 || Evaluate(Ref(component + 0x10), AiStage.InRange, mask) ? (byte)1 : (byte)0;
    }

    private nint SelectDirect(nint actor, nint node, nint begin, nint end) =>
        Evaluate(actor, AiStage.Direct, Id(node + 0x48), node, begin, end, full: (Id(node + 0x56) & 0xFFFF) != 0) ? begin : end;

    private unsafe nint SelectRequest(nint frame, nint unused1, nint unused2, nint unused3)
    {
        nint begin = Ref(frame + 0x700);
        if (Evaluate(Ref(frame + 0x6F8), AiStage.Request, Id(frame + 0x6C4), begin: begin,
            end: Ref(frame + 0x6F0), tags: Ref(frame + 0x6D0), board: Ref(frame + 0x6D8)))
            *(nint*)(frame + 0x6F0) = begin; // empty list follows native cleanup, no second selection
        return 0;
    }

    private nint ExecuteRequest(nint actor, nint component, nint unused1, nint unused2)
    {
        Evaluate(actor, AiStage.Execute, 0, board: component + 0x10);
        return 0;
    }

    private static uint RequestedAction(nint board)
    {
        // Native blackboard bucket for ActionKey (C97AF4). Bound collision chains.
        nint end = Ref(board + 0x88), buckets = Ref(board + 0x98);
        uint mask = Id(board + 0xB0);
        if (end == 0 || buckets == 0 || mask > 0xFFFFFF) return 0;
        nint bucket = buckets + (int)(0xB4177D4F1EE5F0A4UL & (2UL * mask)) * 8;
        nint last = Ref(bucket), node = Ref(bucket + 8);
        for (int i = 0; i < 64 && node != 0 && node != end; ++i)
        {
            if (Id(node + 0x10) == ActionKey) return Id(node + 0x14);
            if (node == last) break;
            node = Ref(node + 8);
        }
        return 0;
    }

    private bool Evaluate(nint actor, AiStage stage, uint mask, nint node = 0, nint begin = 0,
        nint end = 0, nint tags = 0, nint board = 0, bool full = false)
    {
        try
        {
            if (!AiPlaying()) return false;
            int index = PartyIndex(actor);
            if (index < 0) return false;
            var member = party[index];
            if (!Monitor.TryEnter(member.Timer)) return false;
            try
            {
                if (member.Busy || (index == 0 && gate.ManualBusy)) return false;
                member.Busy = true;
                try
                {
                    long now = Environment.TickCount64;
                    var id = member.Identity;
                    var binding = member.Binding;
                    if (member.Seen == 0 || now - member.Seen > 150 || now > member.RefreshAt ||
                        id.Actor != actor || id.Owner != NativeActor.Owner(actor) ||
                        id.Entity != Ref(image + 0x712F908 + 24 * index) || id.Generation != Ref(image + 0x712F910 + 24 * index) ||
                        member.Timer.Slots == Loadout.Empty || member.Timer.Awaiting ||
                        !profiles.TryGet(id.Owner, out var saved) || saved != binding.Saved ||
                        !NativeActor.TryTable(actor, out var table, out int count) || table != binding.Table || count != binding.Count ||
                        binding.Equipped != NativeActor.Equipped(actor) || binding.Primary != NativeActor.PrimaryActions(actor) ||
                        binding.Active != NativeActor.Current(actor)) return false;
                    if (stage == AiStage.Execute)
                    {
                        var request = member.Requested;
                        if (!request.Skill.Valid || now - request.Started is < 0 or > 2000 ||
                            RequestedAction(board) != request.Skill.Action ||
                            !EligibleAi(member, index, actor, table, request.Slot, stage, 0, 0, false, now, out var choice) ||
                            choice.Skill != request.Skill) return false;
                        DispatchAi(member, actor, choice, now, 0);
                        return true;
                    }
                    if (stage is AiStage.Direct or AiStage.Request) member.Requested = default;
                    return ChooseAi(member, index, actor, table, now, stage, mask, node, begin, end, tags, board, full);
                }
                finally { member.Busy = false; }
            }
            finally { Monitor.Exit(member.Timer); }
        }
        catch (Exception) { aiEnabled = false; return false; }
    }
}
