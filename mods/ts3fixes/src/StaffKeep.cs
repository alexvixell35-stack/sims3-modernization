using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // staffkeep (docs/2293, tuning kStaffKeep, on). NRaas Overwatch's CleanupServicePools runs one sim second after every world load and swaps the record
    // of each resort post whose worker is not on shift for an empty one: the Sim the player hired and the chosen uniform are gone, and EA's next pass
    // (ResortWorker.ValidateWorkersInternal) hires anybody. The records of the load are put back once, as soon as that has happened. Without Overwatch nothing differs.
    public static partial class Fixes
    {
        sealed class StkRecord { public Dictionary<ObjectGuid, ResortWorker.WorkerInfo> All; public ObjectGuid Id; public ResortWorker.WorkerInfo Was; }

        static readonly FieldInfo sStkInfo = typeof(ResortWorker).GetField("mWorkerInfo", BindingFlags.Instance | BindingFlags.NonPublic);
        static string sStkLast = "not run yet";

        static void ApplyStaffKeep()
        {
            World.OnWorldLoadFinishedEventHandler -= StkWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += StkWorldLoaded;
        }

        static void StkWorldLoaded(object sender, EventArgs e)
        {
            sStkLast = "staffkeep: off";
            if (!ShortcutOn("staffkeep") || sStkInfo == null || Services.AllServices == null) return;
            List<StkRecord> records = new List<StkRecord>();
            foreach (Service s in Services.AllServices)
            {
                ResortWorker w = s as ResortWorker;
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = w == null ? null : sStkInfo.GetValue(w) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
                if (all == null) continue;
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> r in all)
                    if (r.Value != null && r.Value.DesiredSimDescriptionID != 0) records.Add(new StkRecord { All = all, Id = r.Key, Was = r.Value });
            }
            sStkLast = "staffkeep: " + records.Count + " hired";
            if (records.Count > 0) StkLater(records, 10);
        }

        // Overwatch starts after one sim second and its load steps take a while: one look a sim minute, ten at most, until the records were swapped
        static void StkLater(List<StkRecord> records, int looks)
        {
            AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate { if (!StkPutBack(records) && looks > 1) StkLater(records, looks - 1); },
                "Ts3Fixes.StaffKeep", AlarmType.NeverPersisted, null);
        }

        static bool StkPutBack(List<StkRecord> records)
        {
            try
            {
                int back = 0;
                foreach (StkRecord r in records)
                {
                    ResortWorker.WorkerInfo now;
                    if (!r.All.TryGetValue(r.Id, out now) || now == r.Was || now == null) continue;   // sold or untouched
                    if (SimDescription.Find(r.Was.DesiredSimDescriptionID) == null) continue;   // really gone: EA hires a new one
                    if (now.Situation == null) r.All[r.Id] = r.Was;
                    else   // somebody else's shift began meanwhile: EA changes the worker itself
                    {
                        now.DesiredSimDescriptionID = r.Was.DesiredSimDescriptionID;
                        now.IsUsingCustomUniform = r.Was.IsUsingCustomUniform;
                        if (r.Was.AssignedUniformIndexInitialized) now.AssignedUniformIndex = r.Was.AssignedUniformIndex;
                    }
                    back++;
                }
                sStkLast = "staffkeep: " + records.Count + " hired, " + back + " put back";
                if (back > 0) DiagLine(sStkLast);
                return back > 0;
            }
            catch (Exception ex) { DiagLine(sStkLast = "staffkeep: error " + ex.GetType().Name + " " + ex.Message); return true; }
        }

        // Check: reflect_call Ts3Fixes.Fixes.StaffKeepState
        public static string StaffKeepState() { return sStkLast; }
    }
}
