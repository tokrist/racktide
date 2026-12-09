using System;

namespace RackTide.Runtime;

// Stop a broken native feature once, instead of throwing on every Unity frame.
internal sealed class FeatureSafety
{
    readonly string name;
    readonly Action<string> report;
    public bool Disabled { get; private set; }
    public string Error { get; private set; } = "";
    public FeatureSafety(string name, Action<string> report) { this.name = name; this.report = report; }
    public bool Run(Action action, Action? rollback = null)
    {
        if (Disabled) return false;
        try { action(); return true; }
        catch (Exception ex)
        {
            Disabled = true;
            Error = ex.GetBaseException().Message;
            try { rollback?.Invoke(); } catch { }
            try { report(name + " disabled for this session: " + Error); } catch { }
            return false;
        }
    }
}
