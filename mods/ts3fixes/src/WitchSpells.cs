using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Eleven small witch and spell fixes (docs/6300), each behind its own switch, all ON by default (EA bug fixes, EA intent).
    // No tuning value changes, every Sim (docs/1024). The cause of each is in docs/6300. Counters: would / fixed / errors.
    //   toadbackfire       [52000-52002] Toadify's backfire turns the witch into a toad (BuffToadSim refuses every occult Sim)
    //   freezezombiesocial [52003-52005] a thawed zombie gives back the freeze's own socials block
    //   convertfishkeep    [52006-52008] Convert puts the fish back when its bowl was never put down
    //   restorelot         [52009-52011] Restoration works on the lot that was clicked, also next to its edge
    //   motivecharmoccult  [52012-52014] motive charms and curses use the motive the Sim really has
    //   sunlightmagic      [52015-52017] Sunlight Charm no longer drains magic (lower is better for that motive)
    //   unbreakablespell   [52018-52020] a spell's backfire leaves Unbreakable objects alone
    //   plaguegohomehh     [52021-52023] a plagued Sim does not send the player's own Sims home
    //   applequality       [52024-52026] a conjured apple has the quality EA's table says
    //   trashpileleak      [52027-52029] Restoration's backfire destroys a pile it cannot place and goes on with the next
    //   hauntrepick        [52030-52032] the Haunting Curse picks another grave when its ghost cannot haunt any more
    public static partial class Fixes
    {
        const int kWspToad = 52000, kWspFreeze = 52003, kWspFish = 52006, kWspLot = 52009, kWspMotive = 52012, kWspSun = 52015;
        const int kWspBreak = 52018, kWspPlague = 52021, kWspApple = 52024, kWspPile = 52027, kWspHaunt = 52030;
        const BindingFlags kWspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sWspEpic = typeof(MagicWand.CastSpell).GetField("mSpellCastingEpiclyFailed", kWspAll);
        static readonly FieldInfo sWspRadius = typeof(MagicWand.CastRestoration).GetField("kRoutingDistance", kWspAll);
        static readonly FieldInfo sWspPiles = typeof(MagicWand.CastRestoration).GetField("kTrashPilesCreatedOnEpicFail", kWspAll);
        static readonly FieldInfo sWspCurse = typeof(MagicWand).GetField("kMotiveCurseLevel", kWspAll);
        static readonly FieldInfo sWspBoost = typeof(BuffBathedInSunlight).GetField("kMotiveBoost", kWspAll);
        static readonly FieldInfo sWspLow = typeof(TraitFunctions.ConjureApple).GetField("mLowQualityIndex", kWspAll);
        static readonly FieldInfo sWspHigh = typeof(TraitFunctions.ConjureApple).GetField("mHighQualityIndex", kWspAll);
        static Sim sWspToadCaster;   // the witch whose Toadify backfires, only while EA adds the buff
        static Sim sWspBreaker;      // the witch whose Restoration backfires
        static Sim sWspPlagued;      // the player's Sim a plagued Sim disgusts, only while DisgustSims runs

        // One would / fixed count; true when the switch is on.
        static bool WspOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool WspField(string sw, FieldInfo f, string name)
        {
            if (f != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyWitchSpells()
        {
            if (ShortcutOn("toadbackfire") && WspField("toadbackfire", sWspEpic, "CastSpell.mSpellCastingEpiclyFailed")
                && Patch(typeof(BuffToadSim), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(WspToadBuffHook), "AddHook", "AddOrig"))
                Patch(typeof(MagicWand.CastToadify), "AdditionalInteractionPreparation", Type.EmptyTypes, typeof(WspToadCastHook), "PrepHook", "PrepOrig");
            if (ShortcutOn("freezezombiesocial"))
                Patch(typeof(BuffFrozenSolid.BuffInstancFrozenSolid), "BreakOutSim", Type.EmptyTypes, typeof(WspThawHook), "ThawHook", "ThawOrig");
            if (ShortcutOn("convertfishkeep"))
                Patch(typeof(MagicWand.CastConvert), "Run", Type.EmptyTypes, typeof(WspConvertHook), "RunHook", "RunOrig");
            if (ShortcutOn("restorelot") && WspField("restorelot", sWspRadius, "CastRestoration.kRoutingDistance"))
                Patch(typeof(MagicWand.CastRestoration), "Run", Type.EmptyTypes, typeof(WspRestoreHook), "RunHook", "RunOrig");
            if (ShortcutOn("motivecharmoccult") && WspField("motivecharmoccult", sWspCurse, "MagicWand.kMotiveCurseLevel"))
            {
                Patch(typeof(MagicWand.CastMotiveCharm), "OnSpellSuccess", Type.EmptyTypes, typeof(WspCharmHook), "GoodHook", "GoodOrig");
                Patch(typeof(MagicWand.CastMotiveCharm), "OnSpellEpicFailure", Type.EmptyTypes, typeof(WspCharmHook), "BadHook", "BadOrig");
                Patch(typeof(MagicWand.CastMotiveCurse), "OnSpellSuccess", Type.EmptyTypes, typeof(WspCurseHook), "GoodHook", "GoodOrig");
                Patch(typeof(MagicWand.CastMotiveCurse), "OnSpellEpicFailure", Type.EmptyTypes, typeof(WspCurseHook), "BadHook", "BadOrig");
            }
            if (ShortcutOn("sunlightmagic") && WspField("sunlightmagic", sWspBoost, "BuffBathedInSunlight.kMotiveBoost"))
                Patch(typeof(BuffBathedInSunlight), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(WspSunHook), "SunHook", "SunOrig");
            if (ShortcutOn("unbreakablespell"))
                Patch(typeof(RepairableComponent), "BreakObject", new Type[] { typeof(Sim), typeof(bool) }, typeof(WspBreakHook), "BreakHook", "BreakOrig");
            if (ShortcutOn("unbreakablespell") || (ShortcutOn("trashpileleak") && WspField("trashpileleak", sWspPiles, "CastRestoration.kTrashPilesCreatedOnEpicFail")))
                Patch(typeof(MagicWand.CastRestoration), "OnSpellEpicFailure", Type.EmptyTypes, typeof(WspEpicHook), "EpicHook", "EpicOrig");
            if (ShortcutOn("plaguegohomehh")
                && Patch(typeof(Sim), "MakeSimGoHome", new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(Callback), typeof(Callback), typeof(Callback) },
                    typeof(WspGoHomeHook), "HomeHook", "HomeOrig"))
                Patch(typeof(BuffSickAndTired), "DisgustSims", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(WspDisgustHook), "DisgustHook", "DisgustOrig");
            if (ShortcutOn("applequality") && WspField("applequality", sWspLow, "ConjureApple.mLowQualityIndex") && WspField("applequality", sWspHigh, "ConjureApple.mHighQualityIndex"))
                Patch(typeof(TraitFunctions.ConjureApple), "GetQualityFromWeights", Type.EmptyTypes, typeof(WspAppleHook), "QualityHook", "QualityOrig");
            if (ShortcutOn("hauntrepick"))
                Patch(typeof(BuffHaunted.BuffInstanceHaunted), "FindUrnstone", Type.EmptyTypes, typeof(WspHauntHook), "FindHook", "FindOrig");
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------

        // The table entry (0-based) for a roll of 0..sum-1 over weights[low..high].
        internal static int WspPick(int[] weights, int low, int high, int roll)
        {
            int i = low;
            while (i < high && roll >= weights[i]) { roll -= weights[i]; i++; }
            return i;
        }

        // A 0-based table entry plus EA's skill modifier as a Quality (Horrifying = 1 .. Perfect = 11).
        internal static int WspQuality(int entry, int modifier) { return Math.Max(1, Math.Min(11, entry + 1 + modifier)); }

        // A motive that is better when lower takes the boost downwards.
        internal static float WspBoostDown(float before, float boost, float min, float max) { return Math.Max(min, Math.Min(max, before - boost)); }

        // The motive the Sim has in the place of `kind`, as the motive panel shows it.
        internal static CommodityKind WspKind(CommodityKind kind, bool thirst, bool brainPower, bool hydration)
        {
            switch (kind)
            {
                case CommodityKind.Hunger:
                case CommodityKind.VampireThirst: return thirst ? CommodityKind.VampireThirst : CommodityKind.Hunger;
                case CommodityKind.Energy: return brainPower ? CommodityKind.AlienBrainPower : kind;
                case CommodityKind.Hygiene: return hydration ? CommodityKind.MermaidDermalHydration : kind;
            }
            return kind;
        }

        static CommodityKind WspKindOf(Sim s, CommodityKind kind)
        {
            SimDescription d = s.SimDescription;
            return WspKind(kind, s.Motives.HasMotive(CommodityKind.VampireThirst),
                d.IsAlienEvolved && s.Motives.HasMotive(CommodityKind.AlienBrainPower),
                d.IsMatureMermaid && s.Motives.HasMotive(CommodityKind.MermaidDermalHydration));
        }

        // How a curse on `kind` runs for this Sim: EA's code with `run`, then `then` set to `level`. False = as EA has it.
        static bool WspCursePlan(Sim s, CommodityKind kind, out CommodityKind run, out CommodityKind then, out float level)
        {
            CommodityKind real = WspKindOf(s, kind);
            run = kind; then = CommodityKind.None; level = -100f;
            if (real == CommodityKind.VampireThirst || real == CommodityKind.MermaidDermalHydration)
            {
                // an empty one kills, so EA's curse level for Hunger is used here too
                run = CommodityKind.None; then = real; level = (float)sWspCurse.GetValue(null);
                return true;
            }
            if (real == kind) return false;
            if (real == CommodityKind.AlienBrainPower) then = real;  // EA's Energy case also makes the Sim pass out: kept
            else run = real;
            return true;
        }

        // ---- toadbackfire ----------------------------------------------------------------------------------------------
        public class WspToadCastHook
        {
            public bool PrepHook()
            {
                MagicWand.CastToadify cast = (MagicWand.CastToadify)(object)this;
                // for the add at the start of EA's body, before its first wait
                Sim caster = (bool)sWspEpic.GetValue(cast) ? cast.InstanceActor : null;
                sWspToadCaster = caster;
                bool ready = PrepOrig();
                if (sWspToadCaster == caster) sWspToadCaster = null;  // EA refused the add before it asked ShouldAdd
                return ready;
            }
            public bool PrepOrig() { return true; }
        }

        // Derives from BuffTransformation so base.ShouldAdd is EA's; at run time `this` is the BuffToadSim.
        public abstract class WspToadBuffHook : BuffTransformation
        {
            protected WspToadBuffHook() : base(null) { }
            public bool AddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                bool add = AddOrig(bm, axisEffected, moodValue);
                Sim caster = sWspToadCaster;
                if (caster == null || bm == null || bm.Actor != caster) return add;
                sWspToadCaster = null;
                try
                {
                    if (add || caster.SimDescription.IsGhost || caster.OccultManager.CurrentOccultTypes != OccultTypes.Witch) return add;
                    return WspOn("toadbackfire", kWspToad) && base.ShouldAdd(bm, axisEffected, moodValue);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWspToad + 2]++; }
                return add;
            }
            public bool AddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; }
        }

        // ---- freezezombiesocial ----------------------------------------------------------------------------------------
        public class WspThawHook
        {
            public void ThawHook()
            {
                Sim s = ((BuffFrozenSolid.BuffInstancFrozenSolid)(object)this).mFrozenSim;
                bool zombie = s != null && s.SimDescription != null && s.SimDescription.IsZombie;
                ThawOrig();
                // FreezeSim always counts one block and switches the socials off; EA gives both back only for a Sim that is no zombie, and
                // nothing else ever does. A zombie that was never frozen has neither, so a thawed one goes back to that.
                if (!zombie || !WspOn("freezezombiesocial", kWspFreeze)) return;
                s.EnableSocialsOnSim();
                s.SimDescription.ShowSocialsOnSim = true;
            }
            public void ThawOrig() { }
        }

        // ---- convertfishkeep -------------------------------------------------------------------------------------------
        public class WspConvertHook
        {
            public bool RunHook()
            {
                MagicWand.CastConvert cast = (MagicWand.CastConvert)(object)this;
                Fish fish = cast.Target as Fish;
                if (fish == null || !fish.InInventory) return RunOrig();
                try { return RunOrig(); }
                finally { WspFishEnd(cast, fish); }
            }
            public bool RunOrig() { return false; }
        }

        static void WspFishEnd(MagicWand.CastConvert cast, Fish fish)
        {
            try
            {
                GameObject bowl = cast.Target;
                Sim a = cast.InstanceActor;
                if (bowl == null || (object)bowl == fish || fish.HasBeenDestroyed || fish.InInventory) return;  // EA never took the fish
                if (bowl.HasBeenDestroyed || bowl.InWorld || bowl.InInventory || bowl.Parent != null)
                {
                    if (ShortcutOn("convertfishkeep")) fish.Destroy();  // the bowl was put down and holds its own fish: the old object is garbage
                    return;
                }
                if (a == null || a.HasBeenDestroyed || a.Inventory == null) return;
                if (!ShortcutOn("convertfishkeep")) { PatchCounters()[kWspFish]++; return; }
                // TryToAdd destroys a fish given to an NPC and still says true (Inventory.AddInternal); TryToAddTemporary keeps it
                if (!(a.IsNPC ? a.Inventory.TryToAddTemporary(fish) : a.Inventory.TryToAdd(fish))) a.Inventory.ForceAdd(fish);
                bowl.Destroy();
                PatchCounters()[!fish.HasBeenDestroyed && (fish.InInventory || fish.InWorld) ? kWspFish + 1 : kWspFish + 2]++;
            }
            catch (Exception) { PatchCounters()[kWspFish + 2]++; }
        }

        // ---- restorelot ------------------------------------------------------------------------------------------------
        public class WspRestoreHook
        {
            public bool RunHook()
            {
                WspAimInside((MagicWand.CastRestoration)(object)this);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // Is every point EA's route may end at on this lot? Else `inward` points away from the lot's edge.
        static bool WspRingOnLot(Vector3 p, float r, Lot lot, out Vector3 inward)
        {
            inward = Vector3.Zero;
            bool all = true;
            for (int i = 0; i < 8; i++)
            {
                float a = (float)(Math.PI / 4.0) * i;
                Vector3 d = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
                if (LotManager.GetLotAtPoint(p + d * r) == lot) inward += d;
                else all = false;
            }
            return all;
        }

        // EA's route ends anywhere within kRoutingDistance of the click and both results use the lot the witch then stands on.
        // Move the aim inward until that circle is on the clicked lot (at most two radii).
        static void WspAimInside(MagicWand.CastRestoration cast)
        {
            try
            {
                Vector3 p = cast.GetTargetPosition(), inward;
                Lot lot = LotManager.GetLotAtPoint(p);
                float r = (float)sWspRadius.GetValue(null) + 0.25f;
                if (lot == null || lot.IsWorldLot || WspRingOnLot(p, r, lot, out inward)) return;
                for (float moved = 0f; moved < 2f * r; moved += 0.25f)
                {
                    if (inward.LengthSqr() < 0.001f) return;
                    p += inward.Normalize() * 0.25f;
                    if (!WspRingOnLot(p, r, lot, out inward)) continue;
                    if (WspOn("restorelot", kWspLot)) cast.SetTargetPosition(p);
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWspLot + 2]++; }
        }

        // ---- motivecharmoccult -----------------------------------------------------------------------------------------
        // EA's body reads the motive from the cast's own Definition: it runs with the right one, then the field goes back.
        public class WspCharmHook
        {
            public void GoodHook()
            {
                MagicWand.CastMotiveCharm c = (MagicWand.CastMotiveCharm)(object)this;
                MagicWand.CastMotiveCharm.Definition d = c.InteractionDefinition as MagicWand.CastMotiveCharm.Definition;
                CommodityKind kind = d.mMotiveAffected, real = WspKindOf(c.Target, kind);
                if (real == kind || !WspOn("motivecharmoccult", kWspMotive)) { GoodOrig(); return; }
                d.mMotiveAffected = real;
                try { GoodOrig(); }
                finally { d.mMotiveAffected = kind; }
            }
            public void GoodOrig() { }

            public void BadHook()  // EA's charm backfires on the target
            {
                MagicWand.CastMotiveCharm c = (MagicWand.CastMotiveCharm)(object)this;
                MagicWand.CastMotiveCharm.Definition d = c.InteractionDefinition as MagicWand.CastMotiveCharm.Definition;
                CommodityKind kind = d.mMotiveAffected, run, then;
                float level;
                if (!WspCursePlan(c.Target, kind, out run, out then, out level) || !WspOn("motivecharmoccult", kWspMotive)) { BadOrig(); return; }
                d.mMotiveAffected = run;
                try { BadOrig(); }
                finally { d.mMotiveAffected = kind; }
                if (then != CommodityKind.None) c.Target.Motives.SetValue(then, level);
            }
            public void BadOrig() { }
        }

        public class WspCurseHook
        {
            public void GoodHook()
            {
                MagicWand.CastMotiveCurse c = (MagicWand.CastMotiveCurse)(object)this;
                MagicWand.CastMotiveCurse.Definition d = c.InteractionDefinition as MagicWand.CastMotiveCurse.Definition;
                CommodityKind kind = d.mMotiveAffected, run, then;
                float level;
                if (!WspCursePlan(c.Target, kind, out run, out then, out level) || !WspOn("motivecharmoccult", kWspMotive)) { GoodOrig(); return; }
                d.mMotiveAffected = run;
                try { GoodOrig(); }
                finally { d.mMotiveAffected = kind; }
                if (then != CommodityKind.None) c.Target.Motives.SetValue(then, level);
            }
            public void GoodOrig() { }

            public void BadHook()  // EA's curse backfires on the caster
            {
                MagicWand.CastMotiveCurse c = (MagicWand.CastMotiveCurse)(object)this;
                MagicWand.CastMotiveCurse.Definition d = c.InteractionDefinition as MagicWand.CastMotiveCurse.Definition;
                CommodityKind kind = d.mMotiveAffected, run, then;
                float level;
                if (!WspCursePlan(c.InstanceActor, kind, out run, out then, out level) || !WspOn("motivecharmoccult", kWspMotive)) { BadOrig(); return; }
                d.mMotiveAffected = run;
                try { BadOrig(); }
                finally { d.mMotiveAffected = kind; }
                if (then != CommodityKind.None) c.InstanceActor.Motives.SetValue(then, level);
            }
            public void BadOrig() { }
        }

        // ---- sunlightmagic ---------------------------------------------------------------------------------------------
        public class WspSunHook
        {
            public void SunHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                Motive magic = bm != null && bm.Actor != null && bm.Actor.Motives != null ? bm.Actor.Motives.GetMotive(CommodityKind.MagicFatigue) : null;
                float before = magic != null ? magic.Value : 0f;
                SunOrig(bm, bi, travelReaddition);
                if (magic == null || !WspOn("sunlightmagic", kWspSun)) return;
                try
                {
                    if (magic.Tuning != null) magic.Value = WspBoostDown(before, (int)sWspBoost.GetValue(null), magic.Tuning.Min, magic.Tuning.Max);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWspSun + 2]++; }
            }
            public void SunOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        // ---- unbreakablespell, trashpileleak ---------------------------------------------------------------------------
        public class WspBreakHook
        {
            public void BreakHook(Sim actor, bool startFx)
            {
                if (actor != null && (actor == sWspBreaker || actor.CurrentInteraction is MagicWand.MagicallyUpgrade))
                {
                    GameObject o = ((ObjectComponent)(object)this).Owner as GameObject;
                    if (o != null && o.Upgradable != null && o.Upgradable.Unbreakable && WspOn("unbreakablespell", kWspBreak)) return;
                }
                BreakOrig(actor, startFx);
            }
            public void BreakOrig(Sim actor, bool startFx) { }
        }

        public class WspEpicHook
        {
            public void EpicHook()
            {
                Sim a = ((MagicWand.CastRestoration)(object)this).InstanceActor;
                Lot lot = a.LotCurrent;
                TrashPile[] before = Sims3.Gameplay.Queries.GetObjects<TrashPile>();
                sWspBreaker = a;
                try { EpicOrig(); }
                finally { if (sWspBreaker == a) sWspBreaker = null; }
                int left = WspPilesLeft(before);
                for (int i = 0; i < left; i++)
                {
                    Simulator.Sleep(1u);  // as EA between two piles
                    TrashPile t = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("TrashPileIndoor") as TrashPile;
                    if (t == null) return;
                    Vector3 pos = lot.GetRandomPosition(true, true), fwd = a.ForwardVector;
                    if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(t, ref pos, ref fwd)) { t.Destroy(); continue; }
                    t.SetPosition(pos);
                    t.SetForward(fwd);
                    t.AddToWorld();
                }
            }
            public void EpicOrig() { }
        }

        // Destroys the pile EA created and could not place; returns how many of EA's count were not tried after it.
        static int WspPilesLeft(TrashPile[] before)
        {
            try
            {
                int placed = 0;
                List<TrashPile> lost = new List<TrashPile>();
                foreach (TrashPile t in Sims3.Gameplay.Queries.GetObjects<TrashPile>())
                {
                    if (t == null || t.HasBeenDestroyed || Array.IndexOf(before, t) >= 0) continue;
                    if (t.InWorld || t.InInventory || t.Parent != null) placed++; else lost.Add(t);
                }
                if (lost.Count == 0 || !WspOn("trashpileleak", kWspPile)) return 0;
                foreach (TrashPile t in lost) t.Destroy();
                return (int)Math.Ceiling((float)sWspPiles.GetValue(null)) - placed - 1;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWspPile + 2]++; }
            return 0;
        }

        // ---- plaguegohomehh --------------------------------------------------------------------------------------------
        public class WspDisgustHook
        {
            public static void DisgustHook(Sim sim, ReactionBroadcaster broadcaster)
            {
                if (sim == null || !sim.IsSelectable) { DisgustOrig(sim, broadcaster); return; }
                sWspPlagued = sim;
                try { DisgustOrig(sim, broadcaster); }
                finally { sWspPlagued = null; }
            }
            public static void DisgustOrig(Sim sim, ReactionBroadcaster broadcaster) { }
        }

        public class WspGoHomeHook
        {
            public static bool HomeHook(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Callback startedCallback, Callback completedCallback, Callback failedCallback)
            {
                if (sWspPlagued != null && sim == sWspPlagued && WspOn("plaguegohomehh", kWspPlague)) return false;
                return HomeOrig(sim, drivenSimsGoHomeWith, priority, walkStyle, startedCallback, completedCallback, failedCallback);
            }
            public static bool HomeOrig(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Callback startedCallback, Callback completedCallback, Callback failedCallback) { return false; }
        }

        // ---- applequality ----------------------------------------------------------------------------------------------
        public class WspAppleHook
        {
            public Quality QualityHook()
            {
                TraitFunctions.ConjureApple c = (TraitFunctions.ConjureApple)(object)this;
                try
                {
                    int low = (int)sWspLow.GetValue(c), high = (int)sWspHigh.GetValue(c), sum = 0;
                    int[] weights = TraitFunctions.ConjureApple.kAppleQuality, modifiers = TraitFunctions.ConjureApple.kAppleModifiers;
                    for (int i = low; i <= high; i++) sum += weights[i];
                    int skill = Math.Max(0, Math.Min(modifiers.Length - 1, c.InstanceActor.SkillManager.GetSkillLevel(SkillNames.Spellcasting)));
                    if (sum > 0 && WspOn("applequality", kWspApple))
                        return (Quality)WspQuality(WspPick(weights, low, high, RandomUtil.GetInt(0, sum - 1)), modifiers[skill]);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWspApple + 2]++; }
                return QualityOrig();
            }
            public Quality QualityOrig() { return Quality.Neutral; }
        }

        // ---- hauntrepick -----------------------------------------------------------------------------------------------
        // Can this grave's Sim never haunt again? Destroyed or emptied, brought back to life, or a playable ghost.
        static bool WspGraveDone(Urnstone u)
        {
            if (u.HasBeenDestroyed || u.DeadSimsDescription == null) return true;
            return u.MyGhost != null && (!u.DeadSimsDescription.IsGhost || u.DeadSimsDescription.IsPlayableGhost);
        }

        public class WspHauntHook
        {
            public void FindHook()
            {
                BuffHaunted.BuffInstanceHaunted b = (BuffHaunted.BuffInstanceHaunted)(object)this;
                try
                {
                    // EA keeps the first grave for the whole curse; an empty field makes it choose again
                    if (b.mUrnStone != null && WspGraveDone(b.mUrnStone) && WspOn("hauntrepick", kWspHaunt)) b.mUrnStone = null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWspHaunt + 2]++; }
                FindOrig();
            }
            public void FindOrig() { }
        }
    }
}
