using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace RackTide.Runtime;

// Restore the managed forwarding overload when Unity's stripped private counter
// makes the upstream unstripper replace it with a NotSupportedException stub.
// The native control-ID allocator remains the existing generated wrapper.
internal static class ManagedUiRepair
{
    public static bool Repair(string path)
    {
        using var module = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
        var type = module.Types.Single(t => t.FullName == "UnityEngine.GUIUtility");
        var changed = RepairCounter(module, type);
        changed |= RepairFocus(module, type);
        if (!changed) return false;
        var temporary = path + ".racktide-tmp";
        module.Write(temporary);
        File.Move(temporary, path, overwrite: true);
        return true;
    }
    static bool Stub(MethodDefinition method) => method.HasBody && method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && Equals(i.Operand, "Method unstripping failed"));
    static bool RepairCounter(ModuleDefinition module, TypeDefinition type)
    {
        var method = type.Methods.Single(m => m.Name == "GetControlID" && m.Parameters.Count == 3 && m.Parameters[0].ParameterType.FullName == "System.Int32");
        if (!Stub(method)) return false;
        var native = type.Methods.Single(m => m.Name == "Internal_GetControlID" && m.Parameters.Count == 3);
        if (!native.HasBody || native.Body.Instructions.Any(i => i.OpCode == OpCodes.Throw)) throw new NotSupportedException("Native GUI control-ID wrapper is unavailable.");
        var counter = type.Fields.SingleOrDefault(f => f.Name == "s_ControlCount");
        if (counter == null) { counter = new FieldDefinition("s_ControlCount", FieldAttributes.Private | FieldAttributes.Static, module.TypeSystem.Int32); type.Fields.Add(counter); }
        if (!counter.IsStatic || counter.FieldType.FullName != "System.Int32") throw new NotSupportedException("Unexpected GUI control counter layout.");
        method.Body = new MethodBody(method);
        var il = method.Body.GetILProcessor();
        il.Emit(OpCodes.Ldsfld, counter); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Add); il.Emit(OpCodes.Stsfld, counter);
        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Call, native); il.Emit(OpCodes.Ret);
        return true;
    }
    static bool RepairFocus(ModuleDefinition module, TypeDefinition type)
    {
        var method = type.Methods.SingleOrDefault(m => m.Name == "HasKeyFocus" && m.Parameters.Count == 1);
        if (method == null || !Stub(method)) return false;
        var keyboard = type.Methods.Single(m => m.Name == "get_keyboardControl" && m.Parameters.Count == 0);
        if (Stub(keyboard)) throw new NotSupportedException("Native GUI keyboard-focus wrapper is unavailable.");
        var callbackType = module.ImportReference(typeof(Func<bool>));
        var callback = type.Fields.SingleOrDefault(f => f.Name == "s_HasCurrentWindowKeyFocusFunc");
        if (callback == null) { callback = new FieldDefinition("s_HasCurrentWindowKeyFocusFunc", FieldAttributes.Private | FieldAttributes.Static, callbackType); type.Fields.Add(callback); }
        if (!callback.IsStatic || callback.FieldType.FullName != callbackType.FullName) throw new NotSupportedException("Unexpected GUI focus callback layout.");
        method.Body = new MethodBody(method); var il = method.Body.GetILProcessor();
        var noFocus = Instruction.Create(OpCodes.Ldc_I4_0);
        var invoke = Instruction.Create(OpCodes.Ldsfld, callback);
        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, keyboard); il.Emit(OpCodes.Bne_Un, noFocus);
        il.Emit(OpCodes.Ldsfld, callback); il.Emit(OpCodes.Brtrue, invoke); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Ret);
        il.Append(invoke); il.Emit(OpCodes.Callvirt, module.ImportReference(typeof(Func<bool>).GetMethod("Invoke")!)); il.Emit(OpCodes.Ret);
        il.Append(noFocus); il.Emit(OpCodes.Ret);
        return true;
    }
}
