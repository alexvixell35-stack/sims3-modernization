using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // daycaresocialnull_force (repro daycaresocialnull-force, docs/2492): test set-up only. "setup" puts an EA
    // DaycareWorkdaySituation (EA's own protected constructor) on an NPC household's home lot with one child id that has no
    // SimDescription, and sets the household's social-worker watch flag as EA's SetSocialWorkerTrigger does. "trigger" runs
    // EA's private Household.TriggerSocialWorkerForChildAbuse (the 2 h alarm's callback; swapped by the fix when on at load),
    // then takes the situation away again. "read" answers the line with the verdict and the counter deltas since setup.
    public static partial class Handlers
    {
        delegate void DsnVoidFn();

        static void RegisterForceDaycareSocialNull() { Dispatcher.Register("daycaresocialnull_force", ForceDaycareSocialNull); }

        const ulong kDsnFakeId = 0x0DA1CA5E0DA1CA5EUL;
        static Household sDsnHh;
        static DaycareWorkdaySituation sDsnSit;
        static int[] sDsnBase;
        static string sDsnThrew;
        static bool sDsnRan, sDsnWatchAfter;
        static readonly int[] kDsnSlots = { 14070, 13140, 13141, 13142 };
        static readonly string[] kDsnNames = { "would", "fixed", "cleared", "errors" };

        static int[] DsnCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }
        static FieldInfo DsnField(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f;
            }
            throw new McpException("daycaresocialnull_force: field " + name + " not found");
        }

        static object ForceDaycareSocialNull(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                DsnRemoveSit();
                sDsnHh = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == Household.ActiveHousehold || h.LotHome == null || h.IsServiceNpcHousehold) continue;
                    if (DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(h.LotHome) != null) continue;
                    if (new List<Sims3.Gameplay.Actors.Sim>(h.AllActors).Count > 0) continue; // no Sim of it in the world: EA's check finds no one below thresholds
                    sDsnHh = h;
                    break;
                }
                if (sDsnHh == null) throw new McpException("daycaresocialnull_force setup: no NPC household with a home lot, no daycare and no Sim out in the world");
                ConstructorInfo ctor = typeof(DaycareWorkdaySituation).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (ctor == null) throw new McpException("daycaresocialnull_force setup: DaycareWorkdaySituation() not found");
                sDsnSit = (DaycareWorkdaySituation)ctor.Invoke(null);
                DsnField(typeof(DaycareWorkdaySituation), "mLot").SetValue(sDsnSit, sDsnHh.LotHome);
                DsnField(typeof(DaycareWorkdaySituation), "mLotId").SetValue(sDsnSit, sDsnHh.LotHome.LotId);
                IDictionary mons = (IDictionary)DsnField(typeof(DaycareWorkdaySituation), "mChildMonitors").GetValue(sDsnSit);
                mons[kDsnFakeId] = null;
                if (SimDescription.Find(kDsnFakeId) != null) throw new McpException("daycaresocialnull_force setup: the fake child id has a SimDescription");
                if (DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(sDsnHh.LotHome) != sDsnSit) throw new McpException("daycaresocialnull_force setup: the situation is not found for the lot");
                DsnField(typeof(Household), "mbHouseholdUnderSocialServiceWatch").SetValue(sDsnHh, true);
                int[] c = DsnCounters();
                if (c == null || c.Length <= 14070) throw new McpException("daycaresocialnull_force setup: ts3fixes counters missing or too short");
                sDsnBase = new int[kDsnSlots.Length];
                for (int i = 0; i < kDsnSlots.Length; i++) sDsnBase[i] = c[kDsnSlots[i]];
                sDsnRan = false;
                r["household"] = sDsnHh.Name;
                r["lot"] = sDsnHh.LotHome.Name;
                return r;
            }
            if (op == "trigger")
            {
                if (sDsnHh == null || sDsnSit == null) throw new McpException("daycaresocialnull_force trigger: no setup");
                MethodInfo m = typeof(Household).GetMethod("TriggerSocialWorkerForChildAbuse", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null) throw new McpException("daycaresocialnull_force trigger: TriggerSocialWorkerForChildAbuse not found");
                sDsnThrew = "none";
                try { ((DsnVoidFn)Delegate.CreateDelegate(typeof(DsnVoidFn), sDsnHh, m))(); }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                catch (Exception e) { sDsnThrew = e.GetType().Name; }
                finally { DsnRemoveSit(); }
                sDsnWatchAfter = (bool)DsnField(typeof(Household), "mbHouseholdUnderSocialServiceWatch").GetValue(sDsnHh);
                if (sDsnWatchAfter) DsnField(typeof(Household), "mbHouseholdUnderSocialServiceWatch").SetValue(sDsnHh, false); // undo: EA's ResetSocialWorkerTrigger
                sDsnRan = true;
                r["threw"] = sDsnThrew;
                r["watchAfter"] = sDsnWatchAfter;
                return r;
            }
            if (op != "read") throw new McpException("daycaresocialnull_force: op must be setup, trigger or read");
            if (!sDsnRan || sDsnBase == null) throw new McpException("daycaresocialnull_force read: no trigger since setup");
            bool? on = ModOn("daycaresocialnull");
            int[] cc = DsnCounters();
            string deltas = "";
            for (int i = 0; i < kDsnSlots.Length; i++)
            {
                int d = cc[kDsnSlots[i]] - sDsnBase[i];
                r[kDsnNames[i]] = d;
                deltas += (i == 0 ? "" : ", ") + kDsnNames[i] + " +" + d;
            }
            string verdict = sDsnThrew != "none" || sDsnWatchAfter ? "BROKEN" : on == true ? "FIXED" : "NOBUG";
            r["line"] = "daycaresocialnull force (switch " + (on == true ? "on" : "off") + "): EA's check threw " + sDsnThrew
                + ", watch flag left " + (sDsnWatchAfter ? "set" : "clear") + ", " + deltas + "; verdict: " + verdict;
            return r;
        }

        static void DsnRemoveSit()
        {
            if (sDsnSit == null) return;
            Situation.sAllSituations.Remove(sDsnSit);
            LoadSaveManager.ObjectGroupsPostLoad -= sDsnSit.PostLoad; // Situation() hooked it
            GC.SuppressFinalize(sDsnSit);
            sDsnSit = null;
        }
    }
}
