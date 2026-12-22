using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // killroommate_force {n: 30} (repro killroommatebot-forced, docs/2368): test set-up only. Every Sim of the NPC households in
    // apartments carries the Plumbot occult flag for the length of this one call (the flag only, no conversion); EA's story action
    // KillRoommate is built n times through its constructor, which draws its victim. Nobody dies: Execute is never called.
    // Line: "killroommate force (switch off|on): n built, p drew a Plumbot, ...; verdict: BROKEN|FIXED|NOCASE".
    public static partial class Handlers
    {
        static void RegisterForceKillRoommate() { Dispatcher.Register("killroommate_force", ForceKillRoommate); }

        static object ForceKillRoommate(Args a)
        {
            RequireLive();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            int n = (int)a.Long("n", 30);
            Type t = typeof(Lot).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillRoommate");
            FieldInfo id = t == null ? null : t.GetField("mSimDescriptionId", all), occ = typeof(OccultManager).GetField("mCurrentOccultTypes", all);
            ConstructorInfo ctor = null;
            if (t != null) foreach (ConstructorInfo ci in t.GetConstructors(all)) if (ci.GetParameters().Length == 2) ctor = ci;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (id == null || occ == null || ctor == null) throw new McpException("killroommate_force: KillRoommate or OccultManager members not found");
            if (c == null || c.Length <= 16353) throw new McpException("killroommate_force: ts3fixes counters missing or too short");
            List<OccultManager> flagged = new List<OccultManager>();
            int homes = 0, bots = 0, none = 0, would = c[16353], again = c[12812], err = c[16042];
            try
            {
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h == Household.ActiveHousehold || h.LotHome == null) continue;
                    if (!h.LotHome.IsApartmentLot && !(GameUtils.IsUniversityWorld() && h.LotHome.IsDormitoryLot)) continue;
                    homes++;
                    foreach (SimDescription d in h.SimDescriptions)
                        if (d != null && d.OccultManager != null && !d.IsEP11Bot)
                        {
                            occ.SetValue(d.OccultManager, (OccultTypes)occ.GetValue(d.OccultManager) | OccultTypes.Robot);
                            flagged.Add(d.OccultManager);
                        }
                }
                if (homes == 0) throw new McpException("killroommate_force: no NPC household lives in an apartment");
                for (int i = 0; i < n; i++)
                {
                    object act = ctor.Invoke(new object[] { null, new StoryProgressionService.StoryActionCreationParams("KillRoommate") });
                    SimDescription v = SimDescription.Find((ulong)id.GetValue(act));
                    if (v == null) none++; else if (v.IsEP11Bot) bots++;
                }
            }
            finally { foreach (OccultManager m in flagged) occ.SetValue(m, (OccultTypes)occ.GetValue(m) & ~OccultTypes.Robot); }
            would = c[16353] - would; again = c[12812] - again; err = c[16042] - err;
            string verdict = err > 0 || would + again == 0 ? "NOCASE" : bots > 0 && would > 0 && again == 0 ? "BROKEN" : bots == 0 && again > 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "killroommate force (switch " + (ModOn("killroommatebot") == true ? "on" : "off") + "): " + n + " built over " + homes + " apartment households, " + bots + " drew a Plumbot, "
                + none + " drew nobody, would +" + would + ", drawn again +" + again + ", errors +" + err + "; verdict: " + verdict;
            return r;
        }
    }
}
