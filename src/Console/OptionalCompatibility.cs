using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using MelonLoader;

namespace RackPilot;

static class OptionalCompatibility
{
    public static void Install(HarmonyLib.Harmony harmony)
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "RealSwitches");
        if (assembly == null || assembly.GetName().Version != new Version(1,4,4,0)) return;
        // Only this known parser: its type/object tables and geometry hashes were
        // checked against the new game's four stock chassis without native writes.
        if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))) != "CE0716525BE4A2C131BF7BE34CC7A6B7CF5C3A6B032FF8E1178AA44F3D92A770") return;
        var type = assembly.GetType("RealSwitches.RackMeshSource", throwOnError: true)!;
        var constructor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new[] {typeof(string), typeof(IEnumerable<string>)}, null)
            ?? throw new MissingMethodException("Known Real Switches asset parser constructor is missing.");
        harmony.Patch(constructor, transpiler: new HarmonyMethod(typeof(OptionalCompatibility), nameof(HeaderVersions)));
        MelonLogger.Msg("Real Switches 1.4.4 compatibility: Unity asset headers 22 and 23 accepted; geometry verification is retained.");
    }
    static IEnumerable<CodeInstruction> HeaderVersions(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var matches = Enumerable.Range(0, code.Count - 1).Where(i =>
            (code[i].opcode == OpCodes.Ldc_I4 || code[i].opcode == OpCodes.Ldc_I4_S) && Convert.ToInt32(code[i].operand) == 22 &&
            (code[i+1].opcode == OpCodes.Bne_Un || code[i+1].opcode == OpCodes.Bne_Un_S)).ToArray();
        if (matches.Length != 1) throw new NotSupportedException("Known Real Switches header comparison changed.");
        var at = matches[0]; var mask = new CodeInstruction(OpCodes.Ldc_I4, -2);
        mask.labels.AddRange(code[at].labels); code[at].labels.Clear();
        mask.blocks.AddRange(code[at].blocks); code[at].blocks.Clear();
        // (version & ~1) == 22 accepts exactly 22 or 23, no newer formats.
        code.InsertRange(at, new[] { mask, new CodeInstruction(OpCodes.And) });
        return code;
    }
}
