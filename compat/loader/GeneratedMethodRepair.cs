using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace RackTide.Runtime;

internal static class GeneratedMethodRepair
{
    // The unstripper emits Cast<T>() but drops that method's required base-class
    // constraint from some generic component forwarding overloads. Restore the
    // constraint on the managed wrapper; never weaken the runtime's Cast guard.
    public static int Repair(string path)
    {
        using var module = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
        var changed = 0;
        foreach (var type in module.Types.Where(t => t.FullName is "UnityEngine.Component" or "UnityEngine.GameObject"))
        foreach (var method in type.Methods.Where(m => m.HasGenericParameters && m.HasBody && m.Name.StartsWith("GetComponent", StringComparison.Ordinal)))
        foreach (var call in method.Body.Instructions.Select(i => i.Operand).OfType<GenericInstanceMethod>().Where(m => m.Name == "Cast" && m.DeclaringType.FullName == "Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase"))
        foreach (var parameter in call.GenericArguments.OfType<GenericParameter>().Where(g => ReferenceEquals(g.Owner, method)))
        {
            if (parameter.Constraints.Any(c => c.ConstraintType.FullName == call.DeclaringType.FullName)) continue;
            parameter.Constraints.Add(new GenericParameterConstraint(module.ImportReference(call.DeclaringType)));
            changed++;
        }
        if (changed > 0) { var temporary = path + ".racktide-tmp"; module.Write(temporary); File.Move(temporary, path, overwrite: true); }
        return changed;
    }
}
