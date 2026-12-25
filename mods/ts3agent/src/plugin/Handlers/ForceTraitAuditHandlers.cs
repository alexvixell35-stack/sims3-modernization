using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // <switch>_force for the twelve trait audit fixes (repros <switch>-force, docs/2021, ts3fixes TraitAudit.cs). One step per
    // switch, ops:
    //   {op: "setup"}   picks the Sim(s) and builds the bug state (undoes an earlier arm first); remembers the counters.
    //   {op: "trigger"} runs EA's own method on that state (the hook of the fix runs inside it); notes what came out.
    //   {op: "read"}    line "<switch> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + the counter deltas since
    //                   setup (would / fixed / errors of the fix, ts3fixes 21840-21879).
    //   {op: "undo"}    takes back what setup added (traits, alarms, objects).
    // NPC Sims (not selectable, in a household that is not the active one) unless the fix needs a pet.
    public static partial class Handlers
    {
        // EA's internal hooked TraitManager.MakeOpposite called like the game calls it, so the swapped hook runs
        delegate void TfVoidFn();
        static readonly string[] kTfSwitches = { "traitcommodityload", "traitneuroticstale", "traitmarkerinherit", "traitoppositeself", "traittempswap",
            "traitcasrebind", "traitcaskeep", "traithatesjump", "traitcluelesspet", "traitdelusional", "traitsocialeff", "traitfestivaltickets" };
        const int kTfBase = 21840, kTfLast = 21879;

        static void RegisterForceTraitAudit()
        {
            // one literal Register per op: reach-check.ts finds ops by the string literal
            Dispatcher.Register("traitcommodityload_force", delegate(Args a) { return ForceTraitAudit(a, 1); });
            Dispatcher.Register("traitneuroticstale_force", delegate(Args a) { return ForceTraitAudit(a, 2); });
            Dispatcher.Register("traitmarkerinherit_force", delegate(Args a) { return ForceTraitAudit(a, 3); });
            Dispatcher.Register("traitoppositeself_force", delegate(Args a) { return ForceTraitAudit(a, 4); });
            Dispatcher.Register("traittempswap_force", delegate(Args a) { return ForceTraitAudit(a, 5); });
            Dispatcher.Register("traitcasrebind_force", delegate(Args a) { return ForceTraitAudit(a, 6); });
            Dispatcher.Register("traitcaskeep_force", delegate(Args a) { return ForceTraitAudit(a, 7); });
            Dispatcher.Register("traithatesjump_force", delegate(Args a) { return ForceTraitAudit(a, 8); });
            Dispatcher.Register("traitcluelesspet_force", delegate(Args a) { return ForceTraitAudit(a, 9); });
            Dispatcher.Register("traitdelusional_force", delegate(Args a) { return ForceTraitAudit(a, 10); });
            Dispatcher.Register("traitsocialeff_force", delegate(Args a) { return ForceTraitAudit(a, 11); });
            Dispatcher.Register("traitfestivaltickets_force", delegate(Args a) { return ForceTraitAudit(a, 12); });
        }

        class TfState
        {
            public int[] Base;
            public bool Triggered;
            public int Broken = -1;  // 1 = the bug showed, 0 = the fixed outcome, -1 = neither
            public string Facts = "";
            public Sim Sim;
            public SimDescription Desc, Desc2;
            public ulong Trait;
            public bool Added;
            public AlarmHandle Handle = AlarmHandle.kInvalidHandle;
            public object Obj;
            public int Flag;
        }

        static readonly TfState[] sTf = new TfState[13];

        static int[] TfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTfLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without the trait audit counters)");
            return c;
        }

        static object TfFixesCall(string method, object arg)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                MethodInfo m = t.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new McpException("Ts3Fixes.Fixes." + method + " missing");
                return m.Invoke(null, new object[] { arg });
            }
            throw new McpException("ts3fixes not loaded");
        }

        static bool TfNpcDesc(SimDescription d)
        {
            Household h = d == null ? null : d.Household;
            if (h == null || h == Household.ActiveHousehold || d.TraitManager == null) return false;
            Sim s = d.CreatedSim;
            return s == null || (!s.IsSelectable && s != PlumbBob.SelectedActor);
        }

        static List<SimDescription> TfNpcDescs()
        {
            List<SimDescription> r = new List<SimDescription>();
            if (Household.sHouseholdList == null) return r;
            foreach (Household h in new List<Household>(Household.sHouseholdList))
                if (h != null && h != Household.ActiveHousehold)
                    foreach (SimDescription d in h.AllSimDescriptions) if (TfNpcDesc(d)) r.Add(d);
            return r;
        }

        static List<Sim> TfLiveNpcs()
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && TfNpcDesc(s.SimDescription) && s.SimDescription.CreatedSim == s) r.Add(s);
            return r;
        }

        static FieldInfo TfField(Type t, string name, bool isStatic)
        {
            FieldInfo f = t.GetField(name, (isStatic ? BindingFlags.Static : BindingFlags.Instance) | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException(t.Name + "." + name + " not found");
            return f;
        }

        static object ForceTraitAudit(Args a, int fix)
        {
            RequireLive();
            string sw = kTfSwitches[fix - 1], op = a.Str("op", "read");
            TfState st = sTf[fix];
            if (op == "setup")
            {
                if (st != null) TfUndo(fix, st);
                st = new TfState();
                TfSetup(fix, st);
                st.Base = (int[])TfCounters().Clone();
                sTf[fix] = st;
                Dictionary<string, object> r = Util.Obj();
                r["setup"] = st.Facts;
                return r;
            }
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                u["undone"] = st != null;
                if (st != null) TfUndo(fix, st);
                sTf[fix] = null;
                return u;
            }
            if (st == null || st.Base == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                TfTrigger(fix, st);
                st.Triggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = st.Facts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (!st.Triggered) throw new McpException(sw + "_force: run op trigger before read");
            int[] c = TfCounters();
            int ws = kTfBase + 3 * (fix - 1), would = c[ws] - st.Base[ws], fixd = c[ws + 1] - st.Base[ws + 1], err = c[ws + 2] - st.Base[ws + 2];
            bool on = ModOn(sw) == true && ModOn(sw + "hh") == true;
            string verdict = err > 0 ? "NOBUG" : st.Broken == 1 && would > 0 && fixd == 0 ? "BROKEN" : st.Broken == 0 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + st.Facts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + ws] = would; res["fixed_" + (ws + 1)] = fixd; res["errors_" + (ws + 2)] = err;
            return res;
        }

        // ---- setup ------------------------------------------------------------------------------------------------
        static void TfSetup(int fix, TfState st)
        {
            switch (fix)
            {
                case 1: TfSetupCommodity(st); break;
                case 2: TfSetupNeurotic(st); break;
                case 3: TfSetupMarker(st); break;
                case 4: TfSetupOpposite(st); break;
                case 5: TfSetupSwap(st); break;
                case 6: TfSetupRebind(st); break;
                case 7: TfSetupCasKeep(st); break;
                case 8: TfSetupJump(st); break;
                case 9: TfSetupClueless(st); break;
                case 10: TfSetupDelusional(st); break;
                case 11: TfSetupEff(st); break;
                case 12: TfSetupTickets(st); break;
            }
        }

        static int TfCommodityCount(TraitManager tm, bool expected)
        {
            int n = 0;
            if (expected)
            {
                foreach (Trait t in tm.List)
                {
                    Trait d = t == null ? null : TraitManager.GetTraitFromDictionary(t.Guid);
                    if (d == null) continue;
                    if (d.AutonomousDesiredCommodity != null) foreach (CommodityTypes c in d.AutonomousDesiredCommodity) if (c != CommodityTypes.Undefined) n++;
                    if (d.AutonomousAvoidedCommodity != null) foreach (CommodityTypes c in d.AutonomousAvoidedCommodity) if (c != CommodityTypes.Undefined) n++;
                }
                return n;
            }
            foreach (string f in new string[] { "mAutonomousCommodities", "mAvoidedCommodities" })
            {
                ICollection l = TfField(typeof(TraitManager), f, false).GetValue(tm) as ICollection;
                if (l != null) n += l.Count;
            }
            return n;
        }

        // 1: the state a load leaves ([Persistable(false)] lists come back empty, Fixup does not refill them).
        static void TfSetupCommodity(TfState st)
        {
            foreach (SimDescription d in TfNpcDescs())
            {
                if (TfCommodityCount(d.TraitManager, true) == 0) continue;
                foreach (string f in new string[] { "mAutonomousCommodities", "mAvoidedCommodities" })
                {
                    IList l = TfField(typeof(TraitManager), f, false).GetValue(d.TraitManager) as IList;
                    if (l != null) l.Clear();
                }
                st.Desc = d;
                st.Facts = d.FullName + ": traits name " + TfCommodityCount(d.TraitManager, true) + " commodities, lists emptied as after a load";
                return;
            }
            throw new McpException("traitcommodityload_force: no NPC whose traits name autonomous commodities");
        }

        // 2: a Neurotic check handle whose alarm is gone (AlarmManager.OnReset drops DeleteOnReset timers, the handle stays).
        static void TfSetupNeurotic(TfState st)
        {
            foreach (Sim s in TfLiveNpcs())
            {
                if (s.NeuroticCheckHandle != AlarmHandle.kInvalidHandle) continue;
                AlarmHandle h = s.AddAlarm(10f, TimeUnit.Hours, new AlarmTimerCallback(TfNoAlarm), "ts3agent traitneuroticstale_force", AlarmType.DeleteOnReset);
                AlarmManager.Global.RemoveAlarm(h);
                s.NeuroticCheckHandle = h;
                st.Sim = s;
                st.Handle = h;
                st.Facts = s.FullName + ": NeuroticCheckHandle set to an alarm that was removed (as after a reset)";
                return;
            }
            throw new McpException("traitneuroticstale_force: no live NPC with a free Neurotic check handle");
        }

        static readonly TraitNames[] kTfMarkers =
        {
            TraitNames.KrakenCooldownHiddenTrait, TraitNames.DreamPodHiddenTrait, TraitNames.TimeTravelerHiddenTrait,
            TraitNames.DescendantHiddenTrait, TraitNames.JuniorMascotHiddenTrait, TraitNames.DaycareProblemChildHiddenTrait,
            TraitNames.RobotModeOnHiddenTrait, TraitNames.BotHappyModeHiddenTrait, TraitNames.BotSadModeHiddenTrait,
            TraitNames.BotAngryModeHiddenTrait
        };

        // 3: a parent with a later-pack hidden marker; the newborn is made by EA's MakeDescendant (it runs AssignTraits).
        static void TfSetupMarker(TfState st)
        {
            SimDescription mom = null, dad = null;
            foreach (SimDescription d in TfNpcDescs())
            {
                if (!d.IsHuman || !d.YoungAdultOrAbove) continue;
                if (mom == null) mom = d;
                else if (d.Household != mom.Household) { dad = d; break; }
            }
            if (mom == null || dad == null) throw new McpException("traitmarkerinherit_force: needs two adult NPCs of two households");
            foreach (TraitNames m in kTfMarkers)
            {
                if (mom.TraitManager.HasElement(m)) { st.Trait = (ulong)m; break; }
                if (mom.TraitManager.AddElement(m, true)) { st.Trait = (ulong)m; st.Added = true; break; }
            }
            if (st.Trait == 0) throw new McpException("traitmarkerinherit_force: no marker trait could be given to " + mom.FullName + " (packs not installed)");
            st.Desc = mom; st.Desc2 = dad;
            st.Facts = "parents " + mom.FullName + " (marker " + (TraitNames)st.Trait + (st.Added ? ", added" : "") + ") and " + dad.FullName;
        }

        static int TfSelfPicks(TraitManager tm)
        {
            int n = 0;
            foreach (Trait t in tm.List)
            {
                if (t == null) continue;
                foreach (Trait c in tm.GetDictionaryConflictingTraits(t.Guid)) if (c != null && c.Guid == t.Guid) { n++; break; }
            }
            return n;
        }

        // 4: an NPC with no Sim object (no Actor: the copy's adds send no events) whose traits are in their own conflict lists.
        static void TfSetupOpposite(TfState st)
        {
            foreach (SimDescription d in TfNpcDescs())
            {
                if (d.CreatedSim != null || !d.IsHuman) continue;
                int self = TfSelfPicks(d.TraitManager);
                if (self == 0) continue;
                st.Desc = d;
                st.Facts = d.FullName + ": " + self + " of its traits are in EA's own conflict list of themselves";
                return;
            }
            throw new McpException("traitoppositeself_force: no uninstantiated NPC with a trait in its own conflict list");
        }

        // 5: a visible trait X of a live NPC and a conflicting trait Y it does not have; the reward adds Y for a while.
        static void TfSetupSwap(TfState st)
        {
            foreach (Sim s in TfLiveNpcs())
            {
                SimDescription d = s.SimDescription;
                if (!d.IsHuman || !d.TeenOrAbove || s.BuffManager == null || s.BuffManager.HasElement(BuffNames.TemporaryTraitSwap)) continue;
                foreach (Trait x in d.TraitManager.List)
                {
                    if (x == null || !x.IsVisible) continue;
                    foreach (Trait y in d.TraitManager.GetDictionaryConflictingTraits(x.Guid))
                    {
                        if (y == null || y.Guid == x.Guid || !y.IsVisible || d.TraitManager.HasElement(y.Guid)) continue;
                        st.Sim = s; st.Desc = d; st.Trait = (ulong)y.Guid; st.Flag = (int)0; st.Obj = x.Guid;
                        st.Facts = s.FullName + ": has " + x.Guid + ", temporary trait " + y.Guid;
                        return;
                    }
                }
            }
            throw new McpException("traittempswap_force: no live NPC with a visible trait that has a conflicting visible trait");
        }

        // 6: an accepted CAS edit: SimDescriptionCore.Set copies the CAS copy's trait manager with its binding.
        static void TfSetupRebind(TfState st)
        {
            foreach (SimDescription d in TfNpcDescs())
            {
                if (!d.IsHuman) continue;
                st.Desc = d;
                st.Facts = "copies of " + d.FullName;
                return;
            }
            throw new McpException("traitcasrebind_force: no human NPC");
        }

        static List<ulong> TfNotVisible(TraitManager tm)
        {
            List<ulong> r = new List<ulong>();
            foreach (Trait t in tm.List) if (t != null && !t.IsVisible) r.Add((ulong)t.Guid);
            return r;
        }

        // 7: CAS's copy of an existing NPC with a hidden trait; only the copy is changed.
        static void TfSetupCasKeep(TfState st)
        {
            SimDescription npc = null;
            foreach (SimDescription d in TfNpcDescs()) if (d.IsHuman && d.YoungAdultOrAbove) { npc = d; break; }
            if (npc == null) throw new McpException("traitcaskeep_force: no adult human NPC");
            SimDescription copy = new SimDescription(npc);
            if (TfNotVisible(copy.TraitManager).Count == 0)
                foreach (Trait t in TraitManager.GetDictionaryTraits)
                {
                    if (t == null || t.IsVisible || t.IsReward || t.Guid == TraitNames.UnicornHiddenTrait || t.Guid == TraitNames.VampireHiddenTrait) continue;
                    if (copy.TraitManager.AddElement(t.Guid, true)) break;
                }
            List<ulong> keep = TfNotVisible(copy.TraitManager);
            if (keep.Count == 0) throw new McpException("traitcaskeep_force: no hidden trait could be given to the CAS copy");
            st.Desc = npc; st.Desc2 = copy; st.Obj = keep;
            st.Facts = "CAS copy of " + npc.FullName + " with " + keep.Count + " hidden/reward trait(s)";
        }

        // 8: any NPC with a skill manager (a horse first); the trait path is run for HatesJumpingPet and taken back.
        static void TfSetupJump(TfState st)
        {
            SimDescription pick = null;
            foreach (SimDescription d in TfNpcDescs())
            {
                if (d.SkillManager == null) continue;
                if (d.IsHorse) { pick = d; break; }
                if (pick == null) pick = d;
            }
            if (pick == null) throw new McpException("traithatesjump_force: no NPC with a skill manager");
            st.Desc = pick;
            st.Facts = pick.FullName + (pick.IsHorse ? " (horse)" : " (no horse in the world)");
        }

        // 9: a live cat or dog without Clueless (pet_adopt makes one when the world has none).
        static void TfSetupClueless(TfState st)
        {
            Sim pick = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.TraitManager == null) continue;
                SimDescription d = s.SimDescription;
                if (!(d.IsCat || d.IsADogSpecies) || d.CreatedSim != s || s.TraitManager.HasElement(TraitNames.CluelessPet)) continue;
                if (pick == null || (!s.IsSelectable && pick.IsSelectable)) pick = s;
            }
            if (pick == null) throw new McpException("traitcluelesspet_force: no live cat or dog without Clueless (run pet_adopt first)");
            if (TfAlarmCalls(pick, "CluelessPetDelegate")) throw new McpException("traitcluelesspet_force: " + pick.FullName + " still has a Clueless idle alarm");
            st.Sim = pick;
            st.Facts = pick.FullName + (pick.IsSelectable ? " (household pet)" : " (NPC pet)");
        }

        // 10: a live NPC with visible traits; the Unstable buff (Delusional) swaps some for random ones while it lasts.
        static void TfSetupDelusional(TfState st)
        {
            foreach (Sim s in TfLiveNpcs())
            {
                SimDescription d = s.SimDescription;
                if (!d.IsHuman || !d.TeenOrAbove || s.BuffManager == null || s.BuffManager.HasElement(BuffNames.Delusional)) continue;
                int vis = 0;
                foreach (Trait t in d.TraitManager.List) if (t != null && t.IsVisible && t.Guid != TraitNames.Unstable) vis++;
                if (vis == 0) continue;
                st.Sim = s;
                st.Facts = s.FullName + ": " + vis + " visible trait(s)";
                return;
            }
            throw new McpException("traitdelusional_force: no live teen-or-older NPC with a visible trait");
        }

        static IList TfEffList(SocialComponent sc, bool increased)
        {
            return TfField(typeof(SocialComponent), increased ? "IncreasedEffectiveness" : "ReducedEffectiveness", false).GetValue(sc) as IList;
        }

        // 11: a live NPC whose trait lists a social effectiveness entry (the entry is put in place when it is missing).
        static void TfSetupEff(TfState st)
        {
            foreach (bool increased in new bool[] { true, false })
                foreach (Sim s in TfLiveNpcs())
                {
                    SocialComponent sc = s.SocialComponent;
                    if (sc == null) continue;
                    foreach (Trait t in s.TraitManager.List)
                    {
                        Trait d = t == null ? null : TraitManager.GetTraitFromDictionary(t.Guid);
                        List<SocialManager.SocialEffectiveness> l = d == null ? null : (increased ? d.IncreasedEffectiveness : d.ReducedEffectiveness);
                        if (l == null || l.Count == 0) continue;
                        IList have = TfEffList(sc, increased);
                        if (have == null) continue;
                        SocialManager.SocialEffectiveness e = l[0];
                        if (!have.Contains(e))
                        {
                            if (increased) sc.AddIncreasedEffectiveness(e); else sc.AddReducedEffectiveness(e);
                            st.Added = true;
                        }
                        st.Sim = s; st.Obj = e; st.Flag = increased ? 1 : 0;
                        st.Facts = s.FullName + ": trait " + t.Guid + " lists " + (increased ? "increased " : "reduced ") + e + (st.Added ? " (entry put in place)" : "");
                        return;
                    }
                }
            throw new McpException("traitsocialeff_force: no live NPC with a trait that lists a social effectiveness entry");
        }

        // 12: a live NPC with no ticket and the Festival Frequenter reward trait (added when missing), and a new ticket stack.
        static void TfSetupTickets(TfState st)
        {
            foreach (Sim s in TfLiveNpcs())
            {
                if (s.Inventory == null || !s.SimDescription.TeenOrAbove || s.Inventory.FindAll<IFestivalTicket>(false).Count > 0) continue;
                if (!s.TraitManager.HasElement(TraitNames.FestivalFrequenter))
                {
                    if (!s.TraitManager.AddElement(TraitNames.FestivalFrequenter)) continue;
                    st.Added = true;
                }
                IFestivalTicket t = GlobalFunctions.CreateObjectOutOfWorld("FestivalTicket", ProductVersion.EP8) as IFestivalTicket;
                if (t == null)
                {
                    if (st.Added) s.TraitManager.RemoveElement(TraitNames.FestivalFrequenter);
                    throw new McpException("traitfestivaltickets_force: FestivalTicket could not be made (Seasons not installed?)");
                }
                t.NumTickets = 3;
                st.Sim = s; st.Obj = t;
                st.Facts = s.FullName + ": Festival Frequenter" + (st.Added ? " (added)" : "") + ", new stack of 3 tickets";
                return;
            }
            throw new McpException("traitfestivaltickets_force: no live teen-or-older NPC without tickets that can take Festival Frequenter");
        }

        // ---- trigger: EA's own path ---------------------------------------------------------------------------------
        static void TfTrigger(int fix, TfState st)
        {
            switch (fix)
            {
                case 1:
                {
                    // nothing in EA refills the lists; the fix's pass (world load, 5 sim-minutes, switch change) runs now
                    string pass = TfFixesCall("TraitAuditCheck", "pass") as string;
                    int now = TfCommodityCount(st.Desc.TraitManager, false);
                    st.Broken = now == 0 ? 1 : 0;
                    st.Facts += "; after the pass (" + pass + ") the lists hold " + now;
                    break;
                }
                case 2:
                    TraitFunctions.CheckForNeuroticAnxiety(st.Sim, TraitFunctions.NeuroticTraitAnxietyType.Sink);
                    st.Broken = st.Sim.NeuroticCheckHandle == st.Handle ? 1 : 0;
                    st.Facts += "; after EA's CheckForNeuroticAnxiety the handle is " + (st.Broken == 1 ? "still the dead one (no Anxious alarm can start)" : "free or a live alarm");
                    break;
                case 3:
                {
                    SimDescription baby = Genetics.MakeDescendant(st.Desc2, st.Desc, CASAgeGenderFlags.Baby, CASAgeGenderFlags.Female, 0f, new Random(), false, false, false);
                    if (baby == null) throw new McpException("traitmarkerinherit_force: MakeDescendant made no baby");
                    bool has = baby.TraitManager != null && baby.TraitManager.HasElement((TraitNames)st.Trait);
                    st.Broken = has ? 1 : 0;
                    st.Facts += "; EA's newborn " + (has ? "inherited" : "has not") + " the marker";
                    try { baby.Dispose(); } catch (Exception) { }
                    break;
                }
                case 4:
                {
                    TraitManager copy = new TraitManager(st.Desc.TraitManager);
                    MethodInfo m = typeof(TraitManager).GetMethod("MakeOpposite", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    if (m == null) throw new McpException("TraitManager.MakeOpposite not found");
                    List<ulong> before = new List<ulong>();
                    foreach (Trait t in copy.List) if (t != null) before.Add((ulong)t.Guid);
                    // cloneopposite (docs/6900) hooks the same method, picks by its own rules and never asks this fix: off for the call
                    Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
                    bool had = false, was = false;
                    if (sw != null) { had = sw.TryGetValue("cloneopposite", out was); sw["cloneopposite"] = false; Util.SwitchesChanged(); }
                    try { ((TfVoidFn)Delegate.CreateDelegate(typeof(TfVoidFn), copy, m))(); }  // bind-ok: internal concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    finally { if (had) sw["cloneopposite"] = was; else if (sw != null) sw.Remove("cloneopposite"); Util.SwitchesChanged(); }
                    int same = 0;
                    foreach (Trait t in copy.List) if (t != null && before.Contains((ulong)t.Guid)) same++;
                    int[] c = TfCounters();
                    // the pick is random: the counters say whether the trait itself was in the list EA picked from
                    st.Broken = c[kTfBase + 9] > st.Base[kTfBase + 9] ? 1 : c[kTfBase + 10] > st.Base[kTfBase + 10] ? 0 : -1;
                    st.Facts += "; EA's MakeOpposite on a copy of its traits kept " + same + " of " + before.Count + " traits";
                    break;
                }
                case 5:
                {
                    BuffManager bm = st.Sim.BuffManager;
                    TraitNames x = (TraitNames)st.Obj, y = (TraitNames)st.Trait;
                    if (!bm.AddElement(BuffNames.TemporaryTraitSwap, Origin.None)) throw new McpException("traittempswap_force: TemporaryTraitSwap buff not added");
                    BuffTemporaryTrait.BuffInstanceTemporaryTrait bi = bm.GetElement(BuffNames.TemporaryTraitSwap) as BuffTemporaryTrait.BuffInstanceTemporaryTrait;
                    if (bi == null) { bm.RemoveElement(BuffNames.TemporaryTraitSwap); throw new McpException("traittempswap_force: no TemporaryTraitSwap instance"); }
                    bi.AddTemporaryTrait(y);  // RewardsManager's call
                    bool marked = bi.TraitsRemoved != null && bi.TraitsRemoved.Count > 0 && bi.TraitsRemoved[0] == TraitNames.Unknown;
                    bool hadY = st.Desc.TraitManager.HasElement(y), lostX = !st.Desc.TraitManager.HasElement(x);
                    bm.RemoveElement(BuffNames.TemporaryTraitSwap);  // OnRemoval
                    bool backX = st.Desc.TraitManager.HasElement(x), goneY = !st.Desc.TraitManager.HasElement(y);
                    st.Broken = !marked ? 1 : backX && goneY ? 0 : -1;
                    st.Facts += "; swap " + (hadY && lostX ? "done" : "incomplete") + " by " + (marked ? "SimDescription.RemoveTrait/AddTrait (marked)" : "EA's RemoveElement/AddElement (no trait effects)")
                        + ", after the buff " + x + (backX ? " back" : " lost") + ", " + y + (goneY ? " gone" : " kept");
                    break;
                }
                case 6:
                {
                    SimDescription edited = new SimDescription(st.Desc), cas = new SimDescription(st.Desc);  // the Sim and CAS's copy
                    edited.Set(cas);  // CASLogic.SaveSimToWorld's accept
                    object bound = TfField(typeof(TraitManager), "mSimDescription", false).GetValue(edited.TraitManager);
                    st.Broken = object.ReferenceEquals(bound, cas) ? 1 : object.ReferenceEquals(bound, edited) ? 0 : -1;
                    st.Facts += "; after EA's Set the trait manager is bound to " + (st.Broken == 1 ? "the CAS copy (no Actor)" : st.Broken == 0 ? "the edited Sim" : "another object");
                    break;
                }
                case 7:
                {
                    FieldInfo one = TfField(typeof(CASLogic), "sSingleton", true);
                    // EA never clears the singleton after the new-game CAS (Dispose runs only on shutdown), so a set field
                    // in live mode is a parked CASLogic, not an open CAS: it is put back after the call.
                    if (GameStates.IsCasState) throw new McpException("traitcaskeep_force: CAS is open (game state)");
                    object parked = one.GetValue(null);
                    object logic = FormatterServices.GetUninitializedObject(typeof(CASLogic));
                    TfField(typeof(CASLogic), "mSimDescEditExisting", false).SetValue(logic, st.Desc);
                    TfField(typeof(CASLogic), "mCurrentSimData", false).SetValue(logic, st.Desc2);
                    one.SetValue(null, logic);  // only for this synchronous call: CAS editing the NPC
                    try { st.Desc2.TraitManager.RemoveAllNonOccultTraitsForCAS(); }  // ExecuteSetTraits' clear
                    finally { one.SetValue(null, parked); }
                    st.Facts += parked != null ? "; a parked CASLogic was set aside and put back" : "";
                    List<ulong> keep = (List<ulong>)st.Obj, now = TfNotVisible(st.Desc2.TraitManager);
                    int kept = 0;
                    foreach (ulong g in keep) if (now.Contains(g)) kept++;
                    st.Broken = kept == 0 ? 1 : kept == keep.Count ? 0 : -1;
                    st.Facts += "; after EA's RemoveAllNonOccultTraitsForCAS " + kept + " of " + keep.Count + " kept";
                    break;
                }
                case 8:
                {
                    SimDescription d = st.Desc;
                    float m0 = d.SkillManager.GetSkillGainModifier(Sims3.Gameplay.Skills.SkillNames.Jumping);
                    d.TraitManager.AddTraitSkillGainModifiers(d, TraitNames.HatesJumpingPet);
                    float m1 = d.SkillManager.GetSkillGainModifier(Sims3.Gameplay.Skills.SkillNames.Jumping);
                    d.TraitManager.RemoveTraitSkillGainModifiers(d, TraitNames.HatesJumpingPet);
                    float m2 = d.SkillManager.GetSkillGainModifier(Sims3.Gameplay.Skills.SkillNames.Jumping);
                    st.Broken = m1 > m0 ? 1 : m1 < m0 ? 0 : -1;
                    st.Facts += "; Jumping gain modifier " + m0 + " -> " + m1 + " after EA's add (Hates Jumping), " + m2 + " after EA's removal";
                    break;
                }
                case 9:
                {
                    Trait t = TraitManager.GetTraitFromDictionary(TraitNames.CluelessPet);
                    if (t == null || !st.Sim.SimDescription.AddTrait(t)) throw new McpException("traitcluelesspet_force: " + st.Sim.FullName + " did not take Clueless");
                    st.Added = true;
                    bool running = TfAlarmCalls(st.Sim, "CluelessPetDelegate");
                    st.Broken = running ? 0 : 1;
                    st.Facts += "; after EA's SimDescription.AddTrait(Clueless) the idle alarm " + (running ? "runs" : "is missing");
                    break;
                }
                case 10:
                {
                    BuffManager bm = st.Sim.BuffManager;
                    int temp = 0;
                    for (int i = 0; i < 3 && temp == 0; i++)
                    {
                        if (!bm.AddElement(BuffNames.Delusional, Origin.None)) throw new McpException("traitdelusional_force: Delusional buff not added");
                        BuffDelusional.BuffInstanceDelusional bi = bm.GetElement(BuffNames.Delusional) as BuffDelusional.BuffInstanceDelusional;
                        if (bi != null)
                            foreach (Trait t in st.Sim.TraitManager.List)
                                if (t != null && t.IsVisible && t.Guid != TraitNames.Unstable && !bi.mStoredTraits.Contains((ulong)t.Guid)) temp++;
                        if (temp == 0) bm.RemoveElement(BuffNames.Delusional);  // AddRandomTrait picked a stored trait: not this case, again
                    }
                    if (temp == 0) throw new McpException("traitdelusional_force: the buff gave no new trait in 3 tries");
                    bm.RemoveElement(BuffNames.Delusional);  // OnRemoval
                    int[] c = TfCounters();
                    st.Broken = c[kTfBase + 27] > st.Base[kTfBase + 27] ? 1 : c[kTfBase + 28] > st.Base[kTfBase + 28] ? 0 : -1;
                    st.Facts += "; buff gave " + temp + " temporary trait(s); at its end they left by " + (st.Broken == 0 ? "SimDescription.RemoveTrait (with their effects)" : "EA's RemoveElement only (effects stay)");
                    break;
                }
                case 11:
                {
                    SocialComponent sc = st.Sim.SocialComponent;
                    SocialManager.SocialEffectiveness e = (SocialManager.SocialEffectiveness)st.Obj;
                    if (st.Flag == 1) sc.RemoveIncreasedEffectiveness(e); else sc.RemoveReducedEffectiveness(e);  // a party, reputation or buff removal
                    bool has = TfEffList(sc, st.Flag == 1).Contains(e);
                    st.Broken = has ? 0 : 1;
                    st.Facts += "; after EA's Remove the entry is " + (has ? "back (the trait still lists it)" : "gone although the trait still lists it");
                    break;
                }
                case 12:
                {
                    IFestivalTicket t = (IFestivalTicket)st.Obj;
                    Inventory inv = st.Sim.Inventory;
                    // TryToAdd destroys what a Sim nobody plays gets and still says yes; the no-purge twin runs the same add and the same event
                    if (!inv.TryToAddTemporary(t) || !inv.Contains(t)) throw new McpException("traitfestivaltickets_force: setup: ticket not added");
                    int n1 = t.NumTickets;
                    if (n1 <= 3) throw new McpException("traitfestivaltickets_force: setup: EA's step for the first add did not multiply the tickets");
                    // out without placing it in the world (TryToRemove's default adds it to the scene, and the 12-21b
                    // loads refused the move there); RemoveByForce when the stack or item is marked in use
                    bool outOk = inv.TryToRemove(t, false);
                    if (!outOk) { inv.RemoveByForce(t); outOk = !inv.Contains(t); }
                    if (!outOk) throw new McpException("traitfestivaltickets_force: ticket not taken out (in use)");
                    // back in: Inventory.AddInternal, the path that fires OnAddToInventoryEvent
                    if (!inv.TryToAddTemporary(t) || !inv.Contains(t))
                        throw new McpException("traitfestivaltickets_force: ticket taken out but not added back (CanAdd " + inv.CanAdd(t) + ")");
                    int n2 = t.NumTickets;
                    st.Broken = n2 > n1 ? 1 : n2 == n1 ? 0 : -1;
                    st.Facts += "; first add " + n1 + " tickets, after the same stack is added again " + n2;
                    break;
                }
            }
        }

        static void TfNoAlarm() { }

        // true = one of the Sim's alarms in the global manager calls the named method of the Sim (fields as TraitAudit.cs reads them)
        static bool TfAlarmCalls(Sim s, string method)
        {
            AlarmManager am = AlarmManager.Global;
            Type timer = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.Public | BindingFlags.NonPublic);
            if (am == null || timer == null) throw new McpException("AlarmManager.Timer not found");
            IDictionary index = TfField(typeof(AlarmManager), "mGameObjectIndex", false).GetValue(am) as IDictionary;
            IDictionary timers = TfField(typeof(AlarmManager), "mTimers", false).GetValue(am) as IDictionary;
            FieldInfo call = TfField(timer, "CallBack", false);
            if (index == null || timers == null || !index.Contains(s)) return false;
            IEnumerable handles = index[s] as IEnumerable;
            if (handles == null) return false;
            foreach (object h in handles)
            {
                IEnumerable list = timers.Contains(h) ? timers[h] as IEnumerable : null;
                if (list == null) continue;
                foreach (object t in list)
                {
                    Delegate d = t == null ? null : call.GetValue(t) as Delegate;
                    if (d != null && d.Method != null && d.Method.Name == method && object.ReferenceEquals(d.Target, s)) return true;
                }
            }
            return false;
        }

        // ---- undo ---------------------------------------------------------------------------------------------------
        static void TfUndo(int fix, TfState st)
        {
            try
            {
                switch (fix)
                {
                    case 1:
                        TfFixesCall("TraitAuditCheck", "pass");  // refills with the switches as they are now
                        break;
                    case 2:
                        if (st.Sim != null && !st.Sim.HasBeenDestroyed && st.Sim.NeuroticCheckHandle != AlarmHandle.kInvalidHandle)
                        {
                            if (st.Sim.NeuroticCheckHandle != st.Handle) AlarmManager.Global.RemoveAlarm(st.Sim.NeuroticCheckHandle);
                            st.Sim.NeuroticCheckHandle = AlarmHandle.kInvalidHandle;
                        }
                        break;
                    case 3:
                        if (st.Added && st.Desc != null && st.Desc.TraitManager != null) st.Desc.TraitManager.RemoveElement((TraitNames)st.Trait);
                        break;
                    case 9:
                        if (st.Added && st.Sim != null && st.Sim.SimDescription != null)
                        {
                            Trait own = st.Sim.TraitManager.GetElement((ulong)TraitNames.CluelessPet);
                            if (own != null) st.Sim.SimDescription.RemoveTrait(own);  // the idle chain ends at its next tick
                        }
                        break;
                    case 11:
                        if (st.Sim != null && st.Sim.SocialComponent != null && st.Obj != null)
                        {
                            SocialManager.SocialEffectiveness e = (SocialManager.SocialEffectiveness)st.Obj;
                            if (!TfEffList(st.Sim.SocialComponent, st.Flag == 1).Contains(e))
                            {
                                if (st.Flag == 1) st.Sim.SocialComponent.AddIncreasedEffectiveness(e); else st.Sim.SocialComponent.AddReducedEffectiveness(e);
                            }
                        }
                        break;
                    case 12:
                        IFestivalTicket t = st.Obj as IFestivalTicket;
                        if (t != null && !t.HasBeenDestroyed)
                        {
                            if (st.Sim != null && st.Sim.Inventory != null && st.Sim.Inventory.Contains(t)) st.Sim.Inventory.TryToRemove(t);
                            t.Destroy();
                        }
                        if (st.Added && st.Sim != null && st.Sim.TraitManager != null) st.Sim.TraitManager.RemoveElement(TraitNames.FestivalFrequenter);
                        break;
                }
            }
            catch (McpException) { throw; }
            catch (Exception e) { throw new McpException(kTfSwitches[fix - 1] + "_force undo: " + e.Message); }
        }
    }
}
