using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // trickoreggs_force (repro trickoreggs-force, ts3fixes TrickOrEggs.cs, docs/2585). Test set-up only, EA's own calls:
    //   setup:   a child NPC (an instantiated one, else EA's SimDescription.Instantiate of one) and a TrashcanOutside by the active
    //            household's mailbox, the child stood next to it, TrickOrTreatSituation.Create([child], lot, lot), the egg chance
    //            kTrickOrTreatVandalismChanceThrowEggs set to 1 (restored by read), counters remembered.
    //   trigger: SetState(new CommitVandalism(situation, child, true)): EA's (or the fix's) CommitVandalism.Init runs now.
    //   read:    what the child got (queue at trigger and now, the trash can tipped over), verdict, counter deltas; then the
    //            situation is ended, the trash can removed and the egg chance restored.
    public static partial class Handlers
    {
        static void RegisterForceTrickOrEggs() { Dispatcher.Register("trickoreggs_force", ForceTrickOrEggs); }

        static TrickOrTreatSituation sToeFSit;
        static Sim sToeFChild;
        static TrashcanOutside sToeFCan;
        static int[] sToeFBase;
        static float sToeFChance = -1f;
        static string sToeFAtTrigger = "";
        static bool sToeFEggQueued, sToeFVandalQueued, sToeFTriggered;
        static readonly Dictionary<ulong, bool> sToeFUsed = new Dictionary<ulong, bool>();
        static readonly int[] kToeFSlots = { 14540, 13650, 13651, 13652 };  // would, fixed, nonefound, errors
        static readonly string[] kToeFNames = { "would", "fixed", "nonefound", "errors" };

        static FieldInfo ToeFChanceField()
        {
            return typeof(TrickOrTreatSituation).GetField("kTrickOrTreatVandalismChanceThrowEggs", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        }

        static int[] ToeFCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kToeFSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kToeFSlots[i] ? c[kToeFSlots[i]] : 0;
            return r;
        }

        static Sim ToeFChild(Household active, Vector3 at)
        {
            foreach (SimDescription sd in SimDescription.GetSimDescriptionsInWorld())
            {
                if (!Util.InWorldNow(sd) || !sd.IsHuman || sd.Age != CASAgeGenderFlags.Child || sd.IsDead) continue;
                if (sd.Household == null || sd.Household == active || sd.Household.IsServiceNpcHousehold || sToeFUsed.ContainsKey(sd.SimDescriptionId)) continue;
                Sim s = sd.CreatedSim;
                if (s.Posture != null && s.Posture.GetType().Name.IndexOf("RabbitHole", StringComparison.Ordinal) >= 0) continue;
                return s;
            }
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == active || h.LotHome == null || h.IsServiceNpcHousehold) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d == null || d.CreatedSim != null || !d.IsHuman || d.Age != CASAgeGenderFlags.Child || d.IsDead || sToeFUsed.ContainsKey(d.SimDescriptionId)) continue;
                    Sim s = d.Instantiate(at);
                    if (s != null) return s;
                }
            }
            return null;
        }

        static void ToeFEnd()
        {
            try { if (sToeFSit != null) sToeFSit.Exit(); } catch (Exception) { }
            try { if (sToeFCan != null && !sToeFCan.HasBeenDestroyed) sToeFCan.Destroy(); } catch (Exception) { }
            if (sToeFChance >= 0f) { try { ToeFChanceField().SetValue(null, sToeFChance); } catch (Exception) { } sToeFChance = -1f; }
            sToeFSit = null; sToeFCan = null; sToeFTriggered = false;
        }

        // EA's own mark of a trick-or-treat prank (a flamingo kicked over, a trash can, ...): its tuning gives TrickOrTreatVandal.
        static bool ToeFPrank(InteractionInstance ii)
        {
            Sims3.Gameplay.Autonomy.InteractionTuning t = ii.InteractionObjectPair == null ? null : ii.InteractionObjectPair.Tuning;
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return false;
            foreach (Sims3.Gameplay.Autonomy.CommodityChange c in t.mTradeoff.mOutputs)
                if (c != null && c.Commodity == Sims3.Gameplay.Autonomy.CommodityKind.TrickOrTreatVandal) return true;
            return false;
        }

        static string ToeFQueue(Sim s, out bool egg, out bool vandal)
        {
            egg = false; vandal = false;
            List<string> names = new List<string>();
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return "";
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
            {
                string n = ii.GetType().Name;
                names.Add(n);
                if (ii is TrickOrTreatSituation.TrickOrTreatThrowEggs) egg = true;
                else if (ii is TrashcanOutside.KnockOver || ToeFPrank(ii) || sToeFCan != null && ii.Target == (IGameObject)sToeFCan) vandal = true;
            }
            return string.Join(",", names.ToArray());
        }

        static object ForceTrickOrEggs(Args a)
        {
            string op = a.Str("op");
            bool? sw = ModOn("trickoreggs");
            string swTxt = sw == true ? "on" : "off";
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                ToeFEnd();
                if (sw == null) throw new McpException("trickoreggs_force: ts3fixes not loaded");
                Household active = Household.ActiveHousehold;
                Lot lot = active == null ? null : active.LotHome;
                if (lot == null) throw new McpException("trickoreggs_force: the active household has no home lot");
                Sims3.Gameplay.Core.Mailbox mb = lot.FindMailbox();
                if (mb == null) throw new McpException("trickoreggs_force: no mailbox on " + lot.Name);
                FieldInfo chance = ToeFChanceField();
                if (chance == null) throw new McpException("trickoreggs_force: kTrickOrTreatVandalismChanceThrowEggs not found (Seasons not loaded?)");
                sToeFCan = GlobalFunctions.CreateObjectOutOfWorld("TrashcanOutdoor", ProductVersion.BaseGame) as TrashcanOutside;
                if (sToeFCan == null) throw new McpException("trickoreggs_force: TrashcanOutdoor could not be made");
                // the mailbox stands at the lot's edge: the spot nearest to it that is on the lot, from the mailbox towards the middle
                Vector3 pos = mb.Position, fwd = Vector3.UnitZ, inward = lot.GetCenterPosition() - mb.Position;
                inward.y = 0f;
                inward = inward.Normalize();
                bool spot = false;
                for (int m = 2; m <= 8 && !spot; m += 2)
                {
                    pos = mb.Position + inward * m;
                    fwd = Vector3.UnitZ;
                    spot = GlobalFunctions.FindGoodLocationNearby(sToeFCan, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == lot;
                }
                if (!spot)
                {
                    sToeFCan.Destroy(); sToeFCan = null;
                    throw new McpException("trickoreggs_force: no spot for the trash can by the mailbox of " + lot.Name);
                }
                sToeFCan.SetPosition(pos);
                sToeFCan.SetForward(fwd);
                sToeFCan.AddToWorld();
                Sim child = ToeFChild(active, pos);
                if (child == null) { ToeFEnd(); throw new McpException("trickoreggs_force: no child NPC (instantiated or not) left"); }
                sToeFUsed[child.SimDescription.SimDescriptionId] = true;
                child.InteractionQueue.CancelAllInteractions();
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(pos);
                Vector3 at, afwd;
                if (!GlobalFunctions.FindGoodLocation(child, fgl, out at, out afwd) || LotManager.GetLotAtPoint(at) != lot)
                {
                    ToeFEnd();
                    throw new McpException("trickoreggs_force: no spot for the child by the trash can");
                }
                child.SetPosition(at);
                if (child.Posture != child.Standing) child.Posture = child.Standing;
                sToeFChild = child;
                sToeFSit = TrickOrTreatSituation.Create(new List<Sim> { child }, lot, lot);
                child.InteractionQueue.CancelAllInteractions();  // the costume change the new situation queued
                sToeFChance = (float)chance.GetValue(null);
                chance.SetValue(null, 1f);  // EA's egg roll always taken (test only)
                sToeFBase = ToeFCounters();
                r["line"] = "trickoreggs force setup (switch " + swTxt + "): child (" + child.SimDescription.Age + ", npc "
                    + child.IsNPC + ") on " + lot.Name + " lotcurrent=" + (child.LotCurrent == lot) + ", trash can placed, egg chance 1 (was " + sToeFChance + ")";
                return r;
            }
            if (op == "trigger")
            {
                if (sToeFSit == null || sToeFChild == null) throw new McpException("trickoreggs_force: run op setup first");
                Type cvt = typeof(TrickOrTreatSituation).GetNestedType("CommitVandalism", BindingFlags.Public | BindingFlags.NonPublic);
                ConstructorInfo ctor = cvt == null ? null : cvt.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(TrickOrTreatSituation), typeof(Sim), typeof(bool) }, null);
                if (ctor == null) throw new McpException("trickoreggs_force: CommitVandalism(parent, vandal, noOneHome) not found");
                sToeFSit.SetState((Situation)ctor.Invoke(new object[] { sToeFSit, sToeFChild, true }));
                sToeFTriggered = true;
                sToeFAtTrigger = ToeFQueue(sToeFChild, out sToeFEggQueued, out sToeFVandalQueued);
                Situation leaf = sToeFSit.GetLeaf();
                r["line"] = "trickoreggs force trigger (switch " + swTxt + "): state " + (leaf == null ? "none" : leaf.GetType().Name) + ", queue [" + sToeFAtTrigger + "]";
                return r;
            }
            if (op == "read")
            {
                if (!sToeFTriggered || sToeFBase == null) throw new McpException("trickoreggs_force: run ops setup and trigger first");
                bool eggNow, vandalNow;
                string qNow = ToeFQueue(sToeFChild, out eggNow, out vandalNow);
                bool tipped = sToeFCan != null && !sToeFCan.HasBeenDestroyed && sToeFCan.IsTippedOver;
                bool vandal = sToeFVandalQueued || vandalNow || tipped;
                bool egg = sToeFEggQueued || eggNow;
                string verdict = vandal ? "FIXED" : egg ? "NOBUG" : "BROKEN";
                int[] now = ToeFCounters();
                List<string> d = new List<string>();
                for (int i = 0; i < now.Length; i++)
                {
                    r[kToeFNames[i]] = now[i] - sToeFBase[i];
                    d.Add(kToeFNames[i] + " " + kToeFSlots[i] + "+" + (now[i] - sToeFBase[i]));
                }
                r["line"] = "trickoreggs force (switch " + swTxt + "): child vandal " + (sToeFChild == null ? "?" : sToeFChild.FullName)
                    + ", egg throw queued " + egg + ", other vandalism queued " + (sToeFVandalQueued || vandalNow) + ", trash can tipped " + tipped
                    + ", queue at trigger [" + sToeFAtTrigger + "] now [" + qNow + "], counters " + string.Join(", ", d.ToArray()) + "; verdict: " + verdict;
                ToeFEnd();
                return r;
            }
            if (op == "cleanup") { ToeFEnd(); r["line"] = "trickoreggs force cleanup done"; return r; }
            throw new McpException("trickoreggs_force: op is setup | trigger | read | cleanup");
        }
    }
}
