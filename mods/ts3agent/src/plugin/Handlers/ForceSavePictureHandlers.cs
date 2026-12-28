using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // householdpickeep_force (repro householdpickeep-force, docs/2981).
    //   {op: "run"}    asks three times for the picture of the played household as a save does: again, unchanged, and after the game threw it away
    //   {op: "read"}   how long each of them took. No game is saved.
    public static partial class Handlers
    {
        static Dictionary<string, object> sHpf;

        static void RegisterForceSavePicture() { Dispatcher.Register("householdpickeep_force", ForceSavePicture); }

        static int HpfMs(ulong id)
        {
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Milliseconds);
            try
            {
                w.Start();
                if (!ThumbnailManager.GenerateHouseholdThumbnail(id, id, ThumbnailSizeMask.Large)) throw new McpException("setup: no picture was made");
                return (int)w.GetElapsedTime();
            }
            finally { w.Dispose(); }
        }

        static void HpfRun(Dictionary<string, object> r)
        {
            object model = Sims3.UI.Responder.Instance.OptionsModel;
            FieldInfo saving = model.GetType().GetField("mSaveInProgress", BindingFlags.Instance | BindingFlags.NonPublic);
            if (saving == null) throw new McpException("setup: OptionsModel.mSaveInProgress not found");
            ulong id = Household.ActiveHousehold.HouseholdId;
            int first, again, thrown;
            saving.SetValue(model, true);
            try
            {
                first = HpfMs(id);
                again = HpfMs(id);
                ThumbnailManager.InvalidateHouseholdThumbnail(id, id, ThumbnailSizeMask.Large);
                thrown = HpfMs(id);
            }
            finally { saving.SetValue(model, false); }
            r["Sims in the picture"] = Household.ActiveHousehold.AllSimDescriptions.Count;
            r["first save"] = first + " ms";
            r["next save, nobody changed"] = again + " ms";
            r["control"] = "next save, after the game threw the picture away: " + thrown + " ms";
            if (first < 20 || thrown < 20) throw new McpException("setup: the picture takes " + first + " and " + thrown + " ms, too little to compare");
            r["ok"] = again * 10 < first && again * 10 < thrown;
        }

        static object ForceSavePicture(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sHpf != null && !sHpf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sHpf = Util.Obj();
                RunAsync("householdpickeep_force", delegate
                {
                    try { HpfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sHpf == null) throw new McpException("not started");
            if (!sHpf.ContainsKey("done")) throw new McpException("still running");
            if (sHpf.ContainsKey("error")) throw new McpException((string)sHpf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sHpf) if (k.Key != "ok" && k.Key != "done") o[k.Key] = k.Value;
            o["line"] = "householdpickeep force (switch " + (ModOn("householdpickeep") == true ? "on" : "off") + "); verdict: " + ((bool)sHpf["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
