using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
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

namespace Ts3Agent
{
    // Forced repros for docs/6300 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each trigger calls EA's own method on an NPC set up for the test. EA's hooked private methods are called through a bound
    // delegate (Invoke on a hooked method throws TargetException).
    //   toadbackfire_force:       a witch NPC; CastToadify's preparation with the critical failure set. BROKEN = no ToadSim buff.
    //   freezezombiesocial_force: an NPC flagged as a zombie is frozen and thawed, then the flag goes. BROKEN = no socials.
    //   convertfishkeep_force:    a witch NPC with a wand and a fish; CastConvert.Run in a task that is not the Sim's own, where
    //                             EA's DoRoute always fails, so the put-down fails. BROKEN = the fish is gone.
    //   restorelot_force:         CastRestoration.Run for a click 0.6 m inside a lot corner, for an NPC without a wand (EA returns
    //                             before the walk). BROKEN = the aim's circle leaves the lot.
    //   motivecharmoccult_force:  an NPC made a mermaid; the Hygiene charm's success code. BROKEN = hydration unchanged.
    //   sunlightmagic_force:      a witch NPC gets Bathed In Sunlight. BROKEN = MagicFatigue rose.
    //   unbreakablespell_force:   an Unbreakable copy of an object on a nearly empty lot; CastRestoration's backfire. BROKEN = it broke.
    //   plaguegohomehh_force:     DisgustSims on the player's Sim with the flee chance at 100 for that call.
    //   applequality_force:       ConjureApple with the range set to table entry 4 (Neutral). BROKEN = Bad.
    //   hauntrepick_force:        a Haunted instance whose grave is destroyed. BROKEN = it keeps that grave.
    // undo takes back every occult, skill, buff, motive, object and field made for the test.
    public static partial class Handlers
    {
        static readonly string[] kWsfSwitch = { "toadbackfire", "freezezombiesocial", "convertfishkeep", "restorelot", "motivecharmoccult",
            "sunlightmagic", "unbreakablespell", "plaguegohomehh", "applequality", "hauntrepick" };
        static readonly int[] kWsfSlot = { 52000, 52003, 52006, 52009, 52012, 52015, 52018, 52021, 52024, 52030 };  // would / fixed / errors
        const BindingFlags kWsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void WsfVoid();
        delegate bool WsfBool();
        delegate Quality WsfQuality();

        static void RegisterForceWitchSpells()
        {
            Dispatcher.Register("toadbackfire_force", delegate (Args a) { return ForceWsf(a, 0); });
            Dispatcher.Register("freezezombiesocial_force", delegate (Args a) { return ForceWsf(a, 1); });
            Dispatcher.Register("convertfishkeep_force", delegate (Args a) { return ForceWsf(a, 2); });
            Dispatcher.Register("restorelot_force", delegate (Args a) { return ForceWsf(a, 3); });
            Dispatcher.Register("motivecharmoccult_force", delegate (Args a) { return ForceWsf(a, 4); });
            Dispatcher.Register("sunlightmagic_force", delegate (Args a) { return ForceWsf(a, 5); });
            Dispatcher.Register("unbreakablespell_force", delegate (Args a) { return ForceWsf(a, 6); });
            Dispatcher.Register("plaguegohomehh_force", delegate (Args a) { return ForceWsf(a, 7); });
            Dispatcher.Register("applequality_force", delegate (Args a) { return ForceWsf(a, 8); });
            Dispatcher.Register("hauntrepick_force", delegate (Args a) { return ForceWsf(a, 9); });
        }

        static Sim sWsfA, sWsfB;
        static OccultTypes sWsfOcc;
        static bool sWsfSkill, sWsfMotive, sWsfDone, sWsfBroken, sWsfOk;
        static MagicWand sWsfWand;
        static Fish sWsfFish;
        static GameObject sWsfThing;
        static TrashPile[] sWsfPiles;
        static Urnstone sWsfUrn;
        static string sWsfDetail, sWsfError;
        static int[] sWsfBase;

