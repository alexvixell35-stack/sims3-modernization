using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.TuningValues;

namespace Ts3Fixes
{
    // When things go wrong at home (docs/12190). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   partybreak     [112200-112202] ON   at a juice kegger EA's 40 percent is a chance, not a factor of 40
    //   malepregsafe   [112203-112205] ON   a man who carries an alien baby cannot be killed, like every other pregnant Sim
    //   stuffback      [112206-112208] ON   "Stuff Taken" goes when everything the burglar took is back
    //   stolenputback  [112209-112211] ON   returned goods stand where they stood when the place is still free
    //   puddlestep     [112212-112214] ON   a leak beside a wall looks at each next tile from the right place
    public static partial class Fixes
    {
        const int kHemParty = 112200, kHemPreg = 112203, kHemStuff = 112206, kHemPut = 112209, kHemPuddle = 112212;
        const BindingFlags kHemAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HemDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HemTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HemDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HemHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyHomeEmergency()
        {
            // partybreak: called by B12KbHook.BreakHook (Batch591Logic.cs). The hunger part of malepregsafe: called by
            // ShpDistressHook.DistressHook (ShowerShare.cs). Both of EA's methods can hold one original only.
            if (ShortcutOn("malepregsafe"))
            {
                Patch(typeof(Sim), "CanBeKilled", Type.EmptyTypes, typeof(HemKillHook), "CanHook", "CanOrig");
                Patch(typeof(AgingManager), "AgeTransitionWithoutCake", new Type[] { typeof(AgingState), typeof(bool) }, typeof(HemAgeHook), "AgeHook", "AgeOrig");
            }
            if (ShortcutOn("stuffback") || ShortcutOn("stolenputback"))
                Patch(typeof(BurglarSituation), "ReturnStolenGoods", Type.EmptyTypes, typeof(HemGoodsHook), "GoodsHook", "GoodsOrig");
            if (ShortcutOn("puddlestep") && HemPuddleReady())
                Patch(typeof(PuddleManager), "AddPuddle", sHemPuddleArgs, typeof(HemPuddleHook), "PuddleHook", "PuddleOrig");
        }

        // ---- partybreak --------------------------------------------------------------------------------------------------

        static WeakReference sHemParty;                                        // the kegger the list below belongs to
        static readonly List<ObjectGuid> sHemTried = new List<ObjectGuid>();   // objects that had their 40 percent at it; not saved

        // EA's comment: "% chance that each object may break while party is on". So each object gets that chance once per party,
        // at its first use; every later use has the usual chance of a wild party.
        internal static float HemPartyChance(float usual, float wild, float percent, bool first, float luck)
        {
            float n = usual * wild;
            return (first && n < percent ? percent : n) * luck;
        }

        static JuiceKeggerParty HemKegger(GameObject o)
        {
            foreach (JuiceKeggerParty p in Situation.GetSituations<JuiceKeggerParty>()) if (p.Lot == o.LotCurrent) return p;
            return null;
        }

        // First use of this object at this party? Notes it.
        static bool HemFirst(object party, ObjectGuid id)
        {
            if (sHemParty == null || sHemParty.Target != party) { sHemParty = new WeakReference(party); sHemTried.Clear(); }
            if (sHemTried.Contains(id)) return false;
            sHemTried.Add(id);
            return true;
        }

        // -1 = not ours (no kegger on the lot, or the switch is off); 0 = did not break; 1 = broke.
        // additional = 100: EA breaks the object on purpose; EA's way then.
        internal static int HemPartyBreak(RepairableComponent rc, int additional, Sim actor)
        {
            try
            {
                GameObject o = rc.Owner;
                if (actor == null || additional >= 100 || !GameUtils.IsInstalled(ProductVersion.EP9)) return -1;
                if (o.Upgradable != null && o.Upgradable.Unbreakable || !rc.CanBreak()) return -1;
                JuiceKeggerParty p = HemKegger(o);
                if (p == null || !HemTry("partybreak", kHemParty)) return -1;
                float luck = 1f;
                if (actor.BuffManager.HasLuckyBuff()) luck *= TraitTuning.FeelingLuckyTraitObjectBreakMultiplier;
                if (actor.BuffManager.HasUnluckyBuff()) luck *= TraitTuning.FeelingUnluckyTraitObjectBreakMultiplier;
                if (o.LotCurrent.IsDormitoryLot) luck *= (float)sKbDorm.GetValue(null);
                float usual = (int)sKbChance.Invoke(rc, null) + additional;  // ChanceOfBreak is not hooked
                float n = HemPartyChance(usual, GameUtils.IsInstalled(ProductVersion.EP4) ? WildParty.kBreakageMultiplier : 1f, JuiceKeggerParty.kPercentageMultiplierForObjectsBreaking, HemFirst(p, o.ObjectId), luck);
                bool broke = RandomUtil.RandomChance(n);
                if (broke) rc.BreakObject(actor, false);
                HemDone(true, kHemParty);
                return broke ? 1 : 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHemParty + 2]++; return -1; }
        }

        // ---- malepregsafe ------------------------------------------------------------------------------------------------

