using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/5403. Each {op: "trigger"} runs EA's method on built objects with counters taken around the call;
    // {op: "read"} gives "<name> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //   firefighterownjob_force  a bare emergency situation on the home lot (Firefighters = the active Sim, Job = its own
    //                            bare job) and a decoy job in ActiveFireFighter.sActiveJob; OnSimLotChanged(active Sim, the
    //                            lot, the far lot) runs; which job got the timeout alarm. Both alarms and the static are put back.
    //   chefnoticenohh_force     {op: "setup"} a townie to the farthest community lot (the repro buys a DeepFryerVegas and an
    //                            IceCreamMaker near it first); trigger: the fryer's placement handler runs with its static
    //                            shown flag cleared; did it throw, was the flag set, how many Sims there got the bonus.
    //   careerdialogowner_force  the static Business career gets the active Sim as owner (what EA's dialog writes) and
    //                            CloneCareerAtNewStartingLevel(1) runs; is the prototype's owner left behind. Put back after.
    public static partial class Handlers
    {
        delegate void FfoLotFn(Sim s, Lot oldLot, Lot newLot);
        static void RegisterForceShapeGuards1222()
        {
            Dispatcher.Register("firefighterownjob_force", ForceFirefighterOwnJob);
            Dispatcher.Register("chefnoticenohh_force", ForceChefNoticeNoHh);
            Dispatcher.Register("careerdialogowner_force", ForceCareerDialogOwner);
        }

        const BindingFlags kSgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] SgCounters(int last)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= last) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static Dictionary<string, object> SgRead(string name, int[] b, int[] a, int would, int fixd, int err, string text, bool broken, bool fixedOk)
        {
            if (b == null || a == null) throw new McpException(name + "_force: run op trigger before read");
            int w = a[would] - b[would], f = a[fixd] - b[fixd], e = a[err] - b[err];
            bool? on = ModOn(name);
            string verdict = e > 0 ? "NOBUG" : broken && w > 0 && f == 0 ? "BROKEN" : fixedOk && f > 0 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = name + " force (switch " + (on == true ? "on" : "off") + "): " + text + ", would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        // ---- firefighterownjob ----
        static int[] sFfoB, sFfoA;
        static string sFfoText;
        static bool sFfoBroken, sFfoFixed;

        static FireFightingJob FfoBareJob(JobCreationSpec spec)
        {
            FireFightingJob j = (FireFightingJob)FormatterServices.GetUninitializedObject(typeof(FireFightingJob));
            typeof(Job).GetField("Specification", kSgAll).SetValue(j, spec);
            typeof(Job).GetField("mTimeoutAlarmHandle", kSgAll).SetValue(j, AlarmHandle.kInvalidHandle);
            return j;
        }

        static AlarmHandle FfoAlarm(FireFightingJob j) { return (AlarmHandle)typeof(Job).GetField("mTimeoutAlarmHandle", kSgAll).GetValue(j); }

        static object ForceFirefighterOwnJob(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return SgRead("firefighterownjob", sFfoB, sFfoA, 46030, 46031, 46032, sFfoText, sFfoBroken, sFfoFixed);
            if (op != "trigger") throw new McpException("firefighterownjob_force: op trigger|read");
            Sim me = Util.ActiveSim();
            Lot lot = me.LotCurrent, far = FarLot(me);
            if (lot == null || far == null || far == lot) throw new McpException("firefighterownjob_force: needs the active Sim on a lot and another community lot");
            ActiveFireFighter occ = (ActiveFireFighter)FormatterServices.GetUninitializedObject(typeof(ActiveFireFighter));
            occ.OwnerDescription = me.SimDescription;
            JobCreationSpec spec = (JobCreationSpec)FormatterServices.GetUninitializedObject(typeof(JobCreationSpec));
            spec.mOccupation = occ;
            FireFightingJob decoy = FfoBareJob(spec), own = FfoBareJob(spec);
            FirefighterEmergencySituation sit = (FirefighterEmergencySituation)FormatterServices.GetUninitializedObject(typeof(FirefighterEmergencySituation));
            typeof(RootSituation).GetField("mLot", kSgAll).SetValue(sit, lot);
            sit.Firefighters = new List<Sim> { me };
            sit.Job = own;
            MethodInfo m = typeof(FirefighterEmergencySituation).GetMethod("OnSimLotChanged", kSgAll, null, new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, null);
            FireFightingJob saved = ActiveFireFighter.sActiveJob;
            ActiveFireFighter.sActiveJob = decoy;
            bool ownSet, decoySet, staticBack;
            try
            {
                sFfoB = SgCounters(46033);
                ((FfoLotFn)Delegate.CreateDelegate(typeof(FfoLotFn), sit, m))(me, lot, far);  // bind-ok: EA's concrete private OnSimLotChanged (hooked: Invoke threw TargetException, 12-22 load)
                sFfoA = SgCounters(46033);
                ownSet = FfoAlarm(own) != AlarmHandle.kInvalidHandle;
                decoySet = FfoAlarm(decoy) != AlarmHandle.kInvalidHandle;
                staticBack = ReferenceEquals(ActiveFireFighter.sActiveJob, decoy);
            }
            finally
            {
                foreach (FireFightingJob j in new FireFightingJob[] { own, decoy })
                    if (FfoAlarm(j) != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(FfoAlarm(j));
                ActiveFireFighter.sActiveJob = saved;
            }
            sFfoText = "last firefighter left; timeout restarted on " + (ownSet ? "the situation's own job" : decoySet ? "the static (other) job" : "no job") + ", static put back " + staticBack;
            sFfoBroken = decoySet && !ownSet;
            sFfoFixed = ownSet && !decoySet && staticBack;
            Dictionary<string, object> t = Util.Obj();
            t["own_alarm"] = ownSet; t["decoy_alarm"] = decoySet;
            return t;
        }

        // ---- chefnoticenohh ----
        static Sim sCnhGuest;
        static Lot sCnhLot;
        static int[] sCnhB, sCnhA;
        static string sCnhText;
        static bool sCnhBroken, sCnhFixed;

        static object ForceChefNoticeNoHh(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim me = Util.ActiveSim();
                Lot far = FarLot(me);
                if (far == null) throw new McpException("chefnoticenohh_force: no community lot in this world");
                if (far.Household != null) throw new McpException("chefnoticenohh_force: the far lot has a household");
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.IsHuman && s.SimDescription.TeenOrAbove && s.Household != null && s.Household != Sims3.Gameplay.CAS.Household.ActiveHousehold
                        && s.Service == null && !s.IsSelectable) { pick = s; break; }
                if (pick == null) throw new McpException("chefnoticenohh_force: no townie instantiated");
                sCnhGuest = pick; sCnhLot = far; sCnhA = null;
                Dictionary<string, object> r = Util.Obj();
                r["guest"] = pick.FullName; r["far"] = far.Name;
                r["sims"] = SetupSimsAt(new List<Sim> { pick }, far, far.GetCenterPosition(), true, true, true, false);
                return r;
            }
            if (op == "read") return SgRead("chefnoticenohh", sCnhB, sCnhA, 46040, 46041, 46042, sCnhText, sCnhBroken, sCnhFixed);
            if (op != "trigger") throw new McpException("chefnoticenohh_force: op setup|trigger|read");
            if (sCnhLot == null) throw new McpException("chefnoticenohh_force: run op setup first");
            DeepFryerVegas fryer = null;
            foreach (DeepFryerVegas f in sCnhLot.GetObjects<DeepFryerVegas>()) if (f != null && !f.HasBeenDestroyed) { fryer = f; break; }
            if (fryer == null || sCnhLot.GetObjects<IceCreamMaker>().Length == 0)
            {
                // bought, but the shop found no place for it there: put it on the lot by hand
                int put = 0;
                string where = "";
                foreach (ulong id in new List<ulong>(sBought))
                {
                    GameObject g = Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<GameObject>(new ObjectGuid(id));
                    if (g == null || g.HasBeenDestroyed || !(g is DeepFryerVegas || g is IceCreamMaker)) continue;
                    g.SetPosition(sCnhLot.GetCenterPosition() + new Vector3(2f * put++, 0f, 0f));
                    g.AddToWorld();
                    where += " " + g.GetType().Name + " in world " + g.InWorld + " on " + (g.LotCurrent == null ? "no lot" : g.LotCurrent.Name) + " at " + g.Position;
                }
                if (put == 0) foreach (string n in new string[] { "DeepFryerVegas", "IceCreamMaker" }) where += " " + n + " is not among the bought things";
                throw new McpException("chefnoticenohh_force: no DeepFryerVegas and IceCreamMaker on the far lot yet (put there: " + put + where + ")");
            }
            List<Sim> actors = sCnhLot.GetAllActors();
            if (actors.Count == 0) throw new McpException("chefnoticenohh_force: no Sim on the far lot yet (wait for the teleport)");
            Dictionary<Sim, ulong> lhp = new Dictionary<Sim, ulong>();
            foreach (Sim s in actors) lhp[s] = s.SimDescription.LifetimeHappiness;
            FieldInfo shown = typeof(DeepFryerVegas).GetField("mShowedInitialTNS", kSgAll);
            object savedShown = shown.GetValue(null);
            shown.SetValue(null, false);
            MethodInfo h = typeof(DeepFryerVegas).GetMethod("OnPlacedInWorldHandler", kSgAll, null, new Type[] { typeof(object), typeof(EventArgs) }, null);
            bool threw = false, shownAfter;
            sCnhB = SgCounters(46043);
            EventHandler placed = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), fryer, h);  // bind-ok: EA's concrete OnPlacedInWorldHandler (hooked by a fix: MethodInfo.Invoke throws TargetException)
            try { placed(null, new World.OnObjectPlacedInLotEventArgs(fryer.ObjectId.Value, sCnhLot.LotId)); }
            catch (Exception) { threw = true; }
            sCnhA = SgCounters(46043);
            shownAfter = (bool)shown.GetValue(null);
            shown.SetValue(null, savedShown);
            int gained = 0;
            foreach (KeyValuePair<Sim, ulong> kv in lhp) if (kv.Key.SimDescription.LifetimeHappiness > kv.Value) gained++;
            int played = 0;  // EA's IncrementLifetimeHappiness counts only for Sims the player controls
            foreach (Sim s in actors) if (s.IsSelectable) played++;
            int served = sCnhA[46043] - sCnhB[46043];
            sCnhText = "placed on a lot with no household; threw " + threw + ", shown " + shownAfter + ", " + actors.Count + " Sims there, bonus step done for " + served + ", " + gained + " of " + played + " played Sims have more lifetime happiness";
            sCnhBroken = threw && !shownAfter;
            sCnhFixed = !threw && shownAfter && served == actors.Count && gained == played;
            Dictionary<string, object> t = Util.Obj();
            t["threw"] = threw; t["gained"] = gained; t["actors"] = actors.Count;
            return t;
        }

        // ---- careerdialogowner ----
        static int[] sCdoB, sCdoA;
        static string sCdoText;
        static bool sCdoBroken, sCdoFixed;

        static object ForceCareerDialogOwner(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return SgRead("careerdialogowner", sCdoB, sCdoA, 46050, 46051, 46052, sCdoText, sCdoBroken, sCdoFixed);
            if (op != "trigger") throw new McpException("careerdialogowner_force: op trigger|read");
            Sim me = Util.ActiveSim();
            Career proto = CareerManager.GetStaticCareer(OccupationNames.Business);
            if (proto == null) throw new McpException("careerdialogowner_force: no static Business career");
            Sims3.Gameplay.CAS.SimDescription saved = proto.OwnerDescription;
            bool left, cloneOwner;
            try
            {
                proto.OwnerDescription = me.SimDescription;
                sCdoB = SgCounters(46052);
                Occupation clone = proto.CloneCareerAtNewStartingLevel(1);
                sCdoA = SgCounters(46052);
                left = proto.OwnerDescription != null;
                cloneOwner = clone != null && clone.OwnerDescription == me.SimDescription;
            }
            finally { proto.OwnerDescription = saved; }
            sCdoText = "static Business career cloned for the dialog; owner left on the prototype " + left + ", clone owner is the Sim " + cloneOwner;
            sCdoBroken = left;
            sCdoFixed = !left && cloneOwner;
            Dictionary<string, object> t = Util.Obj();
            t["left"] = left; t["clone_owner"] = cloneOwner;
            return t;
        }
    }
}
