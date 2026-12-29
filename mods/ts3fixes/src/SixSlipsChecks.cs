using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Fixes
{
    // Harness checks of SixSlips.cs (docs/12602), one per switch. They call EA's own methods and put everything back but the traits of the test Sim.
    public static partial class Fixes
    {
        delegate string SvForce(Sim a, Sim b, bool on);

        public static object MakeoverOddsCheck(string what) { return SvCheck("makeoverodds", kSvLook, what, SvLookForce); }
        public static object HarvestBestCheck(string what) { return SvCheck("harvestbest", kSvPlant, what, SvPlantForce); }
        public static object HalfPipeTurnCheck(string what) { return SvCheck("halfpipeturn", kSvBoard, what, SvBoardForce); }
        public static object GnomePosseCheck(string what) { return SvCheck("gnomeposse", kSvGnome, what, SvGnomeForce); }
        public static object JukeboxStayCheck(string what) { return SvCheck("jukeboxstay", kSvMusic, what, SvMusicForce); }
        public static object RomancePerkCheck(string what) { return SvCheck("romanceperk", kSvPerk, what, SvPerkForce); }

        static object SvCheck(string sw, int slot, string what, SvForce force)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "place") line += SvPlaceJukebox();
                else
                {
                    Sim a = PlumbBob.SelectedActor, b = null;
                    if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman) { b = s; break; }
                    line += b == null ? "two Sims needed; verdict: UNKNOWN" : force(a, b, on);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string SvVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        static string SvRow(float[] t) { return t[0] + "/" + t[1] + "/" + t[2]; }

        static string SvLookForce(Sim a, Sim b, bool on)
        {
            float[] kept = (float[])SvTable(0).Clone();
            b.TraitManager.RemoveAllElements();
            if (!b.TraitManager.AddElement(TraitNames.Artistic)) return "no artistic Sim; verdict: UNKNOWN";
            for (int i = 0; i < 5; i++) Styling.GetCustomerReactionType(b, a, Styling.MakeoverOutcome.Success, false);
            float[] t = SvTable(0);
            string after = SvRow(t);
            bool same = after == SvRow(kept), drift = t[0] == kept[0] + 100f;
            for (int k = 0; k < t.Length; k++) t[k] = kept[k];
            return "odds of a good makeover after five artistic customers: " + (same ? "as tuned" : drift ? "100 more for the best answer" : SvRow(kept) + " to " + after) + SvVerdict(same, drift, on);
        }

        static string SvPlantForce(Sim a, Sim b, bool on)
        {
            Collecting c = b.SkillManager.AddElement(SkillNames.Collecting) as Collecting;
            if (c == null || sSvPlants.GetValue(c) == null) return "no collecting skill; verdict: UNKNOWN";
            ((System.Collections.IDictionary)sSvPlants.GetValue(c)).Remove("Apple");
            string seen = "";
            Sims3.Gameplay.Objects.Quality[] picked = { Sims3.Gameplay.Objects.Quality.Nice, Sims3.Gameplay.Objects.Quality.Perfect, Sims3.Gameplay.Objects.Quality.Bad };
            string key = null;
            foreach (Sims3.Gameplay.Objects.Quality q in picked)
            {
                Ingredient item = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
                if (item.Plantable != null) item.Plantable.QualityLevel = Sims3.Gameplay.Objects.Gardening.Plant.GetQualityLevelMedian(q);
                else item.SetQuality(q);
                key = item.Data.mStringKey;
                if (q == picked[0]) ((System.Collections.IDictionary)sSvPlants.GetValue(c)).Remove(key);
                c.CollectedFromHarvest(item);
                seen += " " + (Sims3.Gameplay.Objects.Quality)(int)sSvQuality.GetValue(((System.Collections.IDictionary)sSvPlants.GetValue(c))[key]);
                item.Destroy();
            }
            ((System.Collections.IDictionary)sSvPlants.GetValue(c)).Remove(key);
            return "picked Nice Perfect Bad, best in the journal:" + seen + SvVerdict(seen == " Nice Perfect Perfect", seen == " Nice Perfect Bad", on);
        }

        delegate void SvRide(StateMachineClient smc, InteractionInstance.LoopData ld);

        static string SvBoardForce(Sim a, Sim b, bool on)
        {
            object ride = Activator.CreateInstance(sSvRide, true);
            ((InteractionInstance)ride).InstanceActor = a;
            sSvRide.GetField("Actor", kSvInst).SetValue(ride, a);
            sSvRide.GetField("mLastTimeFailChecked", kSvInst).SetValue(ride, SimClock.CurrentTime());
            sSvTurn.SetValue(ride, 1000f);
            sSvStart.SetValue(ride, SimClock.CurrentTime() - new DateAndTime(SimClock.ConvertToTicks(5f, TimeUnit.Minutes)));
            SvRide round = (SvRide)Bind(typeof(SvRide), ride, sSvRide.GetMethod("LoopCallback", kSvInst));
            for (int i = 0; i < 4; i++)
            {
                try { round(null, new InteractionInstance.LoopData()); }
                catch (NullReferenceException) { }  // EA's last line tells the animation the skill level: there is none in this check
            }
            float gone = 1000f - (float)sSvTurn.GetValue(ride);
            return "five minutes on the board, four rounds: " + gone.ToString("0") + " minutes taken off the turn" + SvVerdict(Math.Abs(gone - 5f) < 0.2f, Math.Abs(gone - 20f) < 0.2f, on);
        }

        static string SvGnomeForce(Sim a, Sim b, bool on)
        {
            FieldInfo chance = typeof(MagicGnome).GetField("kChancePosseUp", kSvStat);
            MethodInfo posse = typeof(MagicGnome).GetMethod("PosseUp", kSvStat);
            float kept = (float)chance.GetValue(null), low = 99f, high = -99f;
            Lot home = Household.ActiveHousehold.LotHome;
            AlarmTimerCallback run = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), posse); // bind-ok
            home.RemoveAlarm((AlarmHandle)sSvPosse.GetValue(null));
            chance.SetValue(null, 0f);  // no gnome moves in this check; EA's own time is then 0 instead of 1 day, plus or minus half a day
            try
            {
                for (int i = 0; i < 40; i++)
                {
                    run();
                    AlarmHandle h = (AlarmHandle)sSvPosse.GetValue(null);
                    float days = home.GetTimeLeft(h, TimeUnit.Days);
                    low = Math.Min(low, days);
                    high = Math.Max(high, days);
                    if (i < 39) home.RemoveAlarm(h);
                }
            }
            finally { chance.SetValue(null, kept); }
            float tuned = (float)sSvPosseDays.GetValue(null);
            bool right = low > tuned - 0.55f && high > tuned && high < tuned + 0.55f, chanceTime = high < 0.55f;
            return "next try of the gnomes, 40 times: " + (chanceTime ? "the chance in days" : right ? "the cooldown in days" : low + " to " + high) + SvVerdict(right, chanceTime && tuned > 1f, on);
        }

        // a town may have no jukebox outside of homes; what is made here is found by searches only later, so this is a step of its own
        static string SvPlaceJukebox()
        {
            foreach (Jukebox j in Sims3.Gameplay.Queries.GetObjects<Jukebox>()) if (j.LotCurrent != null && j.LotCurrent.IsCommunityLot) return "there is one";
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && (lot == null || l.CountObjects<Sims3.Gameplay.Interfaces.IGameObject>() > lot.CountObjects<Sims3.Gameplay.Interfaces.IGameObject>())) lot = l;
            if (lot == null) return "no community lot";
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null || ((p.ObjectInstanceName ?? "") + (p.CatalogName ?? "")).ToLowerInvariant().IndexOf("jukebox", StringComparison.Ordinal) < 0) continue;
                Jukebox box = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as Jukebox;
                if (box == null) continue;
                box.SetPosition(lot.GetRandomPosition(false, true));
                box.AddToWorld();
                return "placed, on a community lot " + (box.LotCurrent == lot);
            }
            return "no jukebox in the catalog";
        }

        delegate void SvLeave(Sim sim, Lot oldLot, Lot newLot);

        static string SvMusicForce(Sim a, Sim b, bool on)
        {
            Jukebox box = null;
            foreach (Jukebox j in Sims3.Gameplay.Queries.GetObjects<Jukebox>()) if (j.LotCurrent != null && j.LotCurrent.IsCommunityLot) { box = j; break; }
            if (box == null) return "no jukebox in town; verdict: UNKNOWN";
            Lot lot = box.LotCurrent;
            Vector3 was = b.Position;
            SvLeave left = (SvLeave)Bind(typeof(SvLeave), box, typeof(Jukebox).GetMethod("OnLotChanged", kSvInst));
            bool wasOn = box.IsTurnedOn(), stays, ends;
            b.SetPosition(box.Position);
            try
            {
                if (!SvOthers(lot, a)) return "the second Sim is not on the lot; verdict: UNKNOWN";
                box.TurnOn(false);
                left(a, lot, null);
                stays = box.IsTurnedOn();
            }
            finally { b.SetPosition(was); }
            box.TurnOn(false);
            bool empty = !SvOthers(lot, a);
            left(a, lot, null);
            ends = !box.IsTurnedOn();
            if (wasOn) box.TurnOn(false);
            return "one of two leaves, music plays on " + stays + "; the last one leaves, " + (empty ? "music ends " + ends : "others are there") + SvVerdict(stays && (ends || !empty), !stays, on);
        }

        static string SvPerkForce(Sim a, Sim b, bool on)
        {
            SimDescription d = b.SimDescription;
            SocialComponent s = b.SocialComponent;
            d.SetReputation(Reputation.None);
            List<SocialManager.SocialEffectiveness> before = new List<SocialManager.SocialEffectiveness>(SvPerks(s));
            d.SetReputation(Reputation.Player);
            int player = SvPerks(s).Count - before.Count;
            d.SetReputation(Reputation.DonJuan);
            int juan = SvPerks(s).Count - before.Count;
            d.SetReputation(Reputation.None);
            int none = SvPerks(s).Count - before.Count;
            return "better socials as Player " + player + ", as Don Juan " + juan + ", without a reputation " + none + SvVerdict(player > 0 && juan == player && none == 0, player > 0 && juan == 0 && none == 0, on);
        }
    }
}