        static int[] WsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 52032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // An adult NPC without any occult and without a wand, alive, on a lot, open to socials.
        static Sim WsfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && !s.SimDescription.IsZombie && !s.SimDescription.IsEP11Bot
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.CanBeSocializedWith && !s.IsOutfitPending()
                    && s.Inventory != null && s.Inventory.AmountIn<MagicWand>() == 0) return s;
            return null;
        }

        static void WsfOccult(Sim s, OccultTypes t)
        {
            if (!s.OccultManager.AddOccultType(t, false, false, false)) throw new McpException("force: could not make " + s.FullName + " a " + t + " for the test");
            sWsfOcc = t;
        }

        static Delegate WsfBind(Type fn, object o, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, kWsfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("force: " + t.Name + "." + name + " not found");
            return Delegate.CreateDelegate(fn, o, m);  // bind-ok: EA's concrete, non-generic method on an instance of its own class
        }

        static FieldInfo WsfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kWsfAll);
            if (f == null) throw new McpException("force: " + t.Name + "." + name + " not found");
            return f;
        }

        // EA code that may wait runs in its own task; `read` fails while it has not ended.
        static void WsfTask(WsfVoid run)
        {
            sWsfDone = false; sWsfError = null;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { run(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sWsfError = e.GetType().Name + ": " + e.Message; }
                sWsfDone = true;
            }));
        }

        static bool sWsfBroke;
        // unbreakablespell: both arms take the same NPC, lot and spot (kept over op undo)
        static Sim sWsfSpellSim;
        static Lot sWsfSpellLot;
        static Vector3 sWsfSpellSpot;
        static bool sWsfHeld;

        static bool WsfSame(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && !s.IsSelectable && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost; }

        static string WsfWhere(Sim s)
        {
            Lot by = LotManager.GetLotAtPoint(s.Position);
            return "lot " + (s.LotCurrent == null ? "none" : s.LotCurrent.IsWorldLot ? "street" : s.LotCurrent.LotId.ToString("X")) + ", position on lot " + (by == null || by.IsWorldLot ? "street" : by.LotId.ToString("X"))
                + ", in the world " + s.InWorld + ", parent " + (s.Parent != null ? s.Parent.GetType().Name : "none") + ", posture " + (s.Posture != null ? s.Posture.GetType().Name : "none")
                + ", doing " + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "nothing");
        }

        // Runs in a task. Puts the NPC on the object's lot and waits until the game says so: up to 8 tries of about 4 s, each on another spot.
        // The reset takes him out of a car, a seat or a walk, which would take him away again after the placing.
        static void WsfPlace(Sim a, Lot lot)
        {
            string last = "no try";
            if (sWsfThing.LotCurrent != lot) throw new McpException("setup: the object is on lot " + (sWsfThing.LotCurrent == null ? "none" : sWsfThing.LotCurrent.LotId.ToString("X")) + ", not on " + lot.LotId.ToString("X"));
            for (int n = 1; n <= 8; n++)
            {
                if (a.LotCurrent == lot && a.Parent == null) return;
                a.InteractionQueue.CancelAllInteractions();
                a.SetObjectToReset();
                for (int i = 0; i < 20; i++) Simulator.Sleep(0u);
                if (a.HasBeenDestroyed || sWsfA != a) throw new McpException("setup: the NPC left the world, or the step was undone, at try " + n);
                Vector3 near = sWsfSpellSpot, pos, fwd;
                if (n > 1 && !RrSpot(lot, a, false, out near)) { last = "try " + n + ": no free ground on the lot"; continue; }
                if (!World.FindGoodLocation(a.ObjectId, new World.FindGoodLocationParams(near), out pos, out fwd)) { last = "try " + n + ": no room for a Sim at the spot"; continue; }
                if (LotManager.GetLotAtPoint(pos) != lot) { last = "try " + n + ": the free place next to the spot is off the lot"; continue; }
                a.SetPosition(pos); a.SetForward(fwd);
                for (int i = 0; i < 60 && a.LotCurrent != lot; i++) Simulator.Sleep(0u);
                if (a.HasBeenDestroyed || sWsfA != a) throw new McpException("setup: the NPC left the world, or the step was undone, at try " + n);
                if (a.LotCurrent != lot) last = "try " + n + ": " + WsfWhere(a);
            }
            if (a.LotCurrent != lot || a.Parent != null) throw new McpException("setup: the NPC did not get to the object's lot " + lot.LotId.ToString("X") + " in 8 tries; last: " + last + "; now " + WsfWhere(a));
        }

        static bool WsfRingOnLot(Vector3 p, Lot lot, float r)
        {
            for (int i = 0; i < 8; i++)
            {
                double a = Math.PI / 4.0 * i;
                if (LotManager.GetLotAtPoint(p + new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)) * r) != lot) return false;
            }
            return true;
        }

        static void WsfSetup(int part)
        {
            Sim a = sWsfA;
            if (part == 0 || part == 5) WsfOccult(a, OccultTypes.Witch);
            if (part == 1)
            {
                a.SimDescription.IsZombie = true;  // the flag alone: BreakOutSim reads nothing else of the zombie
                a.BuffManager.AddElement(BuffNames.FrozenSolid, Origin.FromSpell);
                if (!a.BuffManager.HasElement(BuffNames.FrozenSolid)) throw new McpException("freezezombiesocial_force: Frozen Solid was refused");
            }
            else if (part == 2)
            {
                WsfOccult(a, OccultTypes.Witch);
                if (a.Inventory.AmountIn<MagicWand>() == 0)
                {
                    sWsfWand = GlobalFunctions.CreateObjectOutOfWorld("magicWandClassic", ProductVersion.EP7) as MagicWand;
                    if (sWsfWand == null || !a.Inventory.TryToAdd(sWsfWand)) throw new McpException("convertfishkeep_force: no wand");
                }
                sWsfFish = Fish.MakeFish(FishType.Goldfish, false);
                // TryToAdd destroys a fish given to an NPC and still says true: the first runs cast on a destroyed fish
                if (sWsfFish == null || !a.Inventory.TryToAddTemporary(sWsfFish) || sWsfFish.HasBeenDestroyed || !sWsfFish.InInventory) throw new McpException("convertfishkeep_force: the NPC did not get the fish");
            }
            else if (part == 4)
            {
                WsfOccult(a, OccultTypes.Mermaid);
                if (!a.Motives.HasMotive(CommodityKind.MermaidDermalHydration)) throw new McpException("motivecharmoccult_force: the mermaid has no hydration motive");
            }
            else if (part == 5)
            {
                if (!a.Motives.HasMotive(CommodityKind.MagicFatigue)) { a.Motives.CreateMotive(CommodityKind.MagicFatigue); sWsfMotive = true; }
                if (!a.Motives.HasMotive(CommodityKind.MagicFatigue)) throw new McpException("sunlightmagic_force: no MagicFatigue motive");
                a.BuffManager.RemoveElement(BuffNames.BathedInSunlight);
            }
            else if (part == 6)
            {
                GameObject model = null;
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                    if (o != null && o.InWorld && o.Repairable != null && o.Upgradable != null && o.Upgradable.PossibleUpgrades != null
                        && new List<Upgrade>(o.Upgradable.PossibleUpgrades).Contains(Upgrade.Unbreakable)) { model = o; break; }
                if (model == null) throw new McpException("unbreakablespell_force: no object with an Unbreakable upgrade in the world");
                if (a != sWsfSpellSim) sWsfSpellLot = null;
                Lot best = sWsfSpellLot;
                int fewest = best != null ? 0 : 60;  // the backfire breaks and dirties the whole lot: take one with next to nothing on it
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                {
                    if (l.Household != null) continue;
                    int n = l.GetObjects<GameObject>().Length;
                    if (n < fewest) { fewest = n; best = l; }
                }
                if (best == null) throw new McpException("unbreakablespell_force: no nearly empty lot without a household");
                Vector3 at = sWsfSpellSpot;
                if (best != sWsfSpellLot && !RrSpot(best, a, false, out at)) throw new McpException("unbreakablespell_force: no free ground on the lot");
                sWsfSpellSim = a; sWsfSpellLot = best; sWsfSpellSpot = at;
                sWsfThing = GlobalFunctions.CreateObject(model.GetResourceKey(), at, 0, Vector3.UnitZ) as GameObject;
                if (sWsfThing == null || sWsfThing.Upgradable == null || sWsfThing.Repairable == null) throw new McpException("unbreakablespell_force: could not copy " + model.GetType().Name);
                sWsfThing.Upgradable.CurrentUpgrade = Upgrade.Unbreakable;
                a.Autonomy.IncrementAutonomyDisabled(); sWsfHeld = true;  // nothing of his own until op undo
                sWsfPiles = Sims3.Gameplay.Queries.GetObjects<TrashPile>();
            }
            else if (part == 9)
            {
                sWsfUrn = GlobalFunctions.CreateObjectOutOfWorld("UrnstoneHuman") as Urnstone;
                if (sWsfUrn == null) throw new McpException("hauntrepick_force: could not create a grave");
                sWsfUrn.Destroy();
            }
        }

        static void WsfTrigger(int part)
        {
            Sim a = sWsfA, b = sWsfB;
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            sWsfDone = true;
            if (part == 0)
            {
                MagicWand.CastToadify cast = MagicWand.CastToadify.Singleton.CreateInstance(b, a, p, false, true) as MagicWand.CastToadify;
                WsfField(typeof(MagicWand.CastSpell), "mSpellCastingEpiclyFailed").SetValue(cast, true);
                WsfBool prep = (WsfBool)WsfBind(typeof(WsfBool), cast, typeof(MagicWand.CastToadify), "AdditionalInteractionPreparation");
                a.ClearExitReasons();
                WsfTask(delegate { prep(); });
            }
            else if (part == 1)
            {
                if (!a.BuffManager.HasElement(BuffNames.FrozenSolid)) throw new McpException("freezezombiesocial_force: the Sim has thawed by himself (the moodlet lasts 90 sim-minutes)");
                a.SimDescription.IsZombie = true;  // again: something takes the bare flag away within seconds (12-22 load: the thaw saw no zombie)
                a.BuffManager.RemoveElement(BuffNames.FrozenSolid);
                a.SimDescription.IsZombie = false;  // the cure
                bool open = a.CanBeSocializedWith && a.SimDescription.ShowSocialsOnSim;
                sWsfBroken = !open; sWsfOk = open;
                sWsfDetail = a.FullName + " thawed and cured, can be talked to " + open;
            }
            else if (part == 2)
            {
                MagicWand.CastConvert cast = MagicWand.CastConvert.Singleton.CreateInstance(sWsfFish, a, p, false, true) as MagicWand.CastConvert;
                WsfBool run = (WsfBool)WsfBind(typeof(WsfBool), cast, typeof(MagicWand.CastConvert), "Run");
                if (a.SkillManager.GetElement(SkillNames.Spellcasting) == null) sWsfSkill = true;
                WsfTask(delegate { try { run(); } finally { cast.Cleanup(); } });
            }
            else if (part == 3)
            {
                Lot lot = a.LotCurrent;
                Vector3 c = lot.Corners[0], mid = (lot.Corners[0] + lot.Corners[2]) * 0.5f;
                Vector3 at = c + (mid - c).Normalize() * 0.6f;
                if (LotManager.GetLotAtPoint(at) != lot) throw new McpException("restorelot_force: the point next to the corner is not on the lot");
                MagicWand.CastRestoration cast = MagicWand.CastRestoration.Singleton.CreateInstance(Terrain.Singleton, a, p, false, true) as MagicWand.CastRestoration;
                cast.SetTargetPosition(at);
                if (a.SkillManager.GetElement(SkillNames.Spellcasting) == null) sWsfSkill = true;
                ((WsfBool)WsfBind(typeof(WsfBool), cast, typeof(MagicWand.CastRestoration), "Run"))();  // no wand: EA returns before the walk
                Vector3 aim = cast.GetTargetPosition();
                bool inside = WsfRingOnLot(aim, lot, (float)WsfField(typeof(MagicWand.CastRestoration), "kRoutingDistance").GetValue(null));  // 1 m in the shipped tuning, 2 m in the code
                sWsfBroken = !inside; sWsfOk = inside;
                sWsfDetail = "click 0.6 m inside a lot corner, aim moved " + (aim - at).Length().ToString("0.0") + " m, route circle on the lot " + inside;
            }
            else if (part == 4)
            {
                a.Motives.SetValue(CommodityKind.MermaidDermalHydration, -50f);
                MagicWand.CastMotiveCharm.Definition d = new MagicWand.CastMotiveCharm.Definition(CommodityKind.Hygiene, 1);
                InteractionInstance cast = d.CreateInstance(a, b, p, false, true);
                ((WsfVoid)WsfBind(typeof(WsfVoid), cast, typeof(MagicWand.CastMotiveCharm), "OnSpellSuccess"))();
                float v = a.Motives.GetValue(CommodityKind.MermaidDermalHydration);
                sWsfBroken = v < 0f; sWsfOk = v > 90f;
                sWsfDetail = "mermaid's hydration -50, after a Hygiene charm " + v.ToString("0");
            }
            else if (part == 5)
            {
                Motive m = a.Motives.GetMotive(CommodityKind.MagicFatigue);
                m.Value = -50f;
                a.BuffManager.AddElement(BuffNames.BathedInSunlight, Origin.FromSpell);
                sWsfBroken = m.Value > -50f; sWsfOk = m.Value < -50f;
                sWsfDetail = "MagicFatigue -50 (lower is more magic), after Sunlight Charm " + m.Value.ToString("0");
            }
            else if (part == 6)
            {
                InteractionInstance cast = MagicWand.CastRestoration.Singleton.CreateInstance(Terrain.Singleton, a, p, false, true);
                WsfVoid bad = (WsfVoid)WsfBind(typeof(WsfVoid), cast, typeof(MagicWand.CastRestoration), "OnSpellEpicFailure");
                // looked at in every tick of the spell: the object breaks at its start, and a Sim may repair it before op read
                sWsfBroke = false;
                GameObject thing = sWsfThing;
                WsfTask(delegate
                {
                    WsfPlace(a, sWsfSpellLot);
                    a.InteractionQueue.CancelAllInteractions();
                    bad();
                });
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    while (!sWsfDone && !thing.HasBeenDestroyed && !sWsfBroke) { sWsfBroke = thing.Repairable.Broken; Simulator.Sleep(0u); }
                }));
            }
            else if (part == 7)
            {
                string[] names = { "kChanceForDisgustedBuff", "kChanceForNauseousBuff", "kChanceForSickAndTiredBuff", "kChanceForFlee" };
                object[] old = new object[4];
                for (int i = 0; i < 4; i++) old[i] = WsfField(typeof(BuffSickAndTired), names[i]).GetValue(null);
                ReactionBroadcaster rb = new ReactionBroadcaster(a, BuffSickAndTired.DisgustSimsBroadcasterParams, BuffSickAndTired.DisgustSims);
                try
                {
                    for (int i = 0; i < 4; i++) WsfField(typeof(BuffSickAndTired), names[i]).SetValue(null, i == 3 ? 100f : 0f);
                    BuffSickAndTired.DisgustSims(Sim.ActiveActor, rb);
                }
                finally
                {
                    for (int i = 0; i < 4; i++) WsfField(typeof(BuffSickAndTired), names[i]).SetValue(null, old[i]);
                    rb.Dispose();
                }
                sWsfBroken = true; sWsfOk = true;  // the counters say whether EA's go home was reached or skipped
                sWsfDetail = Sim.ActiveActor.FullName + " next to a plagued Sim, go home queued " + Sim.ActiveActor.InteractionQueue.HasInteractionOfType(GoHome.Singleton);
            }
            else if (part == 8)
            {
                InteractionInstance c = TraitFunctions.ConjureApple.Singleton.CreateInstance(a, a, p, false, true);
                WsfField(typeof(TraitFunctions.ConjureApple), "mLowQualityIndex").SetValue(c, 4);
                WsfField(typeof(TraitFunctions.ConjureApple), "mHighQualityIndex").SetValue(c, 4);
                Quality q = ((WsfQuality)WsfBind(typeof(WsfQuality), c, typeof(TraitFunctions.ConjureApple), "GetQualityFromWeights"))();
                int bonus = TraitFunctions.ConjureApple.kAppleModifiers[Math.Max(0, Math.Min(10, a.SkillManager.GetSkillLevel(SkillNames.Spellcasting)))];
                sWsfBroken = (int)q == 4 + bonus; sWsfOk = (int)q == 5 + bonus;
                sWsfDetail = "table entry 4 (Neutral), skill bonus " + bonus + ", apple " + q;
            }
            else
            {
                BuffHaunted.BuffInstanceHaunted h = new BuffHaunted.BuffInstanceHaunted();
                h.mHauntedSim = a;
                h.mUrnStone = sWsfUrn;
                h.FindUrnstone();
                bool kept = h.mUrnStone == sWsfUrn;
                sWsfBroken = kept; sWsfOk = !kept;
                sWsfDetail = "grave destroyed " + sWsfUrn.HasBeenDestroyed + ", curse keeps it " + kept + ", new grave " + (h.mUrnStone != null && !kept);
            }
        }

        static object ForceWsf(Args args, int part)
        {
            RequireLive();
            string sw = kWsfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sWsfA != null; WsfUndo(); return r; }
            if (op == "setup")
            {
                WsfUndo();
                if (part == 7 && Sim.ActiveActor == null) throw new McpException(sw + "_force: no active Sim");
                Sim a = part == 6 && WsfSame(sWsfSpellSim) ? sWsfSpellSim : WsfPick(null), b = WsfPick(a);
                if (a == null || b == null) throw new McpException(sw + "_force: not enough adult NPCs without an occult and a wand on a lot");
                sWsfA = a; sWsfB = b;
                try { a.InteractionQueue.CancelAllInteractions(); WsfSetup(part); }
                catch (Exception) { WsfUndo(); throw; }
                r["sim"] = a.FullName; r["sim2"] = b.FullName;
                return r;
            }
            if (sWsfA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sWsfBase = (int[])WsfCounters().Clone();
                try { WsfTrigger(part); }
                catch (Exception) { sWsfBase = null; throw; }  // op over must not answer true for a trigger that did nothing
                r["triggered"] = true;
                return r;
            }
            if (op == "over") { r["over"] = sWsfBase != null && sWsfDone; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sWsfBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (!sWsfDone) throw new McpException(sw + "_force: EA's code still runs");
            if (sWsfError != null) throw new McpException(sw + "_force: " + (sWsfError.Contains("setup: ") ? "" : "EA's code threw ") + sWsfError);
            if (part == 0)
            {
                bool toad = sWsfA.BuffManager.HasElement(BuffNames.ToadSim);
                sWsfBroken = !toad; sWsfOk = toad;
                sWsfDetail = "Toadify's critical failure, " + sWsfA.FullName + " is a toad " + toad;
            }
            else if (part == 2)
            {
                bool kept = !sWsfFish.HasBeenDestroyed && sWsfFish.InInventory;
                sWsfBroken = !kept; sWsfOk = kept;
                sWsfDetail = "put-down failed, fish back in the inventory " + kept;
            }
            else if (part == 6)
            {
                bool now = sWsfThing.Repairable.Broken, broke = sWsfBroke || now;
                sWsfBroken = broke; sWsfOk = !broke;
                sWsfDetail = "Unbreakable " + sWsfThing.GetType().Name + " after Restoration's backfire by " + sWsfA.FullName + ", broken " + broke + " (now " + now + ")";
            }
            int[] c = WsfCounters();
            int ws = kWsfSlot[part];
            int would = c[ws] - sWsfBase[ws], fixd = c[ws + 1] - sWsfBase[ws + 1], err = c[ws + 2] - sWsfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sWsfBroken ? "BROKEN" : fixd > 0 && would == 0 && sWsfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sWsfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WsfUndo()
        {
            Sim a = sWsfA;
            if (a != null && !a.HasBeenDestroyed)
            {
                a.AddExitReason(ExitReason.CanceledByScript);  // ends a wait for an outfit in the Toadify task
                a.InteractionQueue.CancelAllInteractions();
                if (sWsfHeld) a.Autonomy.DecrementAutonomyDisabled();
                a.BuffManager.RemoveElement(BuffNames.ToadSim);
                a.BuffManager.RemoveElement(BuffNames.FrozenSolid);
                a.BuffManager.RemoveElement(BuffNames.SoCold);
                a.BuffManager.RemoveElement(BuffNames.BathedInSunlight);
                a.SimDescription.IsZombie = false;
                a.SimDescription.ShowSocialsOnSim = true;
                if (!a.CanBeSocializedWith) a.EnableSocialsOnSim();  // the off arm's leftover block (the picked Sim had none)
                if (sWsfMotive) a.Motives.RemoveMotive(CommodityKind.MagicFatigue);
                if (sWsfSkill && a.SkillManager.GetElement(SkillNames.Spellcasting) != null) a.SkillManager.RemoveElement(SkillNames.Spellcasting);
                foreach (MagicWand w in a.Inventory.FindAll<MagicWand>(false)) { a.Inventory.RemoveByForce(w); w.Destroy(); }  // the picked Sim had none
                if (sWsfOcc != OccultTypes.None && a.OccultManager.HasOccultType(sWsfOcc)) a.OccultManager.RemoveOccultType(sWsfOcc);
                if (sWsfThing != null) Sim.MakeSimGoHome(a, false);
            }
            if (sWsfFish != null && !sWsfFish.HasBeenDestroyed)
            {
                if (a != null && sWsfFish.InInventory) a.Inventory.RemoveByForce(sWsfFish);
                sWsfFish.Destroy();
            }
            if (sWsfPiles != null)
                foreach (TrashPile t in Sims3.Gameplay.Queries.GetObjects<TrashPile>())
                    if (t != null && Array.IndexOf(sWsfPiles, t) < 0 && (!t.InWorld || (sWsfThing != null && t.LotCurrent == sWsfThing.LotCurrent))) t.Destroy();
            if (sWsfThing != null && !sWsfThing.HasBeenDestroyed) sWsfThing.Destroy();
            sWsfA = null; sWsfB = null; sWsfOcc = OccultTypes.None; sWsfSkill = false; sWsfMotive = false; sWsfDone = false; sWsfBroken = false; sWsfOk = false;
            sWsfWand = null; sWsfFish = null; sWsfThing = null; sWsfPiles = null; sWsfUrn = null; sWsfDetail = null; sWsfError = null; sWsfBase = null; sWsfHeld = false;
        }
    }
}
