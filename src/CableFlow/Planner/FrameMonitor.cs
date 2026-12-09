namespace RackAutoCableFix.Wiring;

// Update intervals are main-loop observations, not GPU present timings. This
// stores scalar counters only; normal frames allocate no objects or log lines.
public sealed class FrameMonitor
{
    public sealed record SlowFrame(double AtMs,double FrameMs,double PreviousModMs);
    readonly System.Collections.Concurrent.ConcurrentQueue<SlowFrame> recent=new();
    public SlowFrame[] RecentSlowFrames=>recent.ToArray();
    double previous;
    public long Frames {get;private set;}
    public long Over50Ms {get;private set;}
    public long Over100Ms {get;private set;}
    public double LastFrameMs {get;private set;}
    public double MaxFrameMs {get;private set;}
    public double LastModMs {get;private set;}
    public double MaxModMs {get;private set;}
    public void Begin(double milliseconds,bool active)
    {
        if(!active){previous=0;return;}
        if(previous>0)
        {
            LastFrameMs=Math.Max(0,milliseconds-previous);MaxFrameMs=Math.Max(MaxFrameMs,LastFrameMs);Frames++;
            if(LastFrameMs>50){Over50Ms++;recent.Enqueue(new(milliseconds,LastFrameMs,LastModMs));while(recent.Count>32)recent.TryDequeue(out _);}
            if(LastFrameMs>100)Over100Ms++;
        }
        previous=milliseconds;
    }
    public void End(double milliseconds){LastModMs=Math.Max(0,milliseconds);MaxModMs=Math.Max(MaxModMs,LastModMs);}
}
