using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of ChairToCrib.cs (docs/12803). "make", "force", "clean" run in a task of their own; ask the same step again until the answer is there.
    // A test family moves onto an empty home lot with a high chair and a crib. No clock, weather or tuning is touched.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sHctMade = new List<SimDescription>();
        static readonly List<GameObject> sHctThings = new List<GameObject>();
        static Household sHctFamily;
        static Lot sHctLot;
        static HighChair sHctSeat;
        static Crib sHctCrib;
        static string sHctAnswer = "", sHctAsked = "";
        static bool sHctBusy, sHctStop;  // sHctStop: "clean" was asked while a step ran; the step cleans up itself

        public static object ChairToCribCheck(string what)
        {
            bool on = ShortcutOn("chairtocrib");
            string head = "chairtocrib " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                head += "would " + kHctSlot + "=" + c[kHctSlot] + ", done " + (kHctSlot + 1) + "=" + c[kHctSlot + 1] + ", errors " + (kHctSlot + 2) + "=" + c[kHctSlot + 2];
                DiagLine(head);
                return head;
            }
            if (sHctBusy) { if (what == "clean") sHctStop = true; return head + "running"; }
            if (sHctAnswer.Length > 0 && sHctAsked == key) return head + sHctAnswer;  // asked again: the same answer
            sHctBusy = true; sHctStop = false;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { HctRun(head, key, what); }
                finally { sHctBusy = false; }
            }));
            return head + "running";
        }

        static void HctRun(string head, string key, string what)
        {
            string said = "";
            try
            {
                if (what == "make") { HctClean(); said = HctMakeHome(); }
                else if (what == "force") said = HctForce();
                else said = HctClean();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: WRONG"; }
            if (sHctStop && what != "clean") said += "; stopped: " + HctClean();
            sHctAnswer = said; sHctAsked = key;
            DiagLine(head + said);
        }

        static string HctClean()
        {
            string bad = "";
            int n = sHctMade.Count;
            try { if (sHctLot != null && sHctFamily != null && sHctLot.Household == sHctFamily) sHctLot.MoveOut(sHctFamily); }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " house " + e.GetType().Name; }
            for (int i = n - 1; i >= 0; i--)  // the toddler is made last and goes first
            {
                SimDescription d = sHctMade[i];
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null) { sHctTried.Remove(s.ObjectId.Value); s.InteractionQueue.CancelAllInteractions(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            }
            foreach (GameObject o in sHctThings)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sHctMade.Clear(); sHctThings.Clear();
            sHctFamily = null; sHctLot = null; sHctSeat = null; sHctCrib = null; sHctAnswer = ""; sHctAsked = "";
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // ---- make ----

        static GameObject HctBuy(string part, Type kind)
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null || (p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(part, StringComparison.Ordinal) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (ResetException) { throw; }
                catch (Exception) { }
                if (g == null) continue;
                if (kind.IsInstanceOfType(g)) { sHctThings.Add(g); return g; }
                g.Destroy();
            }
            return null;
        }

        static bool HctPut(GameObject g, Vector3 at)
        {
            Vector3 pos = at, fwd = new Vector3(0f, 0f, 1f);
            pos.y = World.GetTerrainHeight(at.x, at.z);
            if (!GlobalFunctions.FindGoodLocationNearby(g, ref pos, ref fwd)) return false;
            if ((pos - at).Length() > 8f || LotManager.GetLotAtPoint(pos) != sHctLot || !World.IsPositionOutside(pos)) return false;
            g.SetPosition(pos); g.SetForward(fwd); g.AddToWorld();
            return true;
        }

        // An empty home lot without a house, nobody there.
        static bool HctEmpty(Lot l)
        {
            if (l == null || l.IsWorldLot || !l.IsResidentialLot || l == LotManager.ActiveLot || l.ResortManager != null || l.IsApartmentLot || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot || l.Household != null
                || l.VirtualSlotHouseholds != null && l.VirtualSlotHouseholds.Count > 0 || l.IsFireOnLot()) return false;
            foreach (Sim s in l.GetAllActors()) if (s != null) return false;
            return l.CountObjects<Door>() == 0 && l.CountObjects<Crib>() == 0;
        }

        static Sim HctBorn(string name, CASAgeGenderFlags age, CASAgeGenderFlags sex, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(age, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = name; d.LastName = "Cribtest";
            sHctMade.Add(d);
            sHctFamily.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();  // so that no free will rescues the toddler by chance, in both arms
            s.TraitManager.RemoveAllElements();
            s.Motives.MaxEverything();
            return s;
        }

        static string HctMakeHome()
        {
            sHctSeat = HctBuy("highchair", typeof(HighChair)) as HighChair;
            sHctCrib = HctBuy("crib", typeof(Crib)) as Crib;
            if (sHctSeat == null || sHctCrib == null) return "high chair in the catalogue " + (sHctSeat != null) + ", crib " + (sHctCrib != null) + "; ready False, verdict: SETUP";
            int tried = 0;
            Vector3 mid = Vector3.Zero;
            bool ok = false;
            foreach (Lot l in LotManager.AllLots)
            {
                if (sHctStop || tried >= 20) break;
                if (!HctEmpty(l)) continue;
                tried++;
                sHctLot = l;
                mid = (l.Corners[0] + l.Corners[1] + l.Corners[2] + l.Corners[3]) / 4f;
                mid.y = World.GetTerrainHeight(mid.x, mid.z);
                if (HctPut(sHctSeat, mid) && HctPut(sHctCrib, mid + new Vector3(4f, 0f, 0f))) { ok = true; break; }
                sHctLot = null;
            }
            if (!ok) return "no empty home lot with room, tried " + tried + "; ready False, verdict: SETUP";
            sHctFamily = Household.Create();
            sHctFamily.Name = "Cribtest";
            Vector3 stand = mid + new Vector3(0f, 0f, 4f);
            stand.y = World.GetTerrainHeight(stand.x, stand.z);
            Sim her = HctBorn("Hctmum", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, stand);
            Sim him = HctBorn("Hctdad", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, stand + new Vector3(2f, 0f, 0f));
            Sim child = HctBorn("Hcttot", CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female, stand + new Vector3(-1f, 0f, 0f));
            sHctLot.MoveIn(sHctFamily);
            bool all = her != null && him != null && child != null && child.LotHome == sHctLot;
            return "two parents and a toddler, a high chair and a crib; ready " + all + (all ? "" : ", verdict: SETUP") + HctWhere();
        }

        // The place and everybody there, for a line that needs an explanation.
        static string HctWhere()
        {
            Sim child = HctSim(2);
            string s = "; place: " + GameUtils.GetCurrentWorld() + ", lot " + (sHctLot == null ? "none" : "\"" + sHctLot.Name + "\" \"" + sHctLot.Address + "\" 0x" + sHctLot.LotId.ToString("X"))
                + ", chair " + HctAt(sHctSeat) + ", crib " + HctAt(sHctCrib) + (sHctCrib != null && sHctCrib.InUse ? " in use" : "");
            for (int i = 0; i < sHctMade.Count; i++)
            {
                Sim m = HctSim(i);
                s += "; " + sHctMade[i].FirstName + (m == null ? " gone" : " " + HctAt(m) + " " + (m.Posture == null ? "no posture" : m.Posture.GetType().Name) + " does "
                    + (m.CurrentInteraction == null ? "nothing" : m.CurrentInteraction.GetType().Name) + " queue " + m.InteractionQueue.Count);
                if (m != null && i < 2 && child != null && sHctSeat != null) s += HctTests(m, child);
            }
            if (child == null) return s;
            s += "; toddler: energy " + child.Motives.GetValue(CommodityKind.Energy).ToString("0.0") + ", hunger " + child.Motives.GetValue(CommodityKind.Hunger).ToString("0") + ", needs run " + child.Autonomy.GetCachedHighLODValue
                + ", needs decay " + AutonomyRestrictions.IsMotiveDecayEnabled(child) + ", moodlets";
            foreach (BuffInstance b in child.BuffManager.List) s += " " + b.Guid;
            return s;
        }

        // What the fix would say of this parent. The check holds the parents' free will, so this one has it back for the tests, where nothing waits.
        static string HctTests(Sim m, Sim child)
        {
            m.Autonomy.DecrementAutonomyDisabled();
            try { return " free " + HctFree(m, child) + " hold " + HctMake(sHctHold, sHctSeat, m).Test() + " bed " + HctMake(sHctBed, child, m).Test(); }
            finally { m.Autonomy.IncrementAutonomyDisabled(); }
        }

        static string HctAt(GameObject g) { return g == null ? "none" : g.Position.x.ToString("0.0") + "," + g.Position.z.ToString("0.0") + " room " + g.RoomId; }

        // ---- force ----

        static Sim HctSim(int i) { return i < sHctMade.Count ? sHctMade[i].CreatedSim : null; }

        // The game lets only a Sim's own task start her idles, so she picks the toddler up by an order of her own. Without a toddler to lift it is the player order that keeps a Sim waiting.
        [DoesntRequireTuning]
        public class HctOrder : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, HctOrder>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            protected override bool Run()
            {
                if (Target != Actor) { if (Actor.CarryingChildPosture == null) ChildUtils.CarryChild(Actor, Target, true); return true; }
                while (!Actor.HasExitReason(ExitReason.Default)) Simulator.Sleep(5);
                return true;
            }
        }

        static bool HctSend(Sim who, Sim target) { return who.InteractionQueue.Add(HctOrder.Singleton.CreateInstance(target, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)); }

        delegate bool HctIs();

        // Waits up to these minutes of the game.
        static bool HctWait(float minutes, HctIs done)
        {
            long end = SimClock.CurrentTicks + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
            while (!done() && SimClock.CurrentTicks < end && !sHctStop) Simulator.Sleep(5);
            return done();
        }

        // The parents have no free will, so that nobody rescues the toddler by chance. The fix does not send such a Sim, so they get it back for the questions and the cry, where nothing waits.
        static void HctWill(bool free)
        {
            for (int k = 0; k < 2; k++)
                if (free) HctSim(k).Autonomy.DecrementAutonomyDisabled(); else HctSim(k).Autonomy.IncrementAutonomyDisabled();
        }

        static bool HctSits() { Sim c = HctSim(2); return c != null && c.Posture != null && c.Posture.Container == sHctSeat; }
        static bool HctInBed() { Sim c = HctSim(2); return c != null && c.Posture is Crib.InCribPosture && c.IsSleeping; }
        static bool HctIdle(Sim s) { return s.CurrentInteraction == null && s.InteractionQueue.Count == 0; }

        static int HctBedOrders()
        {
            int n = 0;
            for (int k = 0; k < 2; k++)
                foreach (InteractionInstance i in HctSim(k).InteractionQueue.InteractionList) if (i.InteractionDefinition == sHctBed && !i.Cancelled) n++;
            return n;
        }

        // SIMULATED: the toddler is played. The game runs the needs, and with them the moodlets, all the time only for the played household and for Sims on the active lot or in view
        // (Autonomy.IsSufficientlyOnScreenForHighLODSimulation). Everybody else gets a turn only when they look for something to do, and a Sim without free will never does: her energy
        // stood at -100 and the moodlet never came (run multi-30a). The game keeps its answer for 60 ticks; here it is kept until she is taken away.
        static bool HctPlayed(Sim child)
        {
            FieldInfo asked = typeof(Autonomy).GetField("mLODCheckTick", kInstAll);
            if (asked == null) return false;
            asked.SetValue(child.Autonomy, Simulator.TicksElapsed() + 1000000000L);
            child.Autonomy.SetIsHighAutonomyLOD(true);
            return child.Autonomy.IsRunningHighLODSimulation;
        }

        // The toddler in the chair by the game's own order, then so tired that the game gives her the moodlet. "" or what is missing.
        static string HctSeatHer()
        {
            Sim her = HctSim(0), him = HctSim(1), child = HctSim(2);
            if (her == null || him == null || child == null || sHctLot == null) return "the test family is gone";
            if (!HctWait(20f, delegate { return HctIdle(her) && HctIdle(him) && HctIdle(child); })) return "the test family is busy";
            if (!HctSits())
            {
                HctSend(her, child);
                if (!HctWait(20f, delegate { return her.CarryingChildPosture != null && HctIdle(her); })) return "the toddler is not in her arms";
                InteractionInstance put = sHctSeat.PutInChair(her, null);
                put.SetPriority(InteractionPriorityLevel.UserDirected, 0f);
                her.InteractionQueue.Add(put);
                if (!HctWait(40f, delegate { return HctSits() && HctIdle(her) && HctIdle(child); })) return "the toddler does not sit in the high chair, in her arms " + (her.CarryingChildPosture != null);
            }
            // both have an order of the player while she grows tired
            if (!HctSend(her, her) || !HctSend(him, him)) return "the order to wait was refused";
            if (!HctPlayed(child)) return "her needs cannot be made to run";
            child.Motives.MaxEverything();
            child.Motives.SetValue(CommodityKind.Energy, 50f);
            if (!HctWait(10f, delegate { return child.Motives.GetValue(CommodityKind.Energy) < 49.9f; })) return "her needs do not run, energy stays at " + child.Motives.GetValue(CommodityKind.Energy).ToString("0.0");
            child.Motives.MaxEverything();
            child.Motives.SetValue(CommodityKind.Hunger, 50f);
            if (child.BuffManager.HasElement(BuffNames.Exhausted) || HctChair(child) != null) return "she is exhausted too early";
            child.Motives.SetValue(CommodityKind.Energy, -100f);
            if (!HctWait(30f, delegate { return child.BuffManager.HasElement(BuffNames.Exhausted); })) return "she does not get the moodlet, energy " + child.Motives.GetValue(CommodityKind.Energy).ToString("0");
            if (HctBedOrders() > 0) return "";  // the line says it
            return !HctWait(10f, delegate { return HctChair(child) != null; }) ? "she does not count as left in the chair, does " + (child.CurrentInteraction == null ? "nothing" : child.CurrentInteraction.GetType().Name) : "";
        }

        // Questions to the fix in one step, nothing walks. Each must be True.
        static string HctAsk(out bool ok)
        {
            Sim her = HctSim(0), him = HctSim(1), child = HctSim(2);
            bool order, goes, bowl, crib, sleeper, woken;
            HctWill(true);
            try { order = HctBedOrders() == 0 && HctCarer(child) == null; }  // control: both have an order of the player, and the game has let her cry already
            finally { HctWill(false); }
            her.InteractionQueue.CancelAllInteractions(); him.InteractionQueue.CancelAllInteractions();
            bool idle = HctWait(10f, delegate { return HctIdle(her) && HctIdle(him); });
            bool will = HctCarer(child) == null;  // idle, but the game has taken their free will, as while a Sim tends a bar
            HctWill(true);
            try { HctAskFree(her, him, child, out goes, out bowl, out crib, out sleeper, out woken); }
            finally { HctWill(false); }
            ok = order && idle && will && goes && bowl && crib && sleeper && woken;
            return "player order kept " + order + ", nobody without free will " + will + ", a free parent is found " + goes + ", left alone with a bowl " + bowl + ", with the crib taken " + crib + ", sleepers left asleep " + sleeper + ", a woken one goes " + woken;
        }

        static void HctAskFree(Sim her, Sim him, Sim child, out bool goes, out bool bowl, out bool crib, out bool sleeper, out bool woken)
        {
            goes = HctCarer(child) != null;
            sHctSeat.FoodBowl = GlobalFunctions.CreateObjectOutOfWorld("Bowl") as Bowl;
            try { bowl = sHctSeat.FoodBowl != null && HctCarer(child) == null; }
            finally { Bowl b = sHctSeat.FoodBowl; sHctSeat.FoodBowl = null; if (b != null) b.Destroy(); }
            sHctCrib.AddToUseList(him);
            try { crib = HctCarer(child) == null; }
            finally { sHctCrib.RemoveFromUseList(him); }
            FieldInfo asleep = typeof(Sim).GetField("mIsSleeping", kInstAll);  // SIMULATED: only the mark
            InteractionInstance react = ReactToDisturbance.Singleton.CreateInstance(child, her, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            asleep.SetValue(her, true); asleep.SetValue(him, true);
            try
            {
                sleeper = HctCarer(child) == null;
                woken = her.InteractionQueue.Add(react) && HctCarer(child) == her;
            }
            finally { asleep.SetValue(her, false); asleep.SetValue(him, false); her.InteractionQueue.CancelInteraction(react.Id); }
        }

        static string HctForce()
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("chairtocrib"), ok;
            Sim child = HctSim(2);
            string miss = HctSeatHer();
            if (miss.Length > 0) return "premise: " + miss + "; verdict: SETUP" + HctWhere();
            if (!AutonomyRestrictions.IsLocalAutonomyEnabled(HctSim(0))) return "premise: free will is off in the options; verdict: SETUP";
            if (child.CryingAlarm != AlarmHandle.kInvalidHandle) { child.RemoveAlarm(child.CryingAlarm); child.CryingAlarm = AlarmHandle.kInvalidHandle; }  // the check lets her cry itself
            string asked = HctAsk(out ok);
            if (!HctWait(20f, delegate { return HctIdle(HctSim(0)) && HctIdle(HctSim(1)); }) || HctChair(child) == null) return asked + "; premise: the parents are not free or the toddler is not in the chair; verdict: SETUP" + HctWhere();
            for (int i = 0; i < 3; i++) c[kHctSlot + i] = 0;
            sHctTried.Remove(child.ObjectId.Value);
            float before = child.Motives.GetValue(CommodityKind.Energy);
            int sent;
            bool rest, one;
            HctWill(true);
            try
            {
                child.CryingBabyInLot();  // the game's own cry, as its alarm does every 15 minutes
                sent = HctBedOrders();
                rest = HctPaused(child);
                sHctTried.Remove(child.ObjectId.Value);  // without the hour's pause only "somebody goes already" holds the other parent back
                child.CryingBabyInLot();
                one = HctBedOrders() == 1;
            }
            finally { HctWill(false); }
            HctWait(60f, HctInBed);
            bool bed = HctInBed(), sits = HctSits();
            if (bed) { HctWait(30f, delegate { return child.Motives.GetValue(CommodityKind.Energy) > before + 1f; }); }
            float gain = child.Motives.GetValue(CommodityKind.Energy) - before;
            string line = asked + "; after the cry: parents sent " + sent + ", pause noted " + rest + ", after a second cry still one " + one + ", asleep in the crib " + bed + ", still in the chair " + sits + ", energy gained " + gain.ToString("0");
            if (!bed && !sits && !on) return line + "; verdict: SETUP, somebody else took her out" + HctWhere();
            bool good = sent == 1 && rest && one && bed && gain > 1f, old = sent == 0 && !rest && sits && !bed;
            string verdict = c[kHctSlot + 2] != 0 || !ok ? "WRONG" : !on && old && c[kHctSlot] > 0 && c[kHctSlot + 1] == 0 ? "BROKEN" : !on && good ? "NOBUG" : on && good && c[kHctSlot + 1] == 1 && c[kHctSlot] == 0 ? "FIXED" : "WRONG";
            line += "; verdict: " + verdict;
            return verdict == "WRONG" ? line + ", would " + c[kHctSlot] + ", done " + c[kHctSlot + 1] + ", errors " + c[kHctSlot + 2] + HctWhere() : line;
        }
    }
}
