using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/6801 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // setup takes a coffin that the repro's buy_object step placed. All but the first repro let a Sim wake Bonehilda with
    // EA's own Awaken interaction: the active Sim, or the first of his household and then of the town whom EA's test allows it (run r22-q2:
    // the active Sim was refused, and AddNext does not say why; the answer names each reason now). op ready: she is out; op over: the
    // Dismiss order has ended.
    //   bonehildastayin_force:    the active coffin with nobody out looks for work; trigger makes it inactive, as Dismiss does.
    //                             BROKEN = the look-for-work alarm is still there.
    //   bonehildadismiss_force:   she is out and the coffin is inactive (her walk back was lost); trigger queues EA's Dismiss.
    //                             BROKEN = she is out and not on her way back.
    //   bonehildaorphan_force:    trigger destroys her coffin and runs EA's ReturnToBox, the callback of her four-hour roam alarm.
    //                             BROKEN = she is still in the world.
    //   bonehildasituation_force: trigger destroys her, as the end of her walk back does. BROKEN = her situation is still listed.
    //                             Destroy only asks for it: EA tells the situations in Sim.Dispose, later. op gone: that has run.
    public static partial class Handlers
    {
        static readonly string[] kBnfSwitch = { "bonehildastayin", "bonehildadismiss", "bonehildaorphan", "bonehildasituation" };
        const int kBnfFirst = 57020;  // would / fixed / errors, three slots a switch
        const BindingFlags kBnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate void BnfVoid();

        static void RegisterForceBonehilda()
        {
            Dispatcher.Register("bonehildastayin_force", delegate (Args a) { return ForceBnf(a, 0); });
            Dispatcher.Register("bonehildadismiss_force", delegate (Args a) { return ForceBnf(a, 1); });
            Dispatcher.Register("bonehildaorphan_force", delegate (Args a) { return ForceBnf(a, 2); });
            Dispatcher.Register("bonehildasituation_force", delegate (Args a) { return ForceBnf(a, 3); });
        }

        static BonehildaCoffin sBnfCoffin;
        static Sim sBnfBone;
        static SimDescription sBnfDesc;
        static bool sBnfBroken, sBnfOk;
        static string sBnfDetail;
        static int[] sBnfBase;

        static int[] BnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 57031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo BnfField(string name)
        {
            FieldInfo f = typeof(BonehildaCoffin).GetField(name, kBnfAll);
            if (f == null) throw new McpException("force: BonehildaCoffin." + name + " not found");
            return f;
        }

        static Sim sBnfActor;
        static InteractionInstance sBnfPushed;

        // who may give the order: the active Sim, his household, then idle NPCs
        static List<Sim> BnfPeople()
        {
            List<Sim> l = new List<Sim>();
            if (Sim.ActiveActor != null) l.Add(Sim.ActiveActor);
            if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.Sims) if (!l.Contains(s) && s.InWorld && s.SimDescription.TeenOrAbove) l.Add(s);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (!l.Contains(s) && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Service == null && s.Parent == null
                    && !s.SimDescription.IsBonehilda) l.Add(s);
            return l;
        }

        // EA's own private interaction on the coffin, by the first Sim whom EA's test allows it
        static void BnfPush(string nested)
        {
            Type t = typeof(BonehildaCoffin).GetNestedType(nested, kBnfAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kBnfAll);
            if (f == null) throw new McpException("force: BonehildaCoffin." + nested + " not found");
            InteractionDefinition d = (InteractionDefinition)f.GetValue(null);
            string no = "";
            int asked = 0;
            foreach (Sim s in BnfPeople())
            {
                InteractionInstance i = d.CreateInstance(sBnfCoffin, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                InteractionInstanceParameters p = i.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                InteractionTestResult why = d.Test(ref p, ref tip);
                if (!InteractionDefinitionUtilities.IsPass(why)) { if (asked++ < 6) no += (no.Length > 0 ? ", " : "") + s.FullName + " (" + s.SimDescription.Age + ", posture " + s.Posture + "): " + why; continue; }
                s.InteractionQueue.CancelAllInteractions();
                if (!s.InteractionQueue.AddNext(i)) { no += (no.Length > 0 ? ", " : "") + s.FullName + ": the queue said no"; continue; }
                sBnfActor = s; sBnfPushed = i;
                return;
            }
            throw new McpException("force: EA refuses " + nested + " to everybody: " + no);
        }

        static int BnfSituations()
        {
            int n = 0;
            foreach (Situation s in Situation.sAllSituations) if (s is BonehildaSituation && ((BonehildaSituation)s).Bonehilda == sBnfBone) n++;
            return n;
        }

        static bool BnfBusy() { return sBnfActor != null && !sBnfActor.HasBeenDestroyed && (sBnfActor.InteractionQueue.HasInteraction(sBnfPushed) || sBnfActor.InteractionQueue.IsRunning(sBnfPushed, true)); }

        // she is out, with her situation; the order is given again when it was dropped
        static bool BnfOut()
        {
            if (BnfBusy()) return false;
            sBnfBone = sBnfCoffin.BonehildaSim;
            if (sBnfBone != null && sBnfBone.InWorld && BnfSituations() > 0) return true;
            sBnfBone = null;
            if (!sBnfCoffin.BonehildaActive) BnfPush("AwakenBonehilda");
            return false;
        }

        static bool BnfHasAlarm() { return (AlarmHandle)BnfField("mSleepingAlarm").GetValue(sBnfCoffin) != AlarmHandle.kInvalidHandle; }

        static void BnfTrigger(int part)
        {
            if (part == 0)
            {
                // EA's CheckForSpawn (every 5 minutes) drops the alarm when the lot has something to clean: start it again just before
                sBnfCoffin.SetCoffinActive(true);
                sBnfCoffin.StartLooking();
                if (!BnfHasAlarm()) throw new McpException("force: the coffin does not look for work");
                sBnfCoffin.SetCoffinActive(false);
                bool looks = BnfHasAlarm();
                sBnfBroken = looks; sBnfOk = !looks;
                sBnfDetail = "dismissed while she rests, coffin still looks for work " + looks;
                return;
            }
            sBnfBone = sBnfCoffin.BonehildaSim;
            if (sBnfBone == null || !sBnfBone.InWorld) throw new McpException("force: Bonehilda is not out (the Awaken order did not finish)");
            sBnfDesc = sBnfBone.SimDescription;
            if (part == 1) { BnfField("mBonehildaActive").SetValue(sBnfCoffin, false); BnfPush("DismissBonehilda"); }
            else if (part == 2)
            {
                BonehildaSituation sit = null;
                foreach (Situation x in Situation.sAllSituations) if (x is BonehildaSituation && ((BonehildaSituation)x).Bonehilda == sBnfBone) sit = (BonehildaSituation)x;
                MethodInfo m = typeof(BonehildaSituation).GetMethod("ReturnToBox", kBnfAll);
                if (sit == null || m == null) throw new McpException("force: no BonehildaSituation, or its ReturnToBox was not found");
                BonehildaCoffin c = sBnfCoffin;
                sBnfCoffin = null;
                c.Destroy();
                // EA's private, concrete method on an instance of its own class (Invoke on a hooked method throws)
                ((BnfVoid)Delegate.CreateDelegate(typeof(BnfVoid), sit, m))();  // bind-ok: as above
            }
            else
            {
                if (BnfSituations() == 0) throw new McpException("force: she has no BonehildaSituation");
                sBnfBone.RemoveFromWorld();
                sBnfBone.Destroy();
                BnfField("mBonehildaSim").SetValue(sBnfCoffin, null);
            }
        }

        static void BnfRead(int part)
        {
            if (part == 1)
            {
                bool back = sBnfCoffin.BonehildaSim == null || sBnfBone.HasBeenDestroyed || sBnfBone.InteractionQueue.HasInteractionOfType(BonehildaCoffin.BonehildaReturnToCoffin.Singleton);
                sBnfBroken = !back; sBnfOk = back;
                sBnfDetail = "dismissed with an inactive coffin, she goes back " + back;
            }
            else if (part == 2)
            {
                bool there = !sBnfBone.HasBeenDestroyed;
                sBnfBroken = there; sBnfOk = !there;
                sBnfDetail = "coffin gone, Bonehilda still there " + there;
            }
            else if (part == 3)
            {
                int n = BnfSituations();
                sBnfBroken = n > 0; sBnfOk = n == 0;
                sBnfDetail = "she is gone, situations left " + n;
            }
        }

        static object ForceBnf(Args args, int part)
        {
            RequireLive();
            string sw = kBnfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sBnfCoffin != null || sBnfBone != null; BnfUndo(); return r; }
            if (op == "setup")
            {
                BnfUndo();
                foreach (BonehildaCoffin c in Sims3.Gameplay.Queries.GetObjects<BonehildaCoffin>())
                    if (c != null && c.InWorld && c.BonehildaSim == null && !c.BonehildaActive && !c.InUse) { sBnfCoffin = c; break; }
                if (sBnfCoffin == null) throw new McpException(sw + "_force: no unused coffin in the world (the repro's buy_object step buys one)");
                if (!ForceHelp.Unfog(sBnfCoffin)) { sBnfCoffin = null; throw new McpException(sw + "_force: the coffin is in an unexplored room and there is no free spot outside it"); }
                r["lot"] = sBnfCoffin.LotCurrent.Name;
                if (part == 0)
                {
                    sBnfCoffin.SetCoffinActive(true);
                    sBnfCoffin.StartLooking();
                    if (!BnfHasAlarm()) throw new McpException(sw + "_force: the coffin does not look for work");
                }
                else BnfPush("AwakenBonehilda");
                return r;
            }
            if (sBnfCoffin == null && sBnfBone == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "ready") { r["ready"] = part == 0 || BnfOut(); r["by"] = sBnfActor == null ? null : sBnfActor.FullName; return r; }
            if (op == "trigger")
            {
                sBnfBase = (int[])BnfCounters().Clone();
                BnfTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op == "gone") { r["gone"] = sBnfBone != null && sBnfBone.InteractionQueue == null; return r; }  // Dispose clears the queue right after it told the situations
            if (op == "over") { r["over"] = part != 1 || !BnfBusy(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|ready|trigger|over|gone|read|undo");
            if (sBnfBase == null) throw new McpException(sw + "_force: run op trigger first");
            BnfRead(part);
            int[] cs = BnfCounters();
            int ws = kBnfFirst + part * 3;
            int would = cs[ws] - sBnfBase[ws], fixd = cs[ws + 1] - sBnfBase[ws + 1], err = cs[ws + 2] - sBnfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sBnfBroken ? "BROKEN" : fixd > 0 && would == 0 && sBnfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sBnfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void BnfUndo()
        {
            if (sBnfCoffin != null && !sBnfCoffin.HasBeenDestroyed)
            {
                if (sBnfBone == null) sBnfBone = sBnfCoffin.BonehildaSim;
                if (sBnfDesc == null) sBnfDesc = BnfField("mBonehilda").GetValue(sBnfCoffin) as SimDescription;
                sBnfCoffin.RemoveAlarm((AlarmHandle)BnfField("mSleepingAlarm").GetValue(sBnfCoffin));
                BnfField("mSleepingAlarm").SetValue(sBnfCoffin, AlarmHandle.kInvalidHandle);
                sBnfCoffin.SetCoffinActive(false);
                sBnfCoffin.ActorsUsingMe.Clear();
                BnfField("mBonehildaSim").SetValue(sBnfCoffin, null);
                BnfField("mBonehilda").SetValue(sBnfCoffin, null);  // each arm wakes a new one
            }
            if (sBnfBone != null)
                foreach (Situation s in new List<Situation>(Situation.sAllSituations))
                    if (s is BonehildaSituation && ((BonehildaSituation)s).Bonehilda == sBnfBone) { try { s.Exit(); } catch (Exception) { } s.Dispose(); }
            if (sBnfDesc != null && sBnfDesc.IsValidDescription) sBnfDesc.Dispose();  // destroys the Sim and leaves the service household
            sBnfActor = null; sBnfPushed = null;
            sBnfCoffin = null; sBnfBone = null; sBnfDesc = null; sBnfBroken = false; sBnfOk = false; sBnfDetail = null; sBnfBase = null;
        }
    }
}
