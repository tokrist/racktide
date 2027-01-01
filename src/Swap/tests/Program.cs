using QuickSwap;
if (args.Length != 0)
{
    if (args.Length != 2) throw new ArgumentException("Expected QuickSwap.dll and UnityEngine.IMGUIModule.dll paths.");
    GuiCompatibility.Check(args[0], args[1]);
    Console.WriteLine("PASS: Swap avoids stripped IMGUI control and focus helpers.");
    return;
}

var checks = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
void Reject(Action run, string name) { try { run(); } catch { checks++; return; } throw new Exception(name); }
Check(SwapTransaction.RatedSeconds(6) == 21600, "Native six-hour rated lifetime");
Check(SwapTransaction.RatedSeconds(12.5) == 45000, "Modded model lifetime comes from its own catalog");
foreach (var value in new[] { -1d, 0, double.NaN, double.PositiveInfinity, double.MaxValue })
    Reject(() => SwapTransaction.RatedSeconds(value), "Invalid catalog lifetime rejected");
SwapTransaction.ValidateSpare(true, false, false, false, false, false, 500, 700);
Check(true, "A used compatible working spare is eligible");
foreach (var invalid in new Action[] {
    () => SwapTransaction.ValidateSpare(false,false,false,false,false,false,500,700),
    () => SwapTransaction.ValidateSpare(true,true,false,false,false,false,500,700),
    () => SwapTransaction.ValidateSpare(true,false,true,false,false,false,500,700),
    () => SwapTransaction.ValidateSpare(true,false,false,true,false,false,500,700),
    () => SwapTransaction.ValidateSpare(true,false,false,false,true,false,500,700),
    () => SwapTransaction.ValidateSpare(true,false,false,false,false,true,500,700),
    () => SwapTransaction.ValidateSpare(true,false,false,false,false,false,0,700),
    () => SwapTransaction.ValidateSpare(true,false,false,false,false,false,500,0) })
    Reject(invalid, "An incompatible, occupied or failed spare is rejected");
var money = 1000; var hardware = "old"; var spare = true; var order = new List<string>();
bool Money(int delta) { order.Add("money:" + delta); if (money + delta < 0) return false; money += delta; return true; }
SwapTransaction.Run(300, Money, () => { order.Add("replace"); hardware = "new"; }, () => hardware = "old", () => order.Add("commit"));
Check(money == 700 && hardware == "new" && order.SequenceEqual(new[]{"money:-300","replace","commit"}), "A purchase charges once before replacement");
Reject(() => SwapTransaction.Run(800, Money, () => hardware = "free", () => hardware = "old", () => spare = false), "Insufficient funds reject before hardware mutation");
Check(hardware == "new" && spare && money == 700, "Rejected payment never consumes a unit or changes hardware");
money = 1000; hardware = "old"; order.Clear();
Reject(() => SwapTransaction.Run(300, Money, () => { hardware = "partial"; throw new Exception("native failure"); }, () => { order.Add("restore"); hardware = "old"; }, () => spare = false), "Native replacement failure propagates");
Check(money == 1000 && hardware == "old" && spare && order.SequenceEqual(new[]{"money:-300","restore","money:300"}), "Partial native changes roll back and payment is refunded before retry");
order.Clear(); hardware = "old";
SwapTransaction.Run(0, Money, () => { order.Add("replace"); hardware = "used spare"; }, () => hardware = "old", () => { order.Add("consume"); spare = false; });
Check(money == 1000 && hardware == "used spare" && !spare && order.SequenceEqual(new[]{"replace","consume"}), "Owned spare mode never touches money and consumes only after verification");
hardware = "old"; spare = true;
Reject(() => SwapTransaction.Run(0, Money, () => { hardware = "partial"; throw new Exception("verification"); }, () => hardware = "old", () => spare = false), "Failed spare replacement propagates");
Check(hardware == "old" && spare && money == 1000, "Failed spare replacement preserves the spare");
Reject(() => SwapTransaction.Run(300, Money, () => hardware = "new", () => hardware = "old", () => throw new Exception("retirement failed")), "Retirement failure propagates");
Check(hardware == "old" && money == 1000, "Retirement failure rolls back the replacement and charge");
Reject(() => SwapTransaction.Run(300, Money, () => throw new Exception("native"), () => throw new Exception("restore"), () => { }), "Rollback failure is reported");
Check(money == 1000, "Payment is refunded even if hardware rollback fails");
Reject(() => SwapTransaction.Run(-1, Money, () => { }, () => { }, () => { }), "Negative prices are rejected");
Console.WriteLine($"PASS: {checks} QuickSwap lifetime, eligibility, purchase, spare consumption and rollback checks.");
