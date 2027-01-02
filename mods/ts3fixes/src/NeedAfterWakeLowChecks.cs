using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Harness checks of NeedAfterWakeLow.cs (docs/12802 part 4): "make horse" or "make people", then "force horse" or "force people", "result", "clean". Each step runs in a task of its own: ask again until the answer is there.
    // A water trough (horse) is bought by the repro before; the fridge (people) is a copy of one in town, put in the yard. The free will setting is Low only while "force" runs.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sNwlMade = new List<SimDescription>();
        static readonly System.Reflection.FieldInfo sNwlDrinks = typeof(WaterTrough).GetField("mDrinksLeft", kInstAll);
        static GameObject sNwlFridge;
        static bool sNwlBusy;
        static string sNwlSaid = "", sNwlSaidTo = "";

        public static object NeedAfterWakeLowCheck(string what)
        {
            bool on = ShortcutOn("needafterwakelow");
            string head = "needafterwakelow " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kNal + "=" + c[kNal] + ", done " + (kNal + 1) + "=" + c[kNal + 1] + ", errors " + kNalErr + "=" + c[kNalErr] + ", nothing found " + c[kNalNone];
                DiagLine(line);
                return line;
            }
            if (what != "clean" && what != "make horse" && what != "make people" && what != "force horse" && what != "force people") return head + "make horse, make people, force horse, force people, result or clean";
            if (sNwlBusy) return head + "running";
            if (sNwlSaidTo == key) return head + sNwlSaid;   // asked again: the same answer
            sNwlBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                string said = "stopped; verdict: SETUP";
                try { said = NwlRun(what); }
                catch (ResetException) { throw; }
                catch (Exception e) { said = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
                finally
                {
                    sNwlSaid = said;
                    sNwlSaidTo = key;
                    sNwlBusy = false;
                    DiagLine(head + said);
                }
            }));
            return head + "running";
        }

        static string NwlRun(string what)
        {
            Sim me = Sim.ActiveActor;
            Lot home = me == null || me.Household == null ? null : me.Household.LotHome;
            bool horse = what.EndsWith("horse");
            if (what == "clean") return NwlAway();
            if (home == null) return "no played family with a home; verdict: SETUP";
            if (horse && !GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
            if (what.StartsWith("make")) return NwlMake(me, home, horse);
            Sim a = sNwlMade.Count == 0 ? null : sNwlMade[0].CreatedSim;
            if (a == null || a.HasBeenDestroyed) return "the test " + (horse ? "horse" : "Sim") + " is gone; verdict: SETUP";
            SccFires(home);
            int[] c = PatchCounters();
            c[kNal] = c[kNal + 1] = c[kNalNone] = c[kNalErr] = 0;
            AutonomyLevel people = AutonomyRestrictions.GetLevel(true), pets = AutonomyRestrictions.GetLevel(false);
            a.Autonomy.DecrementAutonomyDisabled();
            try
            {
                AutonomyRestrictions.SetLevel(AutonomyLevel.Two);
                AutonomyRestrictions.SetPetLevel(AutonomyLevel.Two);
                return NwlForce(a, home, horse);
            }
            finally
            {
                AutonomyRestrictions.SetLevel(people);
                AutonomyRestrictions.SetPetLevel(pets);
                if (!a.HasBeenDestroyed) { a.Autonomy.IncrementAutonomyDisabled(); NalForget(a.ObjectId.Value); }
            }
        }

        static string NwlAway()
        {
            int n = sNwlMade.Count, bad = 0;
            foreach (SimDescription d in sNwlMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) { NalForget(s.ObjectId.Value); SccIdle(s); s.SetObjectToReset(); Simulator.Sleep(5u); }
                    if (s != null && !s.HasBeenDestroyed) s.Destroy();
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("needafterwakelow clean: " + e.GetType().Name + " " + e.Message); }
            sNwlMade.Clear();
            if (sNwlFridge != null && !sNwlFridge.HasBeenDestroyed) sNwlFridge.Destroy();
            sNwlFridge = null;
            return "cleaned " + n + ", failed " + bad;
        }

        static WaterTrough NwlTrough(Lot home) { foreach (WaterTrough t in home.GetObjects<WaterTrough>()) if (!t.InUse) return t; return null; }

        static string NwlMake(Sim me, Lot home, bool horse)
        {
            NwlAway();
            WaterTrough trough = horse ? NwlTrough(home) : null;
            if (horse && trough == null) return "no free water trough at home; verdict: SETUP";
            if (horse && !SccPut(trough, SccGround(home))) return "no free ground for the trough; verdict: SETUP";   // bought beside the selected Sim, perhaps indoors
            if (!horse)
            {
                // A small house may have no free spot for a fridge (multi-30a), so a copy of any fridge in town stands in the yard, where the test Sim is.
                GameObject like = null;
                foreach (Sims3.Gameplay.Objects.Appliances.Fridge f in Queries.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>()) { like = f; break; }
                if (like == null) return "no fridge in this town to copy; verdict: SETUP";
                sNwlFridge = GlobalFunctions.CreateObject(like.GetResourceKeyForClone(false), home.EntryPoint(), 0, Vector3.UnitZ) as GameObject;
                if (sNwlFridge == null) return "no fridge made; verdict: SETUP";
            }
            SimDescription d = horse ? GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse)
                : Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return "nobody made; verdict: SETUP";
            d.FirstName = "Lowe"; d.LastName = "Nwltest";
            sNwlMade.Add(d);
            me.Household.Add(d);
            Sim s = d.Instantiate(home.EntryPoint());
            if (s == null) return "she did not come into the world; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();
            s.Motives.MaxEverything();
            if (!horse) return NwlPlace(s, home);
            return SccPut(s, trough.Position + Vector3.UnitZ * 3f) ? "horse ready True" : "no free ground for her; verdict: SETUP";
        }

        // The fridge on a free place of the yard and the Sim outdoors beside it, both on the home lot: near the edge of a small lot one side can be the street, the neighbour's lot or the house. Three places for the fridge,
        // four sides of each, last the entry of the lot for her.
        static string NwlPlace(Sim s, Lot home)
        {
            string tried = "";
            for (int i = 1; i <= 3; i++)
            {
                bool put = SccPut(sNwlFridge, SccGround(home));
                Simulator.Sleep(5u);
                tried += "; fridge " + (put ? NwlAt(sNwlFridge) : "no free ground");
                if (!put || sNwlFridge.LotCurrent != home) continue;
                Vector3 at = sNwlFridge.Position;
                Vector3[] places = { at + Vector3.UnitZ * 3f, at - Vector3.UnitZ * 3f, at + Vector3.UnitX * 3f, at - Vector3.UnitX * 3f, home.EntryPoint() };
                for (int k = 0; k < (i == 3 ? 5 : 4); k++)
                {
                    if (!SccPut(s, places[k])) { tried += ", she no free ground"; continue; }
                    Simulator.Sleep(5u);
                    if (s.LotCurrent == home && (k == 4 || s.IsOutside)) return "Sim ready True at " + home.Name + ", fridge " + NwlAt(sNwlFridge) + ", she " + NwlAt(s);
                    tried += ", she " + NwlAt(s) + (s.IsOutside ? "" : " indoors");
                }
            }
            return "no place for the fridge and her on the home lot " + home.Name + tried + "; verdict: SETUP";
        }

        static string NwlAt(GameObject o) { return o.Position.x.ToString("0") + "/" + o.Position.z.ToString("0") + (o.LotCurrent == null ? " on no lot" : o.LotCurrent.IsWorldLot ? " on the street" : " on " + o.LotCurrent.Name); }

        static BuffInstance NwlMoodlet(Sim a, CommodityKind c)
        {
            foreach (BuffInstance b in a.BuffManager.List) if (b.mBuff != null && b.mBuff.SolveCommodity == c && b.mBuff.AttemptAutoSolve) return b;
            return null;
        }

        // All needs full and the old moodlet gone. Moodlets follow a need only at the next look of the game's own free will, a sim-minute (37.5 ticks) or more later.
        static bool NwlFresh(Sim a, CommodityKind c)
        {
            SccIdle(a);
            a.Motives.MaxEverything();
            for (int i = 0; i < 600 && NwlMoodlet(a, c) != null; i++) Simulator.Sleep(1u);
            NalForget(a.ObjectId.Value);
            return NwlMoodlet(a, c) == null;
        }

        // The alarm rings now.
        static void NwlRing(Sim a)
        {
            NalSim s = NalWait(a);
            if (AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(s.Alarm);
            Array.Clear(s.Rows, 0, s.Rows.Length);   // an order broken off by the check gives no hour of peace
            NalRing(a.ObjectId.Value);
        }

        static bool NwlAlarm(ulong id) { NalSim s; return sNalSims.TryGetValue(id, out s) && s.Alarm != AlarmHandle.kInvalidHandle; }

        static InteractionInstance NwlSleepOrder(Sim a, bool player)
        {
            InteractionPriority p = new InteractionPriority(player ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.Autonomous);
            if (a.IsHorse) return Sim.HorseNap.Singleton.CreateInstance(a, a, p, !player, true);
            BuffExhausted.PassOut o = BuffExhausted.PassOut.Singleton.CreateInstance(a, a, p, !player, true) as BuffExhausted.PassOut;
            if (o == null) return null;
            o.IgnoreExhaustedBuff = true;
            o.PassOutMinutesOverride = 15f;
            // SIMULATED: EA's table for this order advertises no energy, so it does not count as rest (run multi-30d). Its twin, sleep on the floor after a wild party, does: the order gets that table.
            InteractionObjectPair floor = new InteractionObjectPair(BuffExhausted.PassOut.SleepOnFloorSingleton, a);
            if (floor.Tuning != null) typeof(InteractionObjectPair).GetField("mTuning", kInstAll).SetValue(o.InteractionObjectPair, floor.Tuning);
            return o;
        }

        // She sleeps (an order during which the game does not look for cures), the need falls to low meanwhile, and she wakes by herself. null = she is awake again, else what went wrong.
        static string NwlSleep(Sim a, CommodityKind c, float low)
        {
            SccNeed(a, CommodityKind.Energy, 60f);
            InteractionInstance nap = NwlSleepOrder(a, false);
            if (nap == null || !NawBusy(nap)) return "the sleep does not count as rest in the game's tables";
            if (!a.InteractionQueue.Add(nap)) return "she did not take the order to sleep";
            int start = System.Environment.TickCount;
            while (!a.IsSleeping && a.InteractionQueue.HasInteraction(nap) && System.Environment.TickCount - start < 60000) Simulator.Sleep(1u);
            if (!a.IsSleeping || a.CurrentInteraction != nap) return "she did not fall asleep";
            a.Motives.SetValue(c, low);
            for (int i = 0; i < 600 && NwlMoodlet(a, c) == null && a.CurrentInteraction == nap; i++) Simulator.Sleep(1u);
            if (NwlMoodlet(a, c) == null) return "no moodlet came in the sleep";
            if (a.InteractionQueue.GetInteractionSatisfying(c) != null) return "the game looked in the sleep";
            a.Motives.SetValue(CommodityKind.Energy, 100f);   // the horse's nap ends when she is rested, the other after 15 sim-minutes
            start = System.Environment.TickCount;
            while (a.InteractionQueue.HasInteraction(nap) && System.Environment.TickCount - start < 120000) Simulator.Sleep(1u);
            return a.InteractionQueue.HasInteraction(nap) ? "she did not wake" : null;
        }

        static string NwlName(InteractionInstance i) { return i == null ? "none" : i.GetType().Name; }

        static string NwlForce(Sim a, Lot home, bool horse)
        {
            CommodityKind c = horse ? CommodityKind.HorseThirst : CommodityKind.Hunger;
            float low = horse ? -99.5f : -65f;
            WaterTrough trough = horse ? NwlTrough(home) : null;
            if (horse && trough == null) return "no free water trough at home; verdict: SETUP";
            int[] n = PatchCounters();
            string how = "";
            for (int round = 1; round <= 3; round++)
            {
                if (!NwlFresh(a, c)) { how = "the old moodlet did not go"; continue; }
                if (horse) trough.TroughFilled();
                int would = n[kNal], done = n[kNal + 1], none = n[kNalNone];
                how = NwlSleep(a, c, low);
                if (how != null) continue;
                Simulator.Sleep(2u);
                InteractionInstance cure = a.InteractionQueue.GetInteractionSatisfying(c);
                would = n[kNal] - would; done = n[kNal + 1] - done; none = n[kNalNone] - none;
                string line = (horse ? "horse, thirst" : "Sim, hunger") + " at " + SccN(low) + " in the sleep, free will Low: order for it after waking " + NwlName(cure);
                if (none > 0) { how = "the search ran and found nothing"; continue; }
                if (would + done == 0) { how = "the fix did not see the end of the sleep"; continue; }
                if (done > 0 && cure == null) { how = "the order was gone at once"; continue; }
                bool broken = would > 0 && cure == null, good = done > 0;
                if (horse)
                {
                    if (cure != null) SccWait(a, cure, 90);
                    float need = a.Motives.GetValue(c);
                    line += ", thirst later " + SccN(need);
                    if (good && need < -60f) { how = "the order was given, but she did not get to drink (thirst " + SccN(need) + ")"; continue; }
                    string second = NwlEmpty(a, trough, ref broken, ref good);
                    if (second == null) { how = "the part with the empty trough was not set up"; continue; }
                    line += second;
                }
                else if (broken)   // would the search have found food? Without it the missing order shows nothing
                {
                    InteractionInstance food = ((NawFindFn)Bind(typeof(NawFindFn), a.BuffManager, sNawFind))(c, false);  // bind-ok
                    if (food == null) { how = "no food for her at " + home.Name; continue; }
                    line += ", the game's search asked now finds " + NwlName(food);
                }
                string limits = NwlLimits(a, c, low, ref good);
                if (limits == null) { how = "the limits were not set up"; continue; }
                return line + limits + SccVerdict(broken, good);
            }
            return "no round worked, last: " + how + "; verdict: SETUP";
        }

        // She is awake with nothing to do and the trough is empty in the moment of -99: the game notes "asked, nothing found" and never asks again, also when the trough is full. No order ends here,
        // so only the alarm set by the game's own question can help. null = not set up.
        static string NwlEmpty(Sim a, WaterTrough trough, ref bool broken, ref bool good)
        {
            const CommodityKind c = CommodityKind.HorseThirst;
            if (!NwlFresh(a, c)) return null;
            ulong id = a.ObjectId.Value;
            List<WaterTrough> all = new List<WaterTrough>(a.LotHome.GetObjects<WaterTrough>());
            foreach (WaterTrough t in all) sNwlDrinks.SetValue(t, 0);
            a.Motives.SetValue(c, -99.5f);
            for (int i = 0; i < 600 && NwlMoodlet(a, c) == null; i++) Simulator.Sleep(1u);
            bool alarm = NwlAlarm(id);   // before anything is broken off: set by the question itself
            SccIdle(a);   // a pond nearby can give an order too: broken off, it leaves the same useless note
            bool noted = false, open = NwlMoodlet(a, c) != null && NalOpen(a, c, out noted);
            foreach (WaterTrough t in all) t.TroughFilled();
            if (!open || !noted || a.InteractionQueue.Count > 0) { DiagLine("needafterwakelow: empty trough: moodlet " + (NwlMoodlet(a, c) != null) + ", note " + noted + ", open " + open + ", orders " + a.InteractionQueue.Count); return null; }
            NwlMoodlet(a, c).mStartTime -= SimClock.ConvertToTicks(61f, TimeUnit.Minutes);   // an hour has passed
            int[] n = PatchCounters();
            int would = n[kNal], done = n[kNal + 1], none = n[kNalNone];
            if (alarm) NwlRing(a);
            if (n[kNalNone] > none) return null;
            InteractionInstance cure = a.InteractionQueue.GetInteractionSatisfying(c);
            broken &= n[kNal] > would && cure == null;
            good &= n[kNal + 1] > done && cure != null;
            return "; idle and no water at first, alarm set by the game's question " + alarm + ", trough filled later: order " + NwlName(cure);
        }

        // The cases in which nothing may be looked for. null = not set up. No pause between the questions: the queue stays as it is set.
        static string NwlLimits(Sim a, CommodityKind c, float low, ref bool good)
        {
            if (!ShortcutOn("needafterwakelow")) return "";
            SccIdle(a);
            SccNeed(a, c, low);
            for (int i = 0; i < 600 && NwlMoodlet(a, c) == null; i++) Simulator.Sleep(1u);
            SccIdle(a);
            BuffInstance m = NwlMoodlet(a, c);
            if (m == null || a.InteractionQueue.Count > 0) return null;
            m.mStartTime -= SimClock.ConvertToTicks(61f, TimeUnit.Minutes);
            ulong id = a.ObjectId.Value;
            InteractionInstance slept = NwlSleepOrder(a, false);
            bool pet = !a.IsHuman;
            NalForget(id);
            if (pet) AutonomyRestrictions.SetPetLevel(AutonomyLevel.Three); else AutonomyRestrictions.SetLevel(AutonomyLevel.Three);
            NalAsked(a, c);
            NalSweep();
            string full = NwlAsk(a, slept) + (sNalSims.ContainsKey(id) ? " and a row" : "");
            if (pet) AutonomyRestrictions.SetPetLevel(AutonomyLevel.One); else AutonomyRestrictions.SetLevel(AutonomyLevel.One);
            string one = NwlAsk(a, slept);
            if (pet) AutonomyRestrictions.SetPetLevel(AutonomyLevel.Two); else AutonomyRestrictions.SetLevel(AutonomyLevel.Two);
            InteractionInstance mine = NwlSleepOrder(a, true);
            if (!a.InteractionQueue.Add(mine)) return null;
            string order = NwlAsk(a, slept);
            a.InteractionQueue.RemoveInteractionByRef(mine);
            NalForget(id);
            InteractionInstance gone = NwlSleepOrder(a, false);
            gone.Cancelled = true;
            gone.CancelledReason = ExitReason.UserCanceled;
            string stopped = NwlAsk(a, gone), hour = NwlAsk(a, slept);
            bool alarm = NwlAlarm(id);
            NalForget(id);
            int[] n = PatchCounters();
            int was = n[kNal + 1], all = was + n[kNalNone];
            NalSweep();   // as after loading: the alarm, no search
            bool load = NwlAlarm(id) && n[kNal + 1] + n[kNalNone] == all;
            NwlRing(a);   // nothing in the way: the alarm gives the order
            if (n[kNal + 1] == was && n[kNalNone] > all - was) return null;
            string free = n[kNal + 1] > was ? "order" : "nothing";
            SccIdle(a);
            good &= full == "nothing" && one == "nothing" && order == "nothing" && stopped == "nothing" && hour == "nothing" && alarm && load && free == "order";
            return "; at full free will " + full + ", at the lowest " + one + ", with an order of the player " + order + ", player stopped the sleep " + stopped + ", within the hour " + hour + ", alarm set " + alarm + ", after loading " + load + ", alarm with nothing in the way " + free;
        }

        static string NwlAsk(Sim a, InteractionInstance ended)
        {
            int[] n = PatchCounters();
            int was = n[kNal] + n[kNal + 1] + n[kNalNone];
            NalEnded(a, ended);
            return n[kNal] + n[kNal + 1] + n[kNalNone] == was ? "nothing" : "a search";
        }
    }
}
