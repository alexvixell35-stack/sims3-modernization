using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12280 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceLabStars()
        {
            Dispatcher.Register("labcoatkeep_force", delegate (Args a) { return FlbRun(a, 0); });
            Dispatcher.Register("starlist_force", delegate (Args a) { return FlbRun(a, 1); });
            Dispatcher.Register("ghostlook_force", delegate (Args a) { return FlbRun(a, 2); });
            Dispatcher.Register("potionagain_force", delegate (Args a) { return FlbRun(a, 3); });
            Dispatcher.Register("yardhost_force", delegate (Args a) { return FlbRun(a, 4); });
        }

        static readonly string[] kFlbSwitch = { "labcoatkeep", "starlist", "ghostlook", "potionagain", "yardhost" };
        const int kFlbFirstSlot = 116033;
        const BindingFlags kFlbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate bool FlbDress(Sim actor, out SimOutfit outfit);

        static int[] sFlbBase;
        static int sFlbPart;
        static bool sFlbSet, sFlbBug;
        static string sFlbWhat, sFlbError;
        static Sim sFlbSim, sFlbGhost;
        static Vector3 sFlbGhostFrom;
        static ChemistryLab sFlbLab;
        static Telescope sFlbScope;
        static InteractionInstance sFlbOrder;
        static SimOutfit sFlbCoat;
        static LogicSkill sFlbSkill;
        static object sFlbKnown;
        static Telescope.TelescopeDiscovery sFlbStar;
        static List<Telescope.TelescopeDiscovery> sFlbList;
        static readonly List<object[]> sFlbTuned = new List<object[]>();  // field, old value
        static readonly List<Sim> sFlbAsleep = new List<Sim>();
        static Lot sFlbLot;
        static ulong sFlbId;    // for the save tests: the Sim of the lab coat and his career outfits without it (both outlive a load)
        static int sFlbHad;
        const string kFlbFind = "Test find", kFlbForeign = "Find of another save";

        static object FlbGet(object o, Type t, string f) { return t.GetField(f, kFlbAll).GetValue(o); }
        static void FlbPut(object o, Type t, string f, object v) { t.GetField(f, kFlbAll).SetValue(o, v); }
        static void FlbTune(string f, object v) { FieldInfo i = typeof(Telescope).GetField(f, kFlbAll); sFlbTuned.Add(new object[] { i, i.GetValue(null) }); i.SetValue(null, Convert.ChangeType(v, i.FieldType)); }
        static Exception FlbStop(string s) { return new McpException("setup: " + s); }

        static object FlbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFlbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FlbUndo(); sFlbSet = true; FlbSetup(part, a.Bool("foreign", false)); return r; }
            if (op == "afterload") { FlbForget(); sFlbSet = true; r["line"] = FlbAfterLoad(part); return r; }
            if (op == "undo") { r["undone"] = sFlbSet; FlbUndo(); return r; }
            if (!sFlbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int ws = kFlbFirstSlot + 3 * part;
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFlbBase = (int[])c.Clone();
                if (part == 3) FlbPotion();
                else if (part == 4) FlbYard();
                else
                {
                    sFlbPart = part;
                    sFlbSim.InteractionQueue.CancelAllInteractions();
                    if (!sFlbSim.InteractionQueue.Add(new FlbOwnOrder.Definition().CreateInstance(sFlbSim, sFlbSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw FlbStop("the Sim does not take the test's order");
                }
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo|afterload");
            if (sFlbError != null) throw new McpException(sw + "_force: " + sFlbError);
            if (sFlbBase == null || sFlbWhat == null) throw new McpException(sw + "_force: not finished yet, or no trigger before read");
            int would = c[ws] - sFlbBase[ws], fixd = c[ws + 1] - sFlbBase[ws + 1], err = c[ws + 2] - sFlbBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFlbBug ? "BROKEN" : fixd > 0 && would == 0 && !sFlbBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFlbWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool FlbTraits(Sim s)
        {
            return s.HasTrait(TraitNames.MeanSpirited) || s.HasTrait(TraitNames.Childish) || s.HasTrait(TraitNames.Loner) || s.HasTrait(TraitNames.Neurotic) || s.HasTrait(TraitNames.Coward);
        }

        static Sim FlbPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != not && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsEP11Bot
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.Posture == s.Standing && !FlbTraits(s) && s.CurrentOutfitCategory == OutfitCategories.Everyday) return s;
            throw FlbStop("no standing grown NPC in everyday clothes without the five traits");
        }

        static T FlbNew<T>(string name, ProductVersion v) where T : GameObject
        {
            T g = GlobalFunctions.CreateObjectOutOfWorld(name, v) as T;
            if (g == null) throw FlbStop("no object " + name);
            return g;
        }

        // The base game telescope by its resource key: the search by name finds none.
        static Telescope FlbScope()
        {
            Telescope g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x63A, 0x319E4F1D, 0)) as Telescope;
            if (g == null) throw FlbStop("the game made no telescope");
            return g;
        }

        // EA's change of clothes and its look through the telescope move the Sim, and the game allows that only in the Sim's own thread: an order of his runs the test.
        public class FlbOwnOrder : Interaction<Sim, Sim>
        {
            [Sims3.Gameplay.Autonomy.DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Sim, FlbOwnOrder>
            {
                protected override string GetInteractionName(Sim actor, Sim target, Sims3.Gameplay.Autonomy.InteractionObjectPair iop) { return "Lab stars test"; }
                protected override bool Test(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
            }

            protected override bool Run()
            {
                try { if (sFlbPart == 0) FlbCoat(); else FlbLook(sFlbPart == 2); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFlbError = e.GetType().Name + ": " + e.Message; }
                return true;
            }
        }

        static void FlbPlace(GameObject g, Sim near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(near.Position), out pos, out fwd)) throw FlbStop("no room beside the Sim");
            g.SetPosition(pos); g.SetForward(fwd); g.AddToWorld();
        }

        static void FlbSetup(int part, bool foreign)
        {
            if (part == 0 || part == 3)
            {
                sFlbSim = FlbPick(null);
                sFlbLab = FlbNew<ChemistryLab>("tableChemistry", ProductVersion.EP4);
                FlbPlace(sFlbLab, sFlbSim);
                if (part == 0) return;
                sFlbSkill = (LogicSkill)sFlbSim.SkillManager.AddElement(SkillNames.Logic);
                sFlbKnown = sFlbSkill.DiscoveredPotionTypes;
                sFlbSkill.DiscoveredPotionTypes = new List<LogicSkill.PotionType>(new LogicSkill.PotionType[] { LogicSkill.PotionType.StinkJuice });
                return;
            }
            if (part == 4)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (sFlbSim == null && s.InWorld && s.IsHuman && s.IsAtHome && s.IsOutside && s.LotCurrent != null && s.LotCurrent.Household == s.Household && VisitSituation_None(s)) sFlbSim = s;
                if (sFlbSim == null) sFlbSim = FlbBringOut();
                sFlbLot = sFlbSim.LotCurrent;
                foreach (Sim s in sFlbSim.Household.Sims)
                    if (s.IsAtHome && s.IsOutside && !s.IsSleeping) { FlbPut(s, typeof(Sim), "mIsSleeping", true); sFlbAsleep.Add(s); }
                return;
            }
            sFlbSim = FlbPick(null);
            sFlbScope = FlbScope();
            FlbPlace(sFlbScope, sFlbSim);
            sFlbList = Telescope.DiscoveredObjects;
            if (part == 2)
            {
                sFlbGhost = FlbPick(sFlbSim);
                sFlbGhostFrom = sFlbGhost.Position;
                sFlbGhost.SimDescription.IsGhost = true;
                FlbTune("kChanceOfSeeingGhostIfTheyExist", 101);
                FlbTune("kNightTimeStart", -1);
                return;
            }
            Sim finder = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (finder == null && s.InWorld && s.SimDescription.YoungAdultOrAbove) finder = s;
            if (finder == null) throw FlbStop("no grown Sim in the household");
            sFlbSkill = (LogicSkill)finder.SkillManager.AddElement(SkillNames.Logic);
            sFlbStar = new Telescope.TelescopeDiscovery(kFlbFind, finder.SimDescription, Telescope.TelescopeDiscoveryType.Comet);
            ((IList)FlbGet(sFlbSkill, typeof(LogicSkill), "mDiscoveredObjects")).Add(sFlbStar);
            Telescope.DiscoveredObjects = new List<Telescope.TelescopeDiscovery>();  // as after a load
            if (foreign) Telescope.DiscoveredObjects.Add(new Telescope.TelescopeDiscovery(kFlbForeign, finder.SimDescription, Telescope.TelescopeDiscoveryType.Comet));
            foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = m.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t == null ? null : t.GetField("sLbsListed", kFlbAll);
                if (f != null) f.SetValue(null, false);
            }
        }

        // The save tests: what the save holds, after a load in the same session. starlist goes on with trigger and read.
        static string FlbAfterLoad(int part)
        {
            if (part == 0)
            {
                SimDescription d = SimDescription.Find(sFlbId);
                if (d == null) throw FlbStop("the Sim of the lab coat is not in the save");
                int now = d.GetOutfitCount(OutfitCategories.Career);
                return "labcoatkeep afterload: career outfits as before the order " + (now == sFlbHad) + " (" + sFlbHad + ", now " + now + ")";
            }
            if (part != 1) throw FlbStop("no save test for this switch");
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                LogicSkill k = s.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
                if (k == null) continue;
                foreach (object o in (IList)FlbGet(k, typeof(LogicSkill), "mDiscoveredObjects"))
                {
                    Telescope.TelescopeDiscovery f = o as Telescope.TelescopeDiscovery;
                    if (f != null && f.Name == kFlbFind) { sFlbStar = f; sFlbSkill = k; }
                }
            }
            sFlbSim = FlbPick(null);
            sFlbScope = FlbScope();
            FlbPlace(sFlbScope, sFlbSim);
            return "starlist afterload: the find is saved with the Sim " + (sFlbStar != null);
        }

        static bool VisitSituation_None(Sim s) { return Sims3.Gameplay.Situations.VisitSituation.FindVisitSituationInvolvingGuest(s) == null; }

        static int FlbCoats(Sim s, ResourceKey key)
        {
            int n = 0;
            foreach (SimOutfit o in s.SimDescription.GetOutfits(OutfitCategories.Career)) if (o.Key == key) n++;
            return n;
        }

        // He changes into the coat with EA's own code, and the order ends as it does when it is broken off.
        static void FlbCoat()
        {
            Type brew = typeof(ChemistryLab).GetNestedType("MakePotionBase", kFlbAll), find = typeof(ChemistryLab).GetNestedType("DiscoverPotion", kFlbAll);
            int all = sFlbSim.SimDescription.GetOutfitCount(OutfitCategories.Career);
            sFlbId = sFlbSim.SimDescription.SimDescriptionId; sFlbHad = all;
            sFlbOrder = ((InteractionDefinition)FlbGet(null, find, "Singleton")).CreateInstance(sFlbLab, sFlbSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FlbDress dress = (FlbDress)Delegate.CreateDelegate(typeof(FlbDress), sFlbOrder, brew.GetMethod("SwitchToLabOutfit", kFlbAll));  // bind-ok: ChemistryLab.MakePotionBase.SwitchToLabOutfit is concrete
            SimOutfit coat;
            if (!dress(sFlbSim, out coat) || coat == null) throw FlbStop("the Sim did not put on a lab coat");
            sFlbCoat = coat;
            int with = sFlbSim.SimDescription.GetOutfitCount(OutfitCategories.Career);
            if (with != all + 1) throw FlbStop("career outfits before " + all + ", with the coat " + with);
            FlbPut(sFlbOrder, brew, "mOutfit", coat);
            FlbPut(sFlbOrder, brew, "mNeedToSwitchOutfitOnFinish", true);
            sFlbOrder.Cleanup();
            int after = sFlbSim.SimDescription.GetOutfitCount(OutfitCategories.Career);
            sFlbBug = after > all;
            if (!sFlbBug) sFlbCoat = null;
            sFlbWhat = "a lab coat stays in his career outfits after the order " + sFlbBug + " (career outfits " + all + ", then " + after + ")";
        }

        // One look with EA's own code: the sky at night with a ghost near, or the galaxy.
        static void FlbLook(bool ghost)
        {
            Type t = typeof(Telescope);
            StateMachineClient smc = StateMachineClient.Acquire(sFlbSim, "Telescope");
            smc.SetActor("x", sFlbSim);
            smc.SetActor("telescope", sFlbScope);
            string step = "the animation to the telescope", first = null;
            try
            {
                smc.EnterState("x", "Enter");
                smc.RequestState("x", "Loop Look");
                FlbPut(sFlbScope, t, "mCurrentSim", sFlbSim);
                FlbPut(sFlbScope, t, "mCurrentStateMachine", smc);
                step = "EA's look";
                DateAndTime from = SimClock.CurrentTime();
                if (ghost)
                {
                    // Set down beside the telescope only now: both are free to walk after the setup, and EA looks no farther than its search radius.
                    sFlbGhost.SetPosition(sFlbScope.Position + new Vector3(2f, 0f, 2f));
                    List<Sim> near = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>(sFlbScope.Position, Convert.ToSingle(FlbGet(null, t, "kSearchForSimsRadius"))));
                    near.Remove(sFlbSim);
                    near.RemoveAll(Telescope.IsSimNotAGhost);
                    if (near.Count == 0) throw new InvalidOperationException("no ghost within EA's search radius of the telescope");
                    sFlbScope.RunThoughtAlarmCallback();
                    float took = SimClock.ElapsedTime(TimeUnit.Minutes, from);
                    sFlbBug = sFlbSim.ThoughtBalloonManager.CurrentBalloon == null && took < 0.5f;
                    sFlbWhat = "a ghost in the telescope passes without a balloon " + sFlbBug + " (the look took " + Math.Round(took, 1) + " minutes)";
                }
                else
                {
                    sFlbScope.RunSearchGalaxyCallback();
                    bool foreign = false;
                    foreach (Telescope.TelescopeDiscovery f in Telescope.DiscoveredObjects) if (f.Name == kFlbForeign) foreign = true;
                    sFlbBug = foreign || !Telescope.DiscoveredObjects.Contains(sFlbStar);
                    sFlbWhat = "the star he named is unknown to the telescope " + !Telescope.DiscoveredObjects.Contains(sFlbStar) + ", a find of another save is known " + foreign + " (finds known " + Telescope.DiscoveredObjects.Count + ")";
                }
            }
            catch (ResetException) { smc.Dispose(); throw; }
            catch (Exception e) { first = "setup: " + step + " failed: " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace; }
            finally
            {
                FlbPut(sFlbScope, t, "mCurrentSim", null);
                FlbPut(sFlbScope, t, "mCurrentStateMachine", null);
            }
            // Not in the finally: there the game lets nothing wait after an exception, and its own error took the place of the first one.
            try { smc.RequestState("x", "Exit"); }
            catch (ResetException) { throw; }
            catch (Exception) { }
            finally { smc.Dispose(); }
            if (first != null) throw new McpException(first.Length > 600 ? first.Substring(0, 600) : first);
        }

        // The queue asks InteractionInstance.Test once more before it starts an order.
        static void FlbPotion()
        {
            Type t = typeof(ChemistryLab), make = t.GetNestedType("MakePotion", kFlbAll);
            FlbPut(sFlbLab, t, "mCurrentPotionType", LogicSkill.PotionType.StinkJuice);
            FlbPut(sFlbLab, t, "mPotionProgress", 0.5f);
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(make.GetNestedType("Definition", kFlbAll), new object[] { LogicSkill.PotionType.StinkJuice, true });
            sFlbOrder = d.CreateInstance(sFlbLab, sFlbSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!sFlbOrder.Test()) throw new McpException("control: the order to go on is refused with a half-done potion");
            FlbPut(sFlbLab, t, "mPotionProgress", 0f);  // the first order has finished it
            sFlbBug = sFlbOrder.Test();
            sFlbWhat = "the order to go on may still start after the potion is finished " + sFlbBug;
        }

        // Nobody of a household is outside at his home: one resident NPC (idle, no visit) is put on the lot's outside ground; undo puts him back.
        static Sim FlbBringOut()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.IsAtHome || s.IsOutside || s.Household == null || s.Household.IsSpecialHousehold || s.LotCurrent == null
                    || s.LotCurrent.IsWorldLot || s.Service != null || s.SimDescription.AssignedRole != null || !VisitSituation_None(s) || s.Posture != s.Standing) continue;
                Vector3 old = s.Position, at = s.LotCurrent.EntryPoint(), to = Vector3.UnitZ;
                s.InteractionQueue.CancelAllInteractions();
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to) || !World.IsPositionOutside(at)) continue;
                s.SetPosition(at);
                s.SetForward(to);
                if (!s.IsOutside || s.LotCurrent != s.LotHome) { s.SetPosition(old); continue; }
                sFlbMoved = s; sFlbMovedFrom = old;
                return s;
            }
            throw FlbStop("nobody is outside at home, and no idle resident NPC could be put outside");
        }

        static Sim sFlbMoved;
        static Vector3 sFlbMovedFrom;

        static void FlbYard()
        {
            // The Sims go on living between the setup and this step: whoever is outside in this very tick is marked as a sleeper.
            int outside = 0;
            bool any = false;
            foreach (Sim s in sFlbLot.Household.Sims) any |= s.IsAtHome && s.IsOutside;
            if (!any)  // he went in again: bring one out in this very tick
            {
                if (sFlbMoved != null && !sFlbMoved.HasBeenDestroyed) sFlbMoved.SetPosition(sFlbMovedFrom);
                sFlbMoved = null;
                sFlbSim = FlbBringOut();
                sFlbLot = sFlbSim.LotCurrent;
            }
            foreach (Sim s in sFlbLot.Household.Sims)
            {
                if (!s.IsAtHome || !s.IsOutside) continue;
                outside++;
                if (!s.IsSleeping) { FlbPut(s, typeof(Sim), "mIsSleeping", true); if (!sFlbAsleep.Contains(s)) sFlbAsleep.Add(s); }
            }
            if (outside == 0) throw FlbStop("nobody of the household is outside any more");
            if (!VisitSituation_None(sFlbSim)) throw FlbStop("the Sim is a guest somewhere: the fix leaves a visit alone");
            Sim host = sFlbLot.CheckForHostWhenVisiting(sFlbSim, sFlbLot, null, null);
            sFlbBug = host != null && host.IsSleeping;
            sFlbWhat = "the guest takes a sleeping Sim outside for his host " + sFlbBug + " (" + outside + " outside, all asleep)";
        }

        static void FlbUndo()
        {
            if (sFlbMoved != null && !sFlbMoved.HasBeenDestroyed) sFlbMoved.SetPosition(sFlbMovedFrom);
            sFlbMoved = null;
            foreach (Sim s in sFlbAsleep) if (!s.HasBeenDestroyed) FlbPut(s, typeof(Sim), "mIsSleeping", false);
            sFlbAsleep.Clear();
            foreach (object[] o in sFlbTuned) ((FieldInfo)o[0]).SetValue(null, o[1]);
            sFlbTuned.Clear();
            if (sFlbGhost != null && !sFlbGhost.HasBeenDestroyed) { sFlbGhost.SimDescription.IsGhost = false; sFlbGhost.SetPosition(sFlbGhostFrom); }
            if (sFlbStar != null) ((IList)FlbGet(sFlbSkill, typeof(LogicSkill), "mDiscoveredObjects")).Remove(sFlbStar);
            if (sFlbList != null) Telescope.DiscoveredObjects = sFlbList;
            if (sFlbKnown != null) sFlbSkill.DiscoveredPotionTypes = (List<LogicSkill.PotionType>)sFlbKnown;
            if (sFlbCoat != null && !sFlbSim.HasBeenDestroyed)
            {
                ArrayList all = sFlbSim.SimDescription.GetOutfits(OutfitCategories.Career);
                for (int i = all.Count - 1; i >= 0; i--)
                    if (((SimOutfit)all[i]).Key == sFlbCoat.Key) { sFlbSim.SimDescription.RemoveOutfit(OutfitCategories.Career, i, true); break; }
            }
            if (sFlbLab != null && !sFlbLab.HasBeenDestroyed) sFlbLab.Destroy();
            if (sFlbScope != null && !sFlbScope.HasBeenDestroyed) { sFlbScope.StopStargazing(); sFlbScope.Destroy(); }
            FlbForget();
        }

        static void FlbForget()
        {
            sFlbAsleep.Clear(); sFlbTuned.Clear();
            sFlbBase = null; sFlbSet = sFlbBug = false; sFlbWhat = sFlbError = null;
            sFlbSim = sFlbGhost = null; sFlbLab = null; sFlbScope = null; sFlbOrder = null; sFlbCoat = null; sFlbSkill = null; sFlbKnown = null; sFlbStar = null; sFlbList = null; sFlbLot = null;
        }
    }
}
