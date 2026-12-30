using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Test only (docs/handoff/desimsave-repro-1211.md): ts3fixes fades NPCs out the way clouding does, then a timed save starts in the
    // same task slice. Only Sims that ts3fixes calls eligible (never household, selected or unknown scope; UdFade refuses them too).
    //   desim_save {fade: N, doom: M, name: "save"}   M NPCs are destroyed and not disposed, DsBeforeSave must make them; N more fade; save
    //   desim_save {}                                 the last call's result
    public static partial class Handlers
    {
        delegate bool DvEligible(Sim s);
        delegate void DvFade(Sim s);
        delegate string DvBeforeSave(bool travel, string kind);
        static Dictionary<string, object> sDvLast;

        static void RegisterDesimSave() { Dispatcher.Register("desim_save", DesimSave); }

        static Delegate DvBind(Type t, string method)
        {
            Type f = FindType("Ts3Fixes.Fixes");
            MethodInfo m = f == null ? null : f.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m != null) return Delegate.CreateDelegate(t, m);
            throw new McpException("no Ts3Fixes.Fixes." + method + " in this build");
        }

        static List<SimDescription> DvFadeOut(int count, List<object> ids)
        {
            List<SimDescription> l = new List<SimDescription>();
            if (count == 0) return l;
            DvEligible ok = (DvEligible)DvBind(typeof(DvEligible), "UhEligible");
            DvFade fade = (DvFade)DvBind(typeof(DvFade), "UdFade");
            foreach (Sim s in new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>()))
            {
                if (l.Count >= count) break;
                SimDescription d = s.SimDescription;
                if (!ok(s) || d.CreatedSim != s || d.Household == Household.ActiveHousehold || d.LotHome == null || d.AssignedRole != null || d.IsGenie || d.IsImaginaryFriend || ids.Contains(Util.Id(d.SimDescriptionId))) continue;
                fade(s);
                l.Add(d);
                ids.Add(Util.Id(d.SimDescriptionId));
            }
            return l;
        }

        static object DesimSave(Args a)
        {
            if (!a.Has("fade") && !a.Has("name")) { if (sDvLast == null) throw new McpException("no desim_save yet"); return sDvLast; }
            if (sDvLast != null && !(bool)sDvLast["done"]) throw new McpException("desim_save is still running");
            IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
            string name = a.Has("name") ? a.Str("name") : null;
            if (name != null && !name.StartsWith("Repro-")) throw new McpException("test saves only: Repro-*");
            if (name != null && (om.SaveGameInProgress || UIManager.GetModalWindow() != null || !om.CanSaveGame())) throw new McpException("the game cannot save right now");
            int nFade = (int)a.Double("fade", 0), nDoom = (int)a.Double("doom", 0);
            Dictionary<string, object> r = Util.Obj();
            sDvLast = r;
            r["done"] = false;
            RunAsync("desim_save " + name, delegate
            {
                try
                {
                    List<object> ids = new List<object>();
                    r["ids"] = ids;
                    int doomed = 0, remade = 0, mid = 0;
                    List<SimDescription> l = DvFadeOut(nDoom, ids);
                    foreach (SimDescription d in l)
                    {
                        Sim s = d.CreatedSim;
                        s.Destroy();
                        if (d.CreatedSim == s && !Sims3.SimIFace.Objects.IsValid(s.ObjectId)) doomed++;
                    }
                    if (l.Count > 0)
                    {
                        // same slice: no drain between the destroys and the fix's pass
                        ((DvBeforeSave)DvBind(typeof(DvBeforeSave), "DsBeforeSave"))(false, "probe");
                        foreach (SimDescription d in l) if (d.CreatedSim != null && Sims3.SimIFace.Objects.IsValid(d.CreatedSim.ObjectId)) remade++;
                    }
                    foreach (SimDescription d in DvFadeOut(nFade, ids)) if (d.CreatedSim != null && Sims3.SimIFace.Objects.IsValid(d.CreatedSim.ObjectId)) mid++;
                    r["doomed"] = doomed; r["remade"] = remade; r["mid"] = mid;
                    if (name != null)
                    {
                        om.SaveName = name;
                        sAgentSavePending = true;
                        sAgentSaveAt = System.Environment.TickCount;
                        int t0 = System.Environment.TickCount;
                        r["saved"] = om.SaveGame(true, true, false);   // on this task, as EA's SaveGameTask does it
                        r["save_ms"] = System.Environment.TickCount - t0;
                    }
                }
                catch (Exception e) { r["error"] = e.GetType().Name + ": " + e.Message; }
                finally { r["done"] = true; }
            });
            return r;
        }
    }
}