        static readonly FieldInfo sHemAged = typeof(AgingState).GetField("SimDescription", kHemAll);
        static SimDescription sHemAging;  // his life ends of old age at this moment: that stays

        static bool HemCarries(Sim s) { return s != null && s.BuffManager != null && !s.SimDescription.IsPregnant && s.BuffManager.HasElement(BuffNames.MalePregnancy); }

        // EA asks this before every death. It refuses for a pregnant Sim, but looks only for the record a man does not have.
        public class HemKillHook
        {
            public bool CanHook()
            {
                bool r = CanOrig();
                if (!r) return false;
                try
                {
                    Sim s = (Sim)(object)this;
                    if (HemCarries(s) && s.SimDescription != sHemAging && HemTry("malepregsafe", kHemPreg)) { HemDone(true, kHemPreg); return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHemPreg + 2]++; }
                return r;
            }
            public bool CanOrig() { return false; }
        }

        public class HemAgeHook
        {
            public void AgeHook(AgingState agingState, bool allowNpcToAgeViaInteraction)
            {
                SimDescription was = sHemAging;
                sHemAging = agingState == null || sHemAged == null ? null : sHemAged.GetValue(agingState) as SimDescription;
                try { AgeOrig(agingState, allowNpcToAgeViaInteraction); }
                finally { sHemAging = was; }
            }
            public void AgeOrig(AgingState agingState, bool allowNpcToAgeViaInteraction) { }
        }

        static readonly FieldInfo sHemHunger = typeof(Motive).GetField("kHungerMinValueSimWhoCantStarve", kHemAll);

