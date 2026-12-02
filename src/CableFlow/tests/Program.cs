using RackAutoCableFix;
using Mono.Cecil;

var checks = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name);checks++;Console.WriteLine("PASS " + name); }
var choices = new[] { new SfpChoice(0, 1, 10), new SfpChoice(1, 10, 30), new SfpChoice(2, 25, 80), new SfpChoice(3, 400, 200), new SfpChoice(100, 25, 50) };
Check(SfpSelection.Pick(choices, 0, 10, false) == 1, "Required speed uses the cheapest fitting module");
Check(SfpSelection.Pick(choices, 0, 20, false) == 100, "Sparse modded IDs retain cheaper fitting modules");
Check(SfpSelection.Pick(choices, 0, 100, false) == 2, "Unavailable target speed uses the fastest available family");
Check(SfpSelection.Pick(choices, 1, 0, false) == 3, "QSFP uses its compatible native module");
Check(SfpSelection.Pick(choices, 0, 0, false) == 2, "Unknown speed retains the fastest default");
Check(SfpSelection.Pick(choices, 0, 0, true) == 0, "Cheapest preference is retained");
Check(SfpSelection.Pick(Array.Empty<SfpChoice>(), 0, 0, false) == -1, "Unavailable shop module stays unavailable");
var pending = new OnePerFrame<int>();
for (var i = 0; i < 24; i++) pending.Add(i);
var completed = new List<int>();
pending.RunOne(completed.Add);
Check(completed.SequenceEqual(new[] { 0 }) && pending.Count == 23, "A 24-module rack starts only one native insertion per frame");
for (var i = 0; i < 23; i++) pending.RunOne(completed.Add);
pending.RunOne(completed.Add);
Check(completed.SequenceEqual(Enumerable.Range(0, 24)), "All modules complete once, in order, without replay");
pending.Add(99);
try { pending.RunOne(_ => throw new InvalidOperationException()); } catch (InvalidOperationException) { }
Check(pending.Count == 0, "A failed native operation cannot be replayed and charged again");
pending.Add(100);pending.Clear();pending.RunOne(completed.Add);
Check(completed.Count == 24, "Scene cancellation discards old native references");
if (args.Length > 0) {
using var original = AssemblyDefinition.ReadAssembly(args[0]);
var type = original.MainModule.GetType("RackAutoCable.Main");
Check(type != null && type.Methods.Single(m => m.Name == "InsertSfp").Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] { "Il2Cpp.CableLink", "System.Int32", "Il2Cpp.Player" }), "Installed RackAutoCable insertion signature matches");
Check(type!.Fields.Single(f => f.Name == "_queue").FieldType.FullName.StartsWith("System.Collections.Generic.Queue`1<") && type.Fields.Single(f => f.Name == "_sfpsDone").FieldType.FullName == "System.Boolean", "Installed queue and preparation flags match");
Check(new[] { "Step", "Prepare", "Commit", "CancelHold", "OnUpdate", "SfpPrice", "PricePerMetre", "PickSfpType" }.All(n => type.Methods.Count(m => m.Name == n) == 1), "All patched methods have unique targets");
} else Console.WriteLine("Native RackAutoCable signature checks skipped: supply the installed DLL path to run them.");
Console.WriteLine($"{checks} checks passed.");
WiringChecks.Run();
