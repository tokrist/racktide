using Mono.Cecil;
using Mono.Cecil.Cil;
using RackTide.Runtime;
if (args.Length == 2 && args[0] == "--components") { Console.WriteLine("Restored constraints: " + GeneratedMethodRepair.Repair(args[1])); return; }
if (args.Length == 1) { Console.WriteLine(ManagedUiRepair.Repair(args[0]) ? "Repaired GUI forwarding" : "Already compatible"); return; }
var checks = 0;
void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
ComponentChecks.Run(Check);
var file = Path.GetTempFileName();
try
{
    using (var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("RackTideUiFixture" + Guid.NewGuid().ToString("N"), new Version(1,0)), "Fixture", ModuleKind.Dll))
    {
        var m = assembly.MainModule;
        var type = new TypeDefinition("UnityEngine", "GUIUtility", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, m.TypeSystem.Object); m.Types.Add(type);
        MethodDefinition Method(string name)
        {
            var result = new MethodDefinition(name, MethodAttributes.Public | MethodAttributes.Static, m.TypeSystem.Int32);
            for (var i = 0; i < 3; i++) result.Parameters.Add(new ParameterDefinition(m.TypeSystem.Int32));
            type.Methods.Add(result); return result;
        }
        var native = Method("Internal_GetControlID"); var n = native.Body.GetILProcessor(); n.Emit(OpCodes.Ldc_I4,42); n.Emit(OpCodes.Ret);
        var stub = Method("GetControlID"); var il = stub.Body.GetILProcessor(); il.Emit(OpCodes.Ldstr,"Method unstripping failed"); il.Emit(OpCodes.Newobj,m.ImportReference(typeof(NotSupportedException).GetConstructor(new[]{typeof(string)})!)); il.Emit(OpCodes.Throw);
        var keyboard = new MethodDefinition("get_keyboardControl", MethodAttributes.Public | MethodAttributes.Static, m.TypeSystem.Int32); type.Methods.Add(keyboard); var k = keyboard.Body.GetILProcessor(); k.Emit(OpCodes.Ldc_I4,42); k.Emit(OpCodes.Ret);
        var focus = new MethodDefinition("HasKeyFocus", MethodAttributes.Public | MethodAttributes.Static, m.TypeSystem.Boolean); focus.Parameters.Add(new ParameterDefinition(m.TypeSystem.Int32)); type.Methods.Add(focus);
        var f = focus.Body.GetILProcessor(); f.Emit(OpCodes.Ldstr,"Method unstripping failed"); f.Emit(OpCodes.Newobj,m.ImportReference(typeof(NotSupportedException).GetConstructor(new[]{typeof(string)})!)); f.Emit(OpCodes.Throw);
        assembly.Write(file);
    }
    Check(ManagedUiRepair.Repair(file), "Repair the upstream failure stub");
    Check(!ManagedUiRepair.Repair(file), "Do not rewrite an already working forwarding body");
    using (var m = ModuleDefinition.ReadModule(file))
    {
        var type = m.Types.Single(t=>t.Name=="GUIUtility");
        Check(type.Fields.Count(f=>f.Name=="s_ControlCount")==1, "Own exactly one managed counter");
        Check(type.Methods.Single(m=>m.Name=="GetControlID").Body.Instructions.Any(i=>i.OpCode==OpCodes.Call&&i.Operand is MethodReference r&&r.Name=="Internal_GetControlID"), "Keep native allocation as the forwarding target");
    }
    var loaded = System.Reflection.Assembly.Load(File.ReadAllBytes(file)); var t = loaded.GetType("UnityEngine.GUIUtility")!;
    var get = t.GetMethod("GetControlID")!;
    Check((int)get.Invoke(null,new object[]{1,2,3})! == 42 && (int)get.Invoke(null,new object[]{4,5,6})! == 42, "Repaired IL forwards calls and returns the allocator result");
    Check(Convert.ToInt32(t.GetField("s_ControlCount", System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.GetValue(null)) == 2,"Preserve the managed call counter");
    var hasFocus=t.GetMethod("HasKeyFocus")!;
    Check((bool)hasFocus.Invoke(null,new object[]{42})! && !(bool)hasFocus.Invoke(null,new object[]{41})!, "Only the current native control has keyboard focus");
    t.GetField("s_HasCurrentWindowKeyFocusFunc", System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.SetValue(null,new Func<bool>(()=>false));
    Check(!(bool)hasFocus.Invoke(null,new object[]{42})!, "Respect an installed current-window focus callback");
    Console.WriteLine($"PASS: {checks} managed UI compatibility checks.");
}
finally { File.Delete(file); File.Delete(file+".racktide-tmp"); }
