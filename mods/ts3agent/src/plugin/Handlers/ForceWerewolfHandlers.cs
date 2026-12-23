using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6100 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   wolfpackend_force:     two NPCs made werewolves; trigger queues EA's follower hunt on one (EA's instance, Leader set, in the
    //                          leader hunt's follower list) and op end runs the leader hunt's Cleanup, as a leader that is cancelled
    //                          before it chose a lot does. BROKEN = the follower still hunts (would up); FIXED = it stopped (fixed up).
    //                          EA tests the kind of ground at the click point, and a pack member's hunt has none (0, 0, 0): run r22-q5 was
    //                          refused there. The step gives the hunt a point on grass; eaPush tells whether EA's own push passes in this world.
    //   topdogloser_force:     a werewolf NPC and an NPC that is none; trigger calls EA's SocialCallback.AfterFight with the other
    //                          Sim as the winning actor. BROKEN = the beaten werewolf has Top Dog.
    //   dyingbite_force:       two NPCs without an occult get the werewolf bite and the vampire bite; trigger sets their death style
    //                          and removes the buff, in KillSim's order. BROKEN = both turn. The death style is cleared at once.
    //   hunterstormtest_force: a werewolf NPC given a Pregnancy object for the test and a Weather Stone (the step makes one if none stands);
    //                          trigger runs EA's SummonWeather Test. BROKEN = it passes; FIXED = refused with EA's text.
    //   gathererhunt_force:    an NPC with Gatherer (added for the test); trigger asks EA's GetIndexFromWeights with every weight
    //                          on the lowest band. BROKEN = band 0; FIXED = a higher band.
    //   exwolfmotive_force:    an NPC that is no werewolf with a maxed Lycanthropy skill (added for the test), as after a cure;
    //                          trigger calls EA's Motives.SimIsAWereWolf. BROKEN = true.
    // undo takes back every occult, trait, skill, buff and field changed for the test and cancels the Sims' queues, in a task of its own:
    // EA rebuilds the outfits of a cured vampire, and the agent did not answer for longer than the runner waits (r22-q5). op idle: it is over.
    public static partial class Handlers
    {
        delegate bool WwfStoneTestFn(Sim a, WeatherStone target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate int WwfBandFn(ref int[] weights);
        static readonly string[] kWwfSwitch = { "wolfpackend", "topdogloser", "dyingbite", "hunterstormtest", "gathererhunt", "exwolfmotive" };
        const int kWwfFirst = 50200;  // would / fixed / errors, three slots a switch
        const BindingFlags kWwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceWerewolf()
        {
            Dispatcher.Register("wolfpackend_force", delegate (Args a) { return ForceWwf(a, 0); });
            Dispatcher.Register("topdogloser_force", delegate (Args a) { return ForceWwf(a, 1); });
            Dispatcher.Register("dyingbite_force", delegate (Args a) { return ForceWwf(a, 2); });
            Dispatcher.Register("hunterstormtest_force", delegate (Args a) { return ForceWwf(a, 3); });
            Dispatcher.Register("gathererhunt_force", delegate (Args a) { return ForceWwf(a, 4); });
            Dispatcher.Register("exwolfmotive_force", delegate (Args a) { return ForceWwf(a, 5); });
        }

        static Sim sWwfA, sWwfB;
        static OccultTypes sWwfOccA, sWwfOccB;
        static bool sWwfTraitA, sWwfTraitB, sWwfGatherer, sWwfSkill, sWwfPreg, sWwfHeld, sWwfDone;
        static Terrain.WerewolfHuntTerrain sWwfLead, sWwfFollow;
        static List<Terrain.WerewolfHuntTerrain> sWwfFollowers;  // the leader hunt's own list
        static bool sWwfUndoing;
        static WeatherStone sWwfStone;
        static bool sWwfStoneMade;
        static WeatherStone.WeatherStoneState sWwfStoneOld;
        static readonly FieldInfo sWwfStoneState = typeof(WeatherStone).GetField("mWeatherStoneState", kWwfAll);
        static string sWwfDetail;
        static bool sWwfBroken, sWwfOk;
        static int[] sWwfBase;

        static int[] WwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 50217) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // An NPC adult without any occult, alive, on a lot.
        static Sim WwfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.IsSleeping && !s.SimInRabbitHolePosture && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.BuffManager.HasElement(BuffNames.OnceBittenTwiceShy) && !s.BuffManager.HasElement(BuffNames.VampireBite)) return s;
            return null;
        }

        static readonly List<TraitNames> sWwfTraitsOut = new List<TraitNames>();  // the Sim's own traits that made room for Gatherer

        // EA refuses a trait that conflicts with one the Sim has, or when it has all the traits of its age: those in the way go out until undo.
        static void WwfGatherer(TraitManager m)
        {
            Trait other;
            while (m.IsConflictingTrait(TraitNames.GathererTrait, out other)) WwfTakeOut(m, other);
            foreach (Trait t in new List<Trait>(m.List))
            {
                if (!m.TraitsMaxed()) break;
                if (t.IsVisible && !t.IsReward) WwfTakeOut(m, t);
            }
            m.AddElement(TraitNames.GathererTrait);
        }

        static void WwfTakeOut(TraitManager m, Trait t)
        {
            sWwfTraitsOut.Add(t.Guid);
            m.RemoveElement(t.Guid);
            if (m.HasElement(t.Guid)) throw new McpException("gathererhunt_force: a trait could not be taken out");
        }

        static bool WwfGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null; }

        // The game can take a townsperson out of the world between two steps: another one follows then.
        static void WwfNewFollower()
        {
            sWwfB = WwfPick(sWwfA);
            if (sWwfB == null) throw new McpException("wolfpackend_force: the follower left the world, and there is no other adult NPC");
            sWwfTraitB = false; sWwfOccB = OccultTypes.None;
            sWwfB.InteractionQueue.CancelAllInteractions();
            WwfWolf(sWwfB); sWwfOccB = OccultTypes.Werewolf;
            sWwfTraitB = sWwfB.TraitManager.AddHiddenElement(TraitNames.LycanthropyWerewolf);
        }

        static void WwfWolf(Sim s)
        {
            if (!s.OccultManager.AddOccultType(OccultTypes.Werewolf, false, false, false)) throw new McpException("force: could not make " + s.FullName + " a werewolf for the test");
        }

        static object ForceWwf(Args a, int part)
        {
            RequireLive();
            string sw = kWwfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sWwfA != null; WwfUndo(); return r; }
            if (op == "idle") { r["idle"] = !sWwfUndoing; return r; }
            if (op == "setup")
            {
                if (sWwfUndoing) throw new McpException(sw + "_force: the last undo is still at work");
                WwfUndo();
                sWwfA = WwfPick(null);
                if (sWwfA != null && part <= 2) sWwfB = WwfPick(sWwfA);
                if (sWwfA == null || (part <= 2 && sWwfB == null)) { sWwfA = null; throw new McpException(sw + "_force: no adult NPC without an occult on a lot, or only one"); }
                sWwfA.InteractionQueue.CancelAllInteractions();
                if (sWwfB != null) sWwfB.InteractionQueue.CancelAllInteractions();
                if (part == 0)
                {
                    WwfWolf(sWwfA); sWwfOccA = OccultTypes.Werewolf; WwfWolf(sWwfB); sWwfOccB = OccultTypes.Werewolf;
                    // the hunt's Test wants the wolf form's hidden trait
                    sWwfTraitA = sWwfA.TraitManager.AddHiddenElement(TraitNames.LycanthropyWerewolf);
                    sWwfTraitB = sWwfB.TraitManager.AddHiddenElement(TraitNames.LycanthropyWerewolf);
                    sWwfA.Autonomy.IncrementAutonomyDisabled(); sWwfHeld = true;  // the leader only stands there: no exit reasons of its own
                }
                else if (part == 1) { WwfWolf(sWwfB); sWwfOccB = OccultTypes.Werewolf; sWwfB.BuffManager.RemoveElement(BuffNames.TopDog); }
                else if (part == 2)
                {
                    sWwfA.BuffManager.AddElement(BuffNames.OnceBittenTwiceShy, Origin.None);
                    sWwfB.BuffManager.AddElement(BuffNames.VampireBite, Origin.None);
                    if (!sWwfA.BuffManager.HasElement(BuffNames.OnceBittenTwiceShy) || !sWwfB.BuffManager.HasElement(BuffNames.VampireBite))
                    { WwfUndo(); throw new McpException("dyingbite_force: a bite buff was refused"); }
                }
                else if (part == 3)
                {
                    foreach (WeatherStone w in Sims3.Gameplay.Queries.GetObjects<WeatherStone>())
                        if (w != null && w.InWorld) { sWwfStone = w; break; }
                    if (sWwfStone == null)
                    {
                        // not in the buy catalogue: made from its shipped product key (OBJD "WeatherStone", Seasons)
                        IGameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B0AAuL, 0x319E4F1Du, 0x78000000u));
                        sWwfStone = g as WeatherStone;
                        if (sWwfStone == null) { sWwfA = null; throw new McpException("hunterstormtest_force: the Weather Stone's product made " + (g == null ? "nothing (Seasons not installed? " + Simulator.sCreateObjectError + ")" : g.GetType().Name)); }
                        sWwfStoneMade = true;
                        Lot home = Household.ActiveHousehold.LotHome;
                        Vector3 at = home.GetCenterPosition(), face = Vector3.UnitZ;
                        bool room = Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sWwfStone, ref at, ref face);
                        for (int i = 0; i < 4 && !room; i++) { at = home.Corners[i]; room = Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sWwfStone, ref at, ref face); }
                        if (!room) { sWwfStone.Destroy(); sWwfStone = null; sWwfStoneMade = false; sWwfA = null; throw new McpException("hunterstormtest_force: no free spot for the Weather Stone on the home lot"); }
                        sWwfStone.SetPosition(at); sWwfStone.SetForward(face); sWwfStone.AddToWorld();
                    }
                    if (sWwfStoneState == null) { sWwfA = null; throw new McpException("hunterstormtest_force: WeatherStone.mWeatherStoneState not found"); }
                    sWwfStoneOld = sWwfStone.CurrentWeatherStoneState;  // a stone just bought may still be rising
                    sWwfStoneState.SetValue(sWwfStone, WeatherStone.WeatherStoneState.ReadyForSummoning);
                    WwfWolf(sWwfA); sWwfOccA = OccultTypes.Werewolf;
                    sWwfA.SimDescription.Pregnancy = new Pregnancy(); sWwfPreg = true;  // never started: no alarms, no outfits
                }
                else if (part == 4)
                {
                    if (!sWwfA.HasTrait(TraitNames.GathererTrait)) { sWwfGatherer = true; WwfGatherer(sWwfA.TraitManager); }
                    if (!sWwfA.HasTrait(TraitNames.GathererTrait))
                    { int n = sWwfTraitsOut.Count; WwfUndo(); throw new McpException("gathererhunt_force: could not add Gatherer for the test, " + n + " traits taken out"); }
                }
                else
                {
                    if (sWwfA.SkillManager.GetElement(SkillNames.Lycanthropy) == null) { sWwfA.SkillManager.AddElement(SkillNames.Lycanthropy); sWwfSkill = true; }
                    Skill k = sWwfA.SkillManager.GetElement(SkillNames.Lycanthropy);
                    if (k == null) { WwfUndo(); throw new McpException("exwolfmotive_force: could not add the Lycanthropy skill for the test"); }
                    k.ForceSkillLevelUp(k.MaxSkillLevel);
                }
                r["sim"] = sWwfA.FullName; r["sim2"] = sWwfB != null ? sWwfB.FullName : null;
                return r;
            }
            if (sWwfA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sWwfBase = (int[])WwfCounters().Clone();
                sWwfDone = true;
                if (part == 0)
                {
                    FieldInfo ff = typeof(Terrain.WerewolfHuntTerrain).GetField("mFollowerInteractions", kWwfAll);
                    if (ff == null) throw new McpException("wolfpackend_force: WerewolfHuntTerrain.mFollowerInteractions not found");
                    sWwfLead = Terrain.WerewolfHuntTerrain.Singleton.CreateInstance(Terrain.Singleton, sWwfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Terrain.WerewolfHuntTerrain;
                    sWwfLead.Leader = sWwfA;  // as the leader's Run does
                    sWwfFollowers = (List<Terrain.WerewolfHuntTerrain>)ff.GetValue(sWwfLead);
                    WwfFollow(r);
                }
                else if (part == 1)
                {
                    SocialInteractionA sia = new SocialInteractionA();
                    sia.ActorWinsFight = true;
                    SocialCallback.AfterFight(sWwfA, sWwfB, "Fight!", null, sia);
                    bool top = sWwfB.BuffManager.HasElement(BuffNames.TopDog);
                    sWwfBroken = top; sWwfOk = !top;
                    sWwfDetail = "winner " + sWwfA.FullName + ", beaten werewolf " + sWwfB.FullName + " Top Dog " + top;
                }
                else if (part == 2)
                {
                    bool wolf = WwfDie(sWwfA, BuffNames.OnceBittenTwiceShy), vamp = WwfDie(sWwfB, BuffNames.VampireBite);
                    if (wolf) sWwfOccA = OccultTypes.Werewolf;
                    if (vamp) sWwfOccB = OccultTypes.Vampire;
                    sWwfBroken = wolf && vamp; sWwfOk = !wolf && !vamp;
                    sWwfDetail = "bitten Sims dying: werewolf " + wolf + ", vampire change queued " + vamp;
                }
                else if (part == 3)
                {
                    Type st = typeof(WeatherStone).GetNestedType("SummonWeather", BindingFlags.Public | BindingFlags.NonPublic);
                    Type dt = st != null ? st.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic) : null;
                    MethodInfo test = dt != null ? dt.GetMethod("Test", kWwfAll, null, new Type[] { typeof(Sim), typeof(WeatherStone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null) : null;
                    if (test == null) throw new McpException("hunterstormtest_force: SummonWeather.Definition.Test not found");
                    GreyedOutTooltipCallback tip = null;
                    bool pass = ((WwfStoneTestFn)Delegate.CreateDelegate(typeof(WwfStoneTestFn), st.GetField("Singleton", kWwfAll).GetValue(null), test))(sWwfA, sWwfStone, false, ref tip);  // bind-ok: EA's concrete Definition.Test (hooked by a fix: MethodInfo.Invoke throws TargetException)
                    sWwfBroken = pass; sWwfOk = !pass && tip != null;
                    sWwfDetail = "pregnant werewolf summon test passes " + pass + ", greyed-out text " + (tip != null);
                }
                else if (part == 4)
                {
                    MethodInfo ix = typeof(Terrain.WerewolfHuntTerrain).GetMethod("GetIndexFromWeights", kWwfAll);
                    if (ix == null) throw new McpException("gathererhunt_force: GetIndexFromWeights not found");
                    InteractionInstance h = Terrain.WerewolfHuntTerrain.Singleton.CreateInstance(Terrain.Singleton, sWwfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    int[] weights = { 100000, 0, 0 };
                    int band = ((WwfBandFn)Delegate.CreateDelegate(typeof(WwfBandFn), h, ix))(ref weights);  // bind-ok: EA's concrete GetIndexFromWeights (hooked by a fix: MethodInfo.Invoke throws TargetException)
                    sWwfBroken = band == 0; sWwfOk = band > 0;
                    sWwfDetail = "band of a find with every weight on band 0: " + band;
                }
                else
                {
                    bool slow = sWwfA.Motives.SimIsAWereWolf();
                    sWwfBroken = slow; sWwfOk = !slow;
                    sWwfDetail = "no werewolf, Lycanthropy maxed, werewolf motives " + slow;
                }
                return r;
            }
            if (sWwfBase == null || !sWwfDone) throw new McpException(sw + "_force: run op trigger first");
            if (op == "running")
            {
                if (part != 0) throw new McpException(sw + "_force: op running is for wolfpackend_force");
                if (WwfGone(sWwfA)) throw new McpException("wolfpackend_force: the leader left the world, run it again");
                if (WwfGone(sWwfB)) { WwfNewFollower(); WwfFollow(r); r["newFollower"] = sWwfB.FullName; }
                bool runs = sWwfB.InteractionQueue.IsRunning(sWwfFollow, false);
                if (!runs && !sWwfB.InteractionQueue.HasInteraction(sWwfFollow)) WwfFollow(r);  // dropped or over: once more
                r["running"] = runs;
                return r;
            }
            if (op == "end")
            {
                if (part != 0) throw new McpException(sw + "_force: op end is for wolfpackend_force");
                if (WwfGone(sWwfA) || WwfGone(sWwfB)) throw new McpException("wolfpackend_force: a Sim of the test left the world, run it again");
                r["followerRunning"] = sWwfB.InteractionQueue.IsRunning(sWwfFollow, false);
                sWwfA.ClearExitReasons();  // as the leader's next interaction does
                sWwfLead.Cleanup();  // the leader's hunt is over before it chose a lot
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|running|end|read|undo|idle");
            if (part == 0)
            {
                if (WwfGone(sWwfB)) throw new McpException("wolfpackend_force: the follower left the world, run it again");
                bool hunts = sWwfB.InteractionQueue.HasInteraction(sWwfFollow) || sWwfB.InteractionQueue.IsRunning(sWwfFollow, true);
                sWwfBroken = hunts; sWwfOk = !hunts;
                sWwfDetail = "leader's hunt over, follower " + sWwfB.FullName + " still hunts " + hunts;
            }
            int[] c = WwfCounters();
            int ws = kWwfFirst + part * 3;
            int would = c[ws] - sWwfBase[ws], fixd = c[ws + 1] - sWwfBase[ws + 1], err = c[ws + 2] - sWwfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sWwfBroken ? "BROKEN" : fixd > 0 && would == 0 && sWwfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sWwfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // queues the follower's hunt, linked to the leader's as the leader's Run does; throws with EA's reason when it is refused
        static void WwfFollow(Dictionary<string, object> r)
        {
            InteractionDefinition d = Terrain.WerewolfHuntTerrain.Singleton;
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            GameObjectHit hit = new GameObjectHit(GameObjectHitType.None);
            for (int i = 0; i < 20 && hit.mPoint == Vector3.Empty; i++)
            {
                Vector3 at;
                if (!RrSpot(sWwfB.LotCurrent, sWwfB, false, out at)) break;  // on the ground, where he can get to
                if (Array.IndexOf(Terrain.WerewolfHuntTerrain.kValidTerrainTypes, World.GetTerrainSurfaceType(at)) >= 0) hit.mPoint = at;
            }
            if (hit.mPoint == Vector3.Empty) throw new McpException("wolfpackend_force: no grass, earth or sand on the lot of " + sWwfB.FullName);
            InteractionObjectPair iop = new InteractionObjectPair(d, Terrain.Singleton);
            InteractionInstanceParameters ea = new InteractionInstanceParameters(iop, sWwfB, p, false, true), ip = new InteractionInstanceParameters(iop, sWwfB, p, false, true, hit);
            GreyedOutTooltipCallback tip = null;
            r["eaPush"] = d.Test(ref ea, ref tip).ToString();
            InteractionTestResult why = d.Test(ref ip, ref tip);
            sWwfFollow = d.CreateInstanceFromParameters(ref ip) as Terrain.WerewolfHuntTerrain;
            sWwfFollow.Leader = sWwfA;
            sWwfFollowers.Clear();
            sWwfFollowers.Add(sWwfFollow);
            sWwfA.ClearExitReasons();
            if (!InteractionDefinitionUtilities.IsPass(why) || !sWwfB.InteractionQueue.AddNext(sWwfFollow)) throw new McpException("wolfpackend_force: EA refuses the hunt of " + sWwfB.FullName + ": " + why);
        }

        // KillSim's order: the death style first, then the buff goes. True = EA turned the Sim (or queued the change).
        static bool WwfDie(Sim s, BuffNames bite)
        {
            SimDescription d = s.SimDescription;
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            try { s.BuffManager.RemoveElement(bite); }
            finally { d.SetDeathStyle(SimDescription.DeathType.None, false); }
            return d.IsWerewolf || d.IsVampire || s.InteractionQueue.HasInteractionOfType(OccultVampire.TurnIntoVampire.Singleton);
        }

        static void WwfRestore(Sim s, OccultTypes occ, bool trait)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            s.BuffManager.RemoveElement(BuffNames.TopDog);
            if (trait) s.TraitManager.RemoveElement(TraitNames.LycanthropyWerewolf);
            // a cancelled TurnIntoVampire turns the Sim in its Cleanup: take it back whatever the count said
            if (occ != OccultTypes.None && s.OccultManager.HasOccultType(occ)) s.OccultManager.RemoveOccultType(occ);
        }

        static void WwfUndo()
        {
            if (sWwfFollow != null && !WwfGone(sWwfB) && sWwfB.InteractionQueue.IsRunning(sWwfFollow, true) && sWwfFollow.RouteLot == null)
            {
                // the off arm's follower sits in EA's wait, which only a lot ends: give it one next to the Sim, then the leader's finish
                RadialRangeDestination here = new RadialRangeDestination();
                here.mCenterPoint = sWwfB.Position; here.mfMaxRadius = 3f;
                sWwfFollow.CurrentHuntLocation = here;
                sWwfFollow.RouteLot = sWwfB.LotCurrent;
                sWwfFollow.LeaderComplete = true;
            }
            if (sWwfStone != null && sWwfPreg && sWwfStoneState != null) sWwfStoneState.SetValue(sWwfStone, sWwfStoneOld);
            if (sWwfStoneMade && sWwfStone != null && !sWwfStone.HasBeenDestroyed) sWwfStone.Destroy();
            sWwfStoneMade = false;
            if (sWwfPreg && sWwfA != null) sWwfA.SimDescription.Pregnancy = null;
            if (sWwfA != null)
            {
                Sim a = sWwfA, b = sWwfB;
                OccultTypes oa = sWwfOccA, ob = sWwfOccB;
                TraitNames[] back = sWwfTraitsOut.ToArray();
                bool ta = sWwfTraitA, tb = sWwfTraitB, held = sWwfHeld, gatherer = sWwfGatherer, skill = sWwfSkill;
                sWwfUndoing = true;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try
                    {
                        WwfRestore(a, oa, ta);
                        WwfRestore(b, ob, tb);
                        if (a.HasBeenDestroyed) return;
                        if (held) a.Autonomy.DecrementAutonomyDisabled();
                        if (gatherer) a.TraitManager.RemoveElement(TraitNames.GathererTrait);
                        foreach (TraitNames t in back) a.TraitManager.AddElement(t);
                        if (skill) a.SkillManager.RemoveElement(SkillNames.Lycanthropy);
                        a.BuffManager.RemoveElement(BuffNames.OnceBittenTwiceShy);
                    }
                    finally { sWwfUndoing = false; }
                }));
            }
            sWwfTraitsOut.Clear();
            sWwfA = null; sWwfB = null; sWwfOccA = OccultTypes.None; sWwfOccB = OccultTypes.None; sWwfTraitA = false; sWwfTraitB = false;
            sWwfGatherer = false; sWwfSkill = false; sWwfPreg = false; sWwfHeld = false; sWwfDone = false; sWwfLead = null; sWwfFollow = null; sWwfFollowers = null; sWwfStone = null;
            sWwfDetail = null; sWwfBroken = false; sWwfOk = false; sWwfBase = null;
        }
    }
}
