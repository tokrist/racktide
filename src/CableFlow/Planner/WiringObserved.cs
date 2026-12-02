using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace RackAutoCableFix.Wiring;

internal static class WiringObserved
{
    internal sealed record Geometry(string Color,V3[] Points);
    internal static readonly Dictionary<int,Geometry> Cables=new();
    public static void Install(HarmonyLib.Harmony harmony)
    {
        foreach(var pair in new[]{("LoadCable",nameof(Loaded)),("SetCableColor",nameof(Colored)),("AssignNewPosition",nameof(Assigned)),("DiscardCable",nameof(Removed)),("RemovePosition",nameof(Removed))})
        {
            var original=AccessTools.Method(typeof(CablePositions),pair.Item1)??throw new MissingMethodException(pair.Item1);
            harmony.Patch(original,postfix:new HarmonyMethod(AccessTools.Method(typeof(WiringObserved),pair.Item2)));
        }
    }
    static void Loaded(CableSaveData cableData)
    {
        try
        {
            if(cableData?.waypoints==null||cableData.waypoints.Count>8192)return;
            var points=new V3[cableData.waypoints.Count];for(var i=0;i<points.Length;i++){var p=cableData.waypoints[i];points[i]=new(p.x,p.y,p.z);}
            Cables[cableData.cableID]=new("#"+ColorUtility.ToHtmlStringRGB(cableData.cableColor),points);
        }catch(Exception ex){MelonLogger.Warning("CableFlow could not observe a loaded cable: "+ex.Message);}
    }
    static void Colored(int cableId,Color color)
    {
        var old=Cables.GetValueOrDefault(cableId);Cables[cableId]=new("#"+ColorUtility.ToHtmlStringRGB(color),old?.Points??Array.Empty<V3>());
    }
    static void Assigned(int cableId,Transform linkTransform,bool isStartPoint,bool isEndPoint)
    {
        if(linkTransform==null)return;var old=Cables.GetValueOrDefault(cableId);var p=linkTransform.position;
        var previous=isStartPoint?Array.Empty<V3>():old?.Points??Array.Empty<V3>();
        if(previous.Length>=8192)return;
        Cables[cableId]=new(old?.Color??"",previous.Append(new V3(p.x,p.y,p.z)).ToArray());
    }
    static void Removed(int cableId)=>Cables.Remove(cableId);
}