        // Hunger or thirst has reached the end: EA puts a pregnant Sim back to this value. True = done, EA's method is not needed.
        internal static bool HemHunger(Sim sim, CommodityKind c)
        {
            try
            {
                if (c != CommodityKind.Hunger && c != CommodityKind.VampireThirst || !HemCarries(sim) || sHemHunger == null || !HemTry("malepregsafe", kHemPreg)) return false;
                CommodityKind k = sim.SimDescription.IsVampire && sim.SimDescription.YoungAdultOrAbove ? CommodityKind.VampireThirst : CommodityKind.Hunger;
                sim.Motives.SetValue(k, (float)sHemHunger.GetValue(null));
                HemDone(true, kHemPreg);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHemPreg + 2]++; return false; }
        }

        // ---- stuffback, stolenputback ------------------------------------------------------------------------------------

        // Harvested fruit goes without the moodlet and has no place of its own.
        static bool HemFruit(GameObject g) { return g is IHarvestable; }

        // Too high to have stood on the floor: it stood on furniture that is gone or has moved, so it goes to the family inventory. 20 cm is our
        // own number: over EA's platforms (19 cm), under any table.
        internal static bool HemInAir(float y, float floor) { return y - floor > 0.2f; }

        // A hidden stolen object keeps its position (EA's "come and see" marks use it too). On furniture: the free slot at that spot.
        static bool HemPutBack(GameObject g, Lot lot)
        {
            if (g == null || g.HasBeenDestroyed || HemFruit(g) || g.LotCurrent != lot || g.Parent != null) return false;
            Vector3 pos = g.Position, fwd = g.ForwardVector;
            bool there = false;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(pos, 3f))
            {
                if (o == g || o is Sim || !o.InWorld) continue;
                Slot[] slots = o.GetContainmentSlots();
                if (slots == null) continue;
                foreach (Slot s in slots)
                {
                    if ((o.GetPositionOfSlot(s) - pos).LengthSqr() > 0.0025f) continue;  // 5 cm: the same spot
                    if (o.GetContainedObject(s) != null) return false;
                    there = g.ParentToSlot(o, s);
                    break;
                }
                if (there) break;
            }
            if (!there)
            {
                if (HemInAir(pos.y, World.SnapToFloor(pos).y)) return false;
                if (!World.TestObjectPlacement(g.ObjectId, TestObjectPlacementBooleans.None, pos, fwd)) return false;
                g.SetPosition(pos);
                g.SetForward(fwd);
            }
            g.AddToWorld();
            g.SetOpacity(1f, 0f);  // the burglar faded it out
            return g.InWorld;
        }

        public class HemGoodsHook
        {
            public void GoodsHook()
            {
                BurglarSituation b = (BurglarSituation)(object)this;
                List<GameObject> goods = new List<GameObject>(b.StolenObjects), put = new List<GameObject>();
                Household h = b.Lot == null ? null : b.Lot.EffectiveHousehold;
                foreach (GameObject g in goods)
                {
                    try
                    {
                        if (HemFruit(g) || !HemTry("stolenputback", kHemPut)) continue;
                        if (!HemPutBack(g, b.Lot)) continue;  // no room: the family inventory, as always
                        put.Add(g);
                        b.StolenObjects.Remove(g);
                        HemDone(true, kHemPut);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kHemPut + 2]++; }
                }
                GoodsOrig();
                try
                {
                    if (h == null || goods.TrueForAll(HemFruit)) return;
                    foreach (GameObject g in goods)
                        if (g == null || g.HasBeenDestroyed || !put.Contains(g) && !h.SharedFamilyInventory.Inventory.Contains(g)) return;
                    foreach (Sim s in h.Sims)
                    {
                        BuffInstance i = s.BuffManager.GetElement(BuffNames.StuffTaken);
                        if (i == null || i.BuffOrigin != Origin.FromBurglar || !HemTry("stuffback", kHemStuff)) continue;
                        s.BuffManager.RemoveElement(BuffNames.StuffTaken);
                        HemDone(!s.BuffManager.HasElement(BuffNames.StuffTaken), kHemStuff);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHemStuff + 2]++; }
            }
            public void GoodsOrig() { }
        }

        // ---- puddlestep --------------------------------------------------------------------------------------------------

        delegate void HemMove(ref LotLocation location, ref ushort mask, CompassDirection d);
        delegate bool HemFull(ulong lotId, LotLocation location, ushort mask);
        delegate void HemScore(ulong lotId, LotLocation location, ushort mask, List<CompassDirection> dirs);
        static readonly Type[] sHemPuddleArgs = { typeof(ulong), typeof(LotLocation), typeof(CompassDirection), typeof(int).MakeByRefType(), typeof(float), typeof(LotLocation).MakeByRefType(), typeof(ushort) };
        static HemMove sHemMove;
        static HemFull sHemFull;
        static HemScore sHemScore;
        static FieldInfo sHemDirs, sHemInverse, sHemDepth, sHemRadius;

        static bool HemPuddleReady()
        {
            Type t = typeof(PuddleManager);
            MethodInfo move = t.GetMethod("MovePuddleLocation", kHemAll), full = t.GetMethod("HasEntirePuddle", kHemAll, null, new Type[] { typeof(ulong), typeof(LotLocation), typeof(ushort) }, null), score = t.GetMethod("ScoreTiles", kHemAll);
            sHemDirs = t.GetField("sDirections", kHemAll); sHemInverse = t.GetField("sInverseDirections", kHemAll);
            sHemDepth = t.GetField("sMaxRecursionDepth", kHemAll); sHemRadius = t.GetField("kMaxPuddleRadius", kHemAll);
            if (!HemHave("puddlestep", move, "MovePuddleLocation") || !HemHave("puddlestep", full, "HasEntirePuddle") || !HemHave("puddlestep", score, "ScoreTiles")
                || !HemHave("puddlestep", sHemDirs, "sDirections") || !HemHave("puddlestep", sHemInverse, "sInverseDirections") || !HemHave("puddlestep", sHemDepth, "sMaxRecursionDepth") || !HemHave("puddlestep", sHemRadius, "kMaxPuddleRadius")) return false;
            sHemMove = (HemMove)Delegate.CreateDelegate(typeof(HemMove), move);     // bind-ok: static
            sHemFull = (HemFull)Delegate.CreateDelegate(typeof(HemFull), full);     // bind-ok: static
            sHemScore = (HemScore)Delegate.CreateDelegate(typeof(HemScore), score); // bind-ok: static
            return true;
        }

        // Only the case of a tile that cannot hold water is ours; the rest is EA's.
        public class HemPuddleHook
        {
            public static bool PuddleHook(ulong lotId, LotLocation location, CompassDirection origin, ref int depth, float timeout, ref LotLocation made, ushort mask)
            {
                if (SeasonsManager.Enabled && SeasonsManager.DisallowOutdoorPuddles && !SeasonsManager.IsShelteredFromPrecipitation(lotId, location) || sHemFull(lotId, location, mask) || PuddleManager.IsValidPuddleLocation(lotId, location) || !HemTry("puddlestep", kHemPuddle))
                    return PuddleOrig(lotId, location, origin, ref depth, timeout, ref made, mask);
                depth++;
                if (depth > Math.Min((int)sHemRadius.GetValue(null), (int)sHemDepth.GetValue(null))) return false;
                CompassDirection[] inverse = (CompassDirection[])sHemInverse.GetValue(null);
                List<CompassDirection> dirs = new List<CompassDirection>((CompassDirection[])sHemDirs.GetValue(null));
                dirs.Remove(origin);
                sHemScore(lotId, location, mask, dirs);
                HemDone(true, kHemPuddle);
                foreach (CompassDirection d in dirs)
                {
                    LotLocation next = location;  // each try starts from this tile
                    ushort m = mask;
                    sHemMove(ref next, ref m, d);
                    if (PuddleManager_AddPuddle(lotId, next, inverse[(int)d], ref depth, timeout, ref made, m)) return true;
                }
                return false;
            }
            public static bool PuddleOrig(ulong lotId, LotLocation location, CompassDirection origin, ref int depth, float timeout, ref LotLocation made, ushort mask) { return false; }
        }

        // The next tile, through the same hook.
        static bool PuddleManager_AddPuddle(ulong lotId, LotLocation l, CompassDirection o, ref int depth, float t, ref LotLocation made, ushort m) { return HemPuddleHook.PuddleHook(lotId, l, o, ref depth, t, ref made, m); }
    }
}
