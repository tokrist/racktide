using Mono.Cecil;
using Mono.Cecil.Cil;
using RackTide.Runtime;

static class ComponentChecks
{
    public static void Run(Action<bool,string> check)
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var a = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("ComponentFixture"+Guid.NewGuid().ToString("N"),new Version(1,0)),"Fixture",ModuleKind.Dll))
            {
                var m=a.MainModule;
                var native=new TypeDefinition("Il2CppInterop.Runtime.InteropTypes","Il2CppObjectBase",TypeAttributes.Public,m.TypeSystem.Object);m.Types.Add(native);
                MethodDefinition Constructor(TypeDefinition type, MethodReference parent)
                {
                    var c=new MethodDefinition(".ctor",MethodAttributes.Public|MethodAttributes.SpecialName|MethodAttributes.RTSpecialName,m.TypeSystem.Void);type.Methods.Add(c);
                    var il=c.Body.GetILProcessor();il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Call,parent);il.Emit(OpCodes.Ret);return c;
                }
                var nc=Constructor(native,m.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes)!));
                var cast=new MethodDefinition("Cast",MethodAttributes.Public,m.TypeSystem.Void);native.Methods.Add(cast);var castT=new GenericParameter("T",cast);castT.Constraints.Add(new GenericParameterConstraint(native));cast.GenericParameters.Add(castT);cast.ReturnType=castT;
                var ci=cast.Body.GetILProcessor();ci.Emit(OpCodes.Ldnull);ci.Emit(OpCodes.Ret);
                var component=new TypeDefinition("UnityEngine","Component",TypeAttributes.Public,native);m.Types.Add(component);Constructor(component,nc);
                var wrapper=new MethodDefinition("GetComponentInChildren",MethodAttributes.Public,m.TypeSystem.Void);component.Methods.Add(wrapper);var t=new GenericParameter("T",wrapper);wrapper.GenericParameters.Add(t);wrapper.ReturnType=t;wrapper.Parameters.Add(new ParameterDefinition(m.TypeSystem.Boolean));
                var call=new GenericInstanceMethod(cast);call.GenericArguments.Add(t);var wi=wrapper.Body.GetILProcessor();wi.Emit(OpCodes.Ldarg_0);wi.Emit(OpCodes.Call,call);wi.Emit(OpCodes.Ret);
                a.Write(path);
            }
            check(GeneratedMethodRepair.Repair(path)==1,"Restore the missing constraint on a component forwarding wrapper");
            check(GeneratedMethodRepair.Repair(path)==0,"Component repair is idempotent");
            var loaded=System.Reflection.Assembly.Load(File.ReadAllBytes(path));var type=loaded.GetType("UnityEngine.Component")!;var method=type.GetMethod("GetComponentInChildren")!;
            check(method.MakeGenericMethod(type).Invoke(Activator.CreateInstance(type),new object[]{true})==null,"Repaired generic wrapper passes CLR verification and calls its target");
            var rejected=false;try{method.MakeGenericMethod(typeof(string));}catch(ArgumentException){rejected=true;}
            check(rejected,"Non-native type arguments remain rejected");
        }
        finally { File.Delete(path); File.Delete(path+".racktide-tmp"); }
    }
}
