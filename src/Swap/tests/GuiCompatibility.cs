using Mono.Cecil;

internal static class GuiCompatibility
{
    // Inspect the compiled calls without loading Unity. A locally repaired loader
    // can hide paths that still fail on another player's generated bindings.
    public static void Check(string swapPath, string imguiPath)
    {
        using var swap = ModuleDefinition.ReadModule(swapPath);
        using var imgui = ModuleDefinition.ReadModule(imguiPath);
        var wrappers = imgui.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName);
        var calls = new Queue<MethodReference>(swap.GetMemberReferences().OfType<MethodReference>());
        var visited = new HashSet<string>();
        while (calls.TryDequeue(out var call))
        {
            if (!wrappers.TryGetValue(call.FullName, out var method) || !visited.Add(call.FullName)) continue;
            if (method.DeclaringType.FullName == "UnityEngine.GUIUtility" &&
                method.Name is "GetControlID" or "HasKeyFocus")
                throw new InvalidOperationException($"Swap reaches a potentially stripped control helper: {method.FullName}");
            if (!method.HasBody) continue;
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.Operand is MethodReference next) calls.Enqueue(next);
                if (instruction.Operand is "Method unstripping failed")
                    throw new InvalidOperationException($"Swap reaches a failed IMGUI binding: {method.FullName}");
            }
        }
        if (visited.Count == 0) throw new InvalidOperationException("No Swap calls resolved against the supplied IMGUI module.");
    }
}
