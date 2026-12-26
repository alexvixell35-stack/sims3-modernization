using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Nine small ones from all over the game (docs/11703). Eight are ON by default, vgnomegone is off (it deletes an object).
    // No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   fridgegrill       [104180-104182] a group meal from the fridge may choose the grill, as EA meant
    //   watchskatersnull  [104183-104185] watching a rink where nobody skates yet no longer ends in an error
    //   skateexit         [104186-104188] a skater whose way round cannot be planned takes the nearest exit instead of an error
    //   hologhost         [104189-104191] a hologram guest whose projection failed goes home instead of staying invisible
    //   beeperagain       [104192-104194] the pager of a doctor can go off a second time
    //   towerslot         [104195-104197] a place on the look-out tower is free again after an action that was broken off
    //   laptopback        [104198-104200] the laptop goes back to the Sim when using it was broken off
    //   vgnomegone        [104201-104203] a gnome that was taken apart is gone (off: it deletes an object)
    //   gnomescan         [104204-104206] a magic gnome looks once per move for the favourite things of the others, not once per object
    public static partial class Fixes
    {
        const int kSm7Grill = 104180, kSm7Watch = 104183, kSm7Exit = 104186, kSm7Holo = 104189, kSm7Beep = 104192, kSm7Tower = 104195, kSm7Laptop = 104198, kSm7Gone = 104201, kSm7Scan = 104204;
        const BindingFlags kSm7All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). Sm7Done counts fixed, or an error when the changed state
        // read back is not there.
        static bool Sm7Try(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void Sm7Done(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool Sm7Have(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sSm7Rink = typeof(SkatingRink), sSm7Skate = typeof(SkatingRink).GetNestedType("Skate", kSm7All), sSm7Watch = typeof(SkatingRink).GetNestedType("WatchSkaters", kSm7All),
            sSm7Hang = typeof(JungleGym).GetNestedType("HangOutOn", kSm7All), sSm7Apart = typeof(MagicGnomeBase).GetNestedType("Disassemble", kSm7All);
        static readonly FieldInfo sSm7ExitUsed = sSm7Skate == null ? null : sSm7Skate.GetField("mExitUsed", kSm7All), sSm7Interest = sSm7Watch == null ? null : sSm7Watch.GetField("mSimOfInterest", kSm7All),
            sSm7ToSim = sSm7Watch == null ? null : sSm7Watch.GetField("mTimeUntilNextSimOfInterest", kSm7All), sSm7ToBalloon = sSm7Watch == null ? null : sSm7Watch.GetField("mTimeUntilNextBalloon", kSm7All),
            sSm7Focus = sSm7Watch == null ? null : sSm7Watch.GetField("kTimeToFocusOnASim", kSm7All), sSm7Pause = sSm7Watch == null ? null : sSm7Watch.GetField("kTimeBetweenThoughtBalloons", kSm7All),
            sSm7Visitor = typeof(Sim.ProjectHologram).GetField("mVisitingSimId", kSm7All), sSm7Linked = typeof(Sim.ProjectHologram).GetField("mLinkedInteraction", kSm7All),
            sSm7Special = typeof(Occupation).GetField("mIsSpecialWorkTime", kSm7All), sSm7Punish = typeof(Medical).GetField("mPunishForMissingWork", kSm7All),
            sSm7Occupied = typeof(JungleGymLookOutTower).GetField("mSlotOccupied", kSm7All), sSm7Contended = typeof(JungleGymLookOutTower).GetField("mSlotContended", kSm7All),
            sSm7Laptop = typeof(Sim.UseLaptopHere).GetField("mLaptop", kSm7All);
        static readonly MethodInfo sSm7TowerFree = typeof(JungleGymLookOutTower).GetMethod("JungleGymSpecificCleanup", kSm7All | BindingFlags.DeclaredOnly), sSm7GnomeRich = typeof(MagicGnomeBase).GetMethod("get_kWeightExpensive", kSm7All);
        static readonly FieldInfo[] sSm7Weights = { typeof(MagicGnomeBase).GetField("kWeightOutside", kSm7All), typeof(MagicGnomeBase).GetField("kWeightPlant", kSm7All), typeof(MagicGnomeBase).GetField("kExpensiveThreshold", kSm7All), typeof(MagicGnomeBase).GetField("kWeightSubtractOtherGnome", kSm7All) };

        static void ApplySmallMixed()
        {
            if (ShortcutOn("fridgegrill"))
            {
                Patch(typeof(CookingProcess), "SetCookingProcessForObjectType", new Type[] { typeof(Recipe), typeof(Type), typeof(Lot) }, typeof(Sm7CookHook), "ChooseHook", "ChooseOrig");
                Patch(typeof(CookingProcess), "GetFinalRecipeName", Type.EmptyTypes, typeof(Sm7CookHook), "NameHook", "NameOrig");
            }
            if (ShortcutOn("watchskatersnull") && Sm7Have("watchskatersnull", sSm7Interest, "WatchSkaters.mSimOfInterest") && Sm7Have("watchskatersnull", sSm7ToSim, "WatchSkaters.mTimeUntilNextSimOfInterest") && Sm7Have("watchskatersnull", sSm7ToBalloon, "WatchSkaters.mTimeUntilNextBalloon")
                && Sm7Have("watchskatersnull", sSm7Focus, "WatchSkaters.kTimeToFocusOnASim") && Sm7Have("watchskatersnull", sSm7Pause, "WatchSkaters.kTimeBetweenThoughtBalloons"))
                Patch(sSm7Watch, "ManLoopDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(Sm7WatchHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("skateexit") && Sm7Have("skateexit", sSm7ExitUsed, "SkatingRink.Skate.mExitUsed"))
                Patch(sSm7Skate, "ExitRink", Type.EmptyTypes, typeof(Sm7ExitHook), "ExitHook", "ExitOrig");
            if (ShortcutOn("hologhost") && Sm7Have("hologhost", sSm7Visitor, "ProjectHologram.mVisitingSimId") && Sm7Have("hologhost", sSm7Linked, "ProjectHologram.mLinkedInteraction"))
                Patch(typeof(Sim.ProjectHologram), "Cleanup", Type.EmptyTypes, typeof(Sm7HoloHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("beeperagain") && Sm7Have("beeperagain", sSm7Special, "Occupation.mIsSpecialWorkTime") && Sm7Have("beeperagain", sSm7Punish, "Medical.mPunishForMissingWork"))
                Patch(typeof(Medical), "EndOfBeeperEventHandler", Type.EmptyTypes, typeof(Sm7BeepHook), "EndHook", "EndOrig");
            if (ShortcutOn("towerslot") && Sm7Have("towerslot", sSm7Hang, "JungleGym.HangOutOn") && Sm7Have("towerslot", sSm7Occupied, "JungleGymLookOutTower.mSlotOccupied") && Sm7Have("towerslot", sSm7Contended, "JungleGymLookOutTower.mSlotContended") && Sm7Have("towerslot", sSm7TowerFree, "JungleGymLookOutTower.JungleGymSpecificCleanup"))
                Patch(sSm7Hang, "Run", Type.EmptyTypes, typeof(Sm7TowerHook), "RunHook", "RunOrig");
            if (ShortcutOn("laptopback") && Sm7Have("laptopback", sSm7Laptop, "Sim.UseLaptopHere.mLaptop"))
                Patch(typeof(Sim.UseLaptopHere), "Cleanup", Type.EmptyTypes, typeof(Sm7LaptopHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("vgnomegone") && Sm7Have("vgnomegone", sSm7Apart, "MagicGnomeBase.Disassemble"))
            {
                Patch(sSm7Apart, "Run", Type.EmptyTypes, typeof(Sm7ApartHook), "RunHook", "RunOrig");
                Patch(sSm7Apart, "RunFromInventory", Type.EmptyTypes, typeof(Sm7ApartInvHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("gnomescan") && Sm7Have("gnomescan", Array.IndexOf(sSm7Weights, null) < 0 ? sSm7GnomeRich : null, "MagicGnomeBase.kWeight.."))
            {
                Patch(typeof(MagicGnomeBase), "GetGnomeDesirability", new Type[] { typeof(GameObject) }, typeof(Sm7WeighHook), "WeighHook", "WeighOrig");
                Patch(typeof(MagicGnomeBase), "Move", Type.EmptyTypes, typeof(Sm7MoveHook), "MoveHook", "MoveOrig");
                Patch(typeof(MagicGnomeBase), "MoveToSlot", Type.EmptyTypes, typeof(Sm7SlotHook), "MoveHook", "MoveOrig");
                Patch(typeof(MagicGnomeBase), "SetFavoriteObject", Type.EmptyTypes, typeof(Sm7FavouriteHook), "MoveHook", "MoveOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Would EA's next step ask a skater that is not there for his picture? due: a balloon is due now.
        internal static bool Sm7NoPicture(bool due, bool skaters) { return due && !skaters; }

        // Is the guest of a hologram left behind? made: he exists. shown: his part of the projection was put into his queue.
        internal static bool Sm7LeftBehind(bool made, bool gone, bool shown) { return made && !gone && !shown; }

        // EA's sum for one object: outside, plant, expensive, minus the same amount for each gnome that likes it.
        internal static float Sm7Worth(bool outside, bool plant, bool rich, int likedBy, float[] w)
        {
            float r = (outside ? w[0] : 0f) + (plant ? w[1] : 0f) + (rich ? w[4] : 0f);
            for (int i = 0; i < likedBy; i++) r -= w[3];
            return r;
        }

        // ---- fridgegrill -------------------------------------------------------------------------------------------------

        static object sSm7Meal;          // the meal whose appliance was chosen before its size was known, and what it was chosen from
        static Recipe sSm7Recipe;
        static Type sSm7From;
        static Lot sSm7Lot;

        public class Sm7CookHook
        {
            public void ChooseHook(Recipe recipe, Type from, Lot lot)
            {
                ChooseOrig(recipe, from, lot);
                bool fridge = recipe != null && lot != null && recipe.CookingProcessData != null && recipe.CookingProcessData.UsesAGrill && (from == null || typeof(Fridge).IsAssignableFrom(from));
                sSm7Meal = fridge ? this : null;
                sSm7Recipe = fridge ? recipe : null; sSm7From = from; sSm7Lot = lot;
            }
            public void ChooseOrig(Recipe recipe, Type from, Lot lot) { }

            // EA's constructor asks for the name right after it has stored the size of the meal; nothing is read from the choice before.
            public string NameHook()
            {
                if (sSm7Meal != null)
                {
                    bool mine = ReferenceEquals(sSm7Meal, this);
                    Recipe r = sSm7Recipe;
                    sSm7Meal = null; sSm7Recipe = null;
                    if (mine && ((CookingProcess)(object)this).Quantity == Recipe.MealQuantity.Group && Food.LotHasUsableGrill(sSm7Lot) && Sm7Try("fridgegrill", kSm7Grill))
                    {
                        ChooseOrig(r, sSm7From, sSm7Lot);  // EA's choice again, now that it can see the size
                        PatchCounters()[kSm7Grill + 1]++;
                    }
                    sSm7Lot = null;
                }
                return NameOrig();
            }
            public string NameOrig() { return null; }
        }

        // ---- watchskatersnull, skateexit ---------------------------------------------------------------------------------

        // Is there a Sim behind every skater EA may pick, and at least one?
        static bool Sm7Skaters(ISkatableObject rink)
        {
            bool any = false;
            if (rink.Skaters == null) return false;
            foreach (KeyValuePair<ulong, SkatingRink.Lane> k in rink.Skaters)
            {
                if (k.Value == SkatingRink.Lane.Invalid) continue;  // still arriving or changing shoes
                SimDescription d = SimDescription.Find(k.Key);
                if (d == null || d.CreatedSim == null) return false;
                any = true;
            }
            return any;
        }

        static void Sm7Watching(InteractionInstance i, float delta)
        {
            try
            {
                Sim a = i.InstanceActor, who = sSm7Interest.GetValue(i) as Sim;
                ISkatableObject rink = i.Target as ISkatableObject;
                if (a == null || rink == null) return;
                bool again = (float)sSm7ToSim.GetValue(i) + delta >= (float)sSm7Focus.GetValue(null) || !rink.IsActorUsingMe(who);
                bool due = (float)sSm7ToBalloon.GetValue(i) + delta >= (float)sSm7Pause.GetValue(null);
                if (!Sm7NoPicture(due, again ? Sm7Skaters(rink) : who != null && who.SimDescription != null) || !Sm7Try("watchskatersnull", kSm7Watch)) return;
                sSm7ToBalloon.SetValue(i, -delta);  // EA's step finds no balloon due
                if (a.CanGroupTalk)
                {
                    ThoughtBalloonManager.BalloonData b = ThoughtBalloonManager.GetBalloonData("WatchSkaters", a);  // what EA's animals show then
                    b.BalloonType = ThoughtBalloonTypes.kSpeechBalloon;
                    a.ThoughtBalloonManager.ShowBalloon(b);
                }
                PatchCounters()[kSm7Watch + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSm7Watch + 2]++; }
        }

        public class Sm7WatchHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Sm7Watching((InteractionInstance)(object)this, loopData.mDeltaTime);
                LoopOrig(smc, loopData);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class Sm7ExitHook
        {
            public void ExitHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                if ((int)sSm7ExitUsed.GetValue(this) == -1 && Sm7Try("skateexit", kSm7Exit))
                {
                    int exit = -1;
                    ((ISkatableObject)i.Target).JoinExitQueue(i.InstanceActor, ref exit);  // EA's choice of the exit
                    sSm7ExitUsed.SetValue(this, exit);
                    Sm7Done(exit != -1, kSm7Exit);
                }
                ExitOrig();
            }
            public void ExitOrig() { }
        }

        // ---- hologhost ---------------------------------------------------------------------------------------------------

        static void Sm7Unseen(InteractionInstance i)
        {
            try
            {
                ObjectGuid id = (ObjectGuid)sSm7Visitor.GetValue(i);
                Sim guest = id.IsValid ? GameObject.GetObject(id) as Sim : null;
                if (!Sm7LeftBehind(guest != null, guest == null || guest.HasBeenDestroyed, sSm7Linked.GetValue(i) != null) || !Sm7Try("hologhost", kSm7Holo)) return;
                sSm7Visitor.SetValue(i, ObjectGuid.InvalidObjectGuid);
                guest.SetOpacity(1f, 0f);
                Sm7Done(Sim.MakeSimGoHome(guest, false), kSm7Holo);  // EA's end of a visit; its situation ends by itself when the last guest has left
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSm7Holo + 2]++; }
        }

        public class Sm7HoloHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                Sm7Unseen((InteractionInstance)(object)this);
            }
            public void CleanupOrig() { }
        }

        // ---- beeperagain -------------------------------------------------------------------------------------------------

        // EA clears both a line after the draw; until then "hours until work" is 0 or 1 and every new call is refused.
        // Also for beeperend (Career2.cs), which draws the next call itself when the doctor is not at work.
        static void Sm7BeepClear(object medical)
        {
            if (sSm7Special == null || sSm7Punish == null || !(bool)sSm7Special.GetValue(medical) && !(bool)sSm7Punish.GetValue(medical) || !Sm7Try("beeperagain", kSm7Beep)) return;
            sSm7Special.SetValue(medical, false);
            sSm7Punish.SetValue(medical, false);
            PatchCounters()[kSm7Beep + 1]++;
        }

        public class Sm7BeepHook
        {
            public void EndHook()
            {
                Sm7BeepClear(this);
                EndOrig();
            }
            public void EndOrig() { }
        }

        // ---- towerslot ---------------------------------------------------------------------------------------------------

        delegate void Sm7FreeFn(Sim sim);

        static bool Sm7Holds(JungleGymLookOutTower t, Sim s)
        {
            return Array.IndexOf((Sim[])sSm7Occupied.GetValue(t), s) >= 0 || Array.IndexOf((Sim[])sSm7Contended.GetValue(t), s) >= 0;
        }

        static void Sm7Leave(InteractionInstance i)
        {
            try
            {
                JungleGymLookOutTower t = i.Target as JungleGymLookOutTower;
                Sim a = i.InstanceActor;
                if (t == null || a == null || !Sm7Holds(t, a) || !Sm7Try("towerslot", kSm7Tower)) return;
                ((Sm7FreeFn)Bind(typeof(Sm7FreeFn), t, sSm7TowerFree))(a);  // what the clean-up of "Play On" does
                Sm7Done(!Sm7Holds(t, a), kSm7Tower);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSm7Tower + 2]++; }
        }

        public class Sm7TowerHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                finally { Sm7Leave((InteractionInstance)(object)this); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- laptopback --------------------------------------------------------------------------------------------------

        static void Sm7Pack(InteractionInstance i)
        {
            try
            {
                GameObject l = sSm7Laptop.GetValue(i) as GameObject;
                Sim a = i.InstanceActor;
                if (l == null || l.HasBeenDestroyed || l.InInventory || a == null || a.HasBeenDestroyed || a.Inventory == null || !Sm7Try("laptopback", kSm7Laptop)) return;
                IComputer c = l as IComputer;
                if (c != null) c.StopVideo();
                Sm7Done(a.Inventory.TryToAdd(l), kSm7Laptop);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSm7Laptop + 2]++; }
        }

        public class Sm7LaptopHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                Sm7Pack((InteractionInstance)(object)this);
            }
            public void CleanupOrig() { }
        }

        // ---- vgnomegone --------------------------------------------------------------------------------------------------

        static bool Sm7Apart(InteractionInstance i, bool done)
        {
            try
            {
                GameObject g = i.Target as GameObject;
                if (!done || g == null || g.HasBeenDestroyed || g.InInventory || !Sm7Try("vgnomegone", kSm7Gone)) return done;
                g.Destroy();  // takes effect after this tick
                Sm7Done(true, kSm7Gone);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSm7Gone + 2]++; }
            return done;
        }

        public class Sm7ApartHook
        {
            public bool RunHook() { return Sm7Apart((InteractionInstance)(object)this, RunOrig()); }
            public bool RunOrig() { return false; }
        }

        public class Sm7ApartInvHook
        {
            public bool RunHook() { return Sm7Apart((InteractionInstance)(object)this, RunOrig()); }
            public bool RunOrig() { return false; }
        }

        // ---- gnomescan ---------------------------------------------------------------------------------------------------

        delegate float Sm7RichFn();
        static Dictionary<GameObject, int> sSm7Liked;  // for the length of one move: what the gnomes of the lot like, and how many like it
        static Lot sSm7GnomeLot;
        static readonly float[] sSm7W = new float[5];

        static bool Sm7Look(MagicGnomeBase g)
        {
            if (sSm7Liked != null || g.LotCurrent == null || !ShortcutOn("gnomescan")) return false;
            Dictionary<GameObject, int> liked = new Dictionary<GameObject, int>();
            foreach (MagicGnome m in g.LotCurrent.GetObjects<MagicGnome>())
            {
                GameObject f = m.FavoriteObject;
                if (f == null) continue;
                int n;
                liked.TryGetValue(f, out n);
                liked[f] = n + 1;
            }
            for (int i = 0; i < 4; i++) sSm7W[i] = Convert.ToSingle(sSm7Weights[i].GetValue(null));
            sSm7W[4] = ((Sm7RichFn)Bind(typeof(Sm7RichFn), g, sSm7GnomeRich))();
            sSm7GnomeLot = g.LotCurrent;
            sSm7Liked = liked;
            return true;
        }

        static void Sm7Looked(bool mine) { if (mine) { sSm7Liked = null; sSm7GnomeLot = null; } }

        public class Sm7WeighHook
        {
            public float WeighHook(GameObject obj)
            {
                if (sSm7Liked == null || obj.LotCurrent != sSm7GnomeLot)
                {
                    PatchCounters()[kSm7Scan]++;  // the engine is asked for all gnomes of the lot
                    return WeighOrig(obj);
                }
                PatchCounters()[kSm7Scan + 1]++;  // one question saved
                if (obj is IShoppingPedestal || obj is Mannequin) return -1f;
                int n;
                sSm7Liked.TryGetValue(obj, out n);
                return Sm7Worth(obj.IsOutside, obj is Plant, obj.Value > sSm7W[2], n, sSm7W);
            }
            public float WeighOrig(GameObject obj) { return 0f; }
        }

        public class Sm7MoveHook
        {
            public void MoveHook()
            {
                bool mine = Sm7Look((MagicGnomeBase)(object)this);
                try { MoveOrig(); }
                finally { Sm7Looked(mine); }
            }
            public void MoveOrig() { }
        }

        public class Sm7SlotHook
        {
            public void MoveHook()
            {
                bool mine = Sm7Look((MagicGnomeBase)(object)this);
                try { MoveOrig(); }
                finally { Sm7Looked(mine); }
            }
            public void MoveOrig() { }
        }

        public class Sm7FavouriteHook
        {
            public void MoveHook()
            {
                bool mine = Sm7Look((MagicGnomeBase)(object)this);
                try { MoveOrig(); }
                finally { Sm7Looked(mine); }
            }
            public void MoveOrig() { }
        }
    }
}
