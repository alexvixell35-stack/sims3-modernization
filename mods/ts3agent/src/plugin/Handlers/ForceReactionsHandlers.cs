using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of the reaction fixes (docs/2029, ts3fixes Reactions.cs). Each step calls EA's hooked method itself on
    // NPC Sims (never the active household) and reads the fix's counters around that call. Ops of every step:
    //   {op: "setup"}   picks the Sims and builds the state (traits / buffs added with EA's managers, undone by "undo");
    //                   remembers the counters.
    //   {op: "trigger"} EA's method (synchronous; interviewanims: pushes EA's Interview, polled by "read" until asked >= 1).
    //   {op: "read"}    line "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //   {op: "undo"}    removes what setup added.
    // vampiredangeronenter_force: OccultVampire.VampireOnEnterCallback (Hunted added) then VampireOnExitCallback, broadcaster on
    //   an NPC "vampire" (the callbacks read only rb.BroadcastingObject as a Sim). BROKEN: Hunted added, no reaction at entry.
    // shycountfilter_force: an NPC with the Shy trait whose only non-friends within AmongFriendsDistance are babies, toddlers or
    //   Sims in another room; kFeelingShySimCount is set to EA's unfiltered count for the call (restored after) and EA's
    //   SimUpdate.CalculateSimEnvironmentBuffs runs. BROKEN: Feeling Shy added; FIXED: not added.
    // evilfirelaugh_force: an Evil NPC away from home who already has Fiendishly Delighted; FireSource.ShouldReactToFire.
    //   BROKEN: true (EA sends the Sim to the panic); FIXED: false.
    // heartbrokentravel_force: a HeartBroken buff instance (ex = another NPC) gets EA's BuffHeartBroken.OnAddition with
    //   travelReaddition true. BROKEN: broadcaster on the heartbroken Sim; FIXED: on the ex.
    // interviewanims_force: EA's Sim.Interview pushed between two NPCs; the first question (5-15 Sim minutes) runs LoopDel.
    //   The interviewer needs an occupation that can interview the target and another home lot (EA's social test
    //   SocialTest.TestInterview): an NPC that has one is used, else a jobless NPC joins Journalism and is promoted until
    //   Journalism.CanInterview (undo quits that job). Setup also runs EA's Interview test on the pair.
    //   BROKEN: a question asked with no AskQuestion animation (would); FIXED: animations played (fixed).
    // shycountfilter: setup and trigger both pick the NPC; the trigger picks again when the setup NPC's neighbours moved.
    public static partial class Handlers
    {
        static void RegisterForceReactions()
        {
            Dispatcher.Register("vampiredangeronenter_force", delegate (Args a) { return RxfRun("vampiredangeronenter", a); });
            Dispatcher.Register("shycountfilter_force", delegate (Args a) { return RxfRun("shycountfilter", a); });
            Dispatcher.Register("evilfirelaugh_force", delegate (Args a) { return RxfRun("evilfirelaugh", a); });
            Dispatcher.Register("heartbrokentravel_force", delegate (Args a) { return RxfRun("heartbrokentravel", a); });
            Dispatcher.Register("interviewanims_force", delegate (Args a) { return RxfRun("interviewanims", a); });
        }

        const int kRxfWould = 0, kRxfFixed = 1, kRxfErr = 2;
        static readonly Dictionary<string, int> sRxfBase = RxfBases();
        static Dictionary<string, int> RxfBases()
        {
            Dictionary<string, int> d = new Dictionary<string, int>();
            d["vampiredangeronenter"] = 22560; d["shycountfilter"] = 22563; d["evilfirelaugh"] = 22566; d["interviewanims"] = 22572;
            return d;
        }

        static string sRxfSw;
        static Sim sRxfA, sRxfB;
        static Sim sRxfJoined;  // interviewanims: the NPC the setup put in Journalism (quit on undo)
        static int[] sRxfStart, sRxfEnd;
        static string sRxfFacts;
        static bool sRxfOk;  // the EA outcome the verdict needs (BROKEN off / FIXED on)
        static readonly List<KeyValuePair<Sim, TraitNames>> sRxfTraits = new List<KeyValuePair<Sim, TraitNames>>();
        static readonly List<KeyValuePair<Sim, BuffNames>> sRxfBuffs = new List<KeyValuePair<Sim, BuffNames>>();

        static int[] RxfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22581) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package older than the reactions counters)");
            return c;
        }

        static bool RxfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.TeenOrAbove && s.BuffManager != null && s.TraitManager != null && s.InteractionQueue != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static List<Sim> RxfNpcs()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (RxfNpc(s)) l.Add(s);
            return l;
        }

        static bool RxfAddTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return true;
            if (s.TraitManager.TraitsMaxed() || !s.TraitManager.AddElement(t)) return false;
            sRxfTraits.Add(new KeyValuePair<Sim, TraitNames>(s, t));
            return true;
        }

        static void RxfAddBuff(Sim s, BuffNames b, Origin o)
        {
            if (s.BuffManager.HasElement(b)) return;
            s.BuffManager.AddElement(b, o);
            sRxfBuffs.Add(new KeyValuePair<Sim, BuffNames>(s, b));
        }

        static void RxfUndo()
        {
            foreach (KeyValuePair<Sim, BuffNames> kv in sRxfBuffs)
                if (kv.Key != null && !kv.Key.HasBeenDestroyed && kv.Key.BuffManager != null) kv.Key.BuffManager.RemoveElement(kv.Value);
            foreach (KeyValuePair<Sim, TraitNames> kv in sRxfTraits)
                if (kv.Key != null && !kv.Key.HasBeenDestroyed && kv.Key.TraitManager != null) kv.Key.TraitManager.RemoveElement(kv.Value);
            sRxfBuffs.Clear();
            sRxfTraits.Clear();
            if (sRxfSw == "interviewanims" && sRxfA != null && !sRxfA.HasBeenDestroyed && sRxfA.InteractionQueue != null) sRxfA.InteractionQueue.CancelAllInteractions();
            if (sRxfJoined != null)
            {
                SimDescription jd = sRxfJoined.SimDescription;
                try { if (jd != null && jd.Occupation != null && jd.Occupation.Guid == OccupationNames.Journalism) jd.Occupation.LeaveJob(Career.LeaveJobReason.kQuit); }
                catch (Exception) { }
                sRxfJoined = null;
            }
        }

        static void RxfNoop(Sim s, ReactionBroadcaster rb) { }

        // EA's private callbacks are called through bound delegates like the game calls them: MethodInfo.Invoke on a
        // body ts3fixes swapped throws TargetException. Exceptions from the call arrive unwrapped, as before.
        delegate void RxfVoidFn();
        delegate void RxfSimRbFn(Sim s, ReactionBroadcaster rb);

        static MethodInfo RxfMethod(Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) throw new McpException(t.Name + "." + name + " not found");
            return m;
        }

        static object RxfRun(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { RxfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (op == "setup")
            {
                RxfUndo();
                sRxfSw = sw; sRxfA = null; sRxfB = null; sRxfEnd = null; sRxfFacts = null; sRxfOk = false;
                string who = RxfSetup(sw);
                sRxfStart = (int[])RxfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["setup"] = who;
                return r;
            }
            if (sRxfSw != sw || sRxfA == null || sRxfStart == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sRxfStart = (int[])RxfCounters().Clone();  // deltas of this trigger only
                RxfTrigger(sw);
                if (sw != "interviewanims") sRxfEnd = (int[])RxfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sRxfFacts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int[] c = sRxfEnd;
            if (sw == "interviewanims")
            {
                c = (int[])RxfCounters().Clone();
                Sim.Interview iv = sRxfA.CurrentInteraction as Sim.Interview;
                sRxfFacts = sRxfA.FullName + " interviews " + sRxfB.FullName + " (Interview " + (iv != null ? "running" : "not running") + ")";
            }
            if (c == null) throw new McpException(sw + "_force: run op trigger before read");
            bool? on = ModOn(sw);
            Dictionary<string, object> res = Util.Obj();
            int would, fixd, err;
            if (sw == "heartbrokentravel")
            {
                would = c[22578] - sRxfStart[22578]; fixd = c[22579] - sRxfStart[22579]; err = c[22581] - sRxfStart[22581];
                res["would_22578"] = would; res["fixed_22579"] = fixd; res["fixed_none_22580"] = c[22580] - sRxfStart[22580]; res["errors_22581"] = err;
            }
            else
            {
                int b = sRxfBase[sw];
                would = c[b + kRxfWould] - sRxfStart[b + kRxfWould]; fixd = c[b + kRxfFixed] - sRxfStart[b + kRxfFixed]; err = c[b + kRxfErr] - sRxfStart[b + kRxfErr];
                res["would_" + (b + kRxfWould)] = would; res["fixed_" + (b + kRxfFixed)] = fixd; res["errors_" + (b + kRxfErr)] = err;
            }
            res["asked"] = sw == "interviewanims" ? would + fixd : 0;
            bool interview = sw == "interviewanims";
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && (interview || sRxfOk) ? "BROKEN" : fixd > 0 && would == 0 && (interview || sRxfOk) ? "FIXED" : "NOBUG";
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sRxfFacts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return res;
        }

        static string RxfSetup(string sw)
        {
            List<Sim> npcs = RxfNpcs();
            if (sw == "vampiredangeronenter")
            {
                foreach (Sim s in npcs)
                {
                    if (s.TraitManager.HasAnyElement(TraitNames.Brave, TraitNames.Daredevil, TraitNames.Evil) || s.BuffManager.HasElement(BuffNames.Blizzard)
                        || s.SimDescription.IsVampire || s.BuffManager.HasElement(BuffNames.Hunted)) continue;
                    foreach (Sim v in npcs)
                    {
                        if (v == s) continue;
                        Relationship rel = Relationship.Get(v, s, false);
                        if (rel != null && rel.AreFriendsOrRomantic()) continue;
                        sRxfA = s; sRxfB = v;
                        return s.FullName + " (not Brave/Daredevil/Evil, no Hunted), broadcaster on " + v.FullName + " (not a friend)";
                    }
                }
                throw new McpException("vampiredangeronenter_force: no NPC pair (non-Brave/Daredevil/Evil Sim without Hunted + a non-friend) in the world");
            }
            if (sw == "shycountfilter") return RxfShyPick(npcs);
            if (sw == "evilfirelaugh")
            {
                foreach (Sim s in npcs)
                {
                    if (s.IsAtHome || s.SimDescription.IsWitch || s.IsUnicorn || s.IsSleeping) continue;
                    if (!RxfAddTrait(s, TraitNames.Evil)) continue;
                    RxfAddBuff(s, BuffNames.FiendishlyDelighted, Origin.FromWatchingSimSuffer);
                    sRxfA = s;
                    return s.FullName + " (Evil, away from home, Fiendishly Delighted)";
                }
                throw new McpException("evilfirelaugh_force: no awake non-witch NPC away from home who could take the Evil trait");
            }
            if (sw == "heartbrokentravel")
            {
                if (npcs.Count < 2) throw new McpException("heartbrokentravel_force: fewer than two NPC Sims in the world");
                sRxfA = npcs[0]; sRxfB = npcs[1];
                return sRxfA.FullName + " heartbroken over " + sRxfB.FullName;
            }
            return RxfInterviewPick(npcs);
        }

        // interviewanims: EA's Interview passes its test only when the interviewer's occupation can interview the target and
        // the two have different home lots (SocialTest.TestInterview, the Interview ActionData's ProcTest). Prefer a pair
        // on the same lot so the social does not route far.
        static string RxfInterviewPick(List<Sim> npcs)
        {
            List<Sim> adults = new List<Sim>();
            foreach (Sim s in npcs) if (s.SimDescription.YoungAdultOrAbove && !s.IsSleeping && s.CareerManager != null) adults.Add(s);
            if (adults.Count < 2) throw new McpException("interviewanims_force: fewer than two awake adult NPCs in the world");
            Sim ia = null, ib = null;
            for (int pass = 0; pass < 2 && ib == null; pass++)
                foreach (Sim a in adults)
                {
                    if (a.Occupation == null) continue;
                    ib = RxfInterviewee(a, adults, pass == 0);
                    if (ib != null) { ia = a; break; }
                }
            string joined = "";
            if (ia == null)
            {
                foreach (Sim a in adults)
                {
                    if (a.Occupation != null) continue;
                    CareerLocation loc = Career.FindClosestCareerLocation(a, OccupationNames.Journalism);
                    if (loc == null) throw new McpException("interviewanims_force: no Journalism workplace in this world (the interviewer needs a job that can interview)");
                    AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                    p.CharacterImportRequest = false;
                    if (!a.AcquireOccupation(p) || a.Occupation == null) continue;
                    sRxfJoined = a;
                    for (int i = 0; i < 10 && a.Occupation != null && !a.Occupation.CanInterview(); i++) a.Occupation.PromoteSim();
                    if (a.Occupation == null || !a.Occupation.CanInterview()) throw new McpException("interviewanims_force: " + a.FullName + " joined Journalism but no level could interview");
                    ib = RxfInterviewee(a, adults, true) ?? RxfInterviewee(a, adults, false);
                    if (ib == null) throw new McpException("interviewanims_force: " + a.FullName + " (Journalism) has nobody with another home lot to interview");
                    ia = a;
                    joined = " (joined Journalism level " + a.Occupation.CareerLevel + " for the repro)";
                    break;
                }
            }
            if (ia == null) throw new McpException("interviewanims_force: no NPC with a job that can interview, and no jobless adult NPC to put in Journalism");
            InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(Sim.Interview.Singleton, ib), ia,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult tr = Sim.Interview.Singleton.Test(ref ip, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(tr)) throw new McpException("interviewanims_force: EA's Interview test refuses " + ia.FullName + " -> " + ib.FullName + ": " + tr);
            sRxfA = ia; sRxfB = ib;
            return ia.FullName + " (" + ia.Occupation.Guid + ")" + joined + " will interview " + ib.FullName + (ia.LotCurrent == ib.LotCurrent ? " (same lot)" : "");
        }

        static Sim RxfInterviewee(Sim a, List<Sim> adults, bool sameLot)
        {
            foreach (Sim b in adults)
            {
                if (b == a || b.LotHome == a.LotHome || (sameLot && b.LotCurrent != a.LotCurrent)) continue;
                if (b.SimDescription.IsGhost && !b.SimDescription.IsPlayableGhost) continue;
                if (a.Occupation.CanInterview(b.SimDescription)) return b;
            }
            return null;
        }

        // an NPC whose non-friends nearby include a baby, toddler or a Sim in another room; gets the Shy trait (undo removes it)
        static string RxfShyPick(List<Sim> npcs)
        {
            foreach (Sim s in npcs)
            {
                int others, kept;
                if (!RxfShyCounts(s, out others, out kept) || others <= kept) continue;
                bool had = s.TraitManager.HasElement(TraitNames.Shy);
                if (!RxfAddTrait(s, TraitNames.Shy)) continue;
                sRxfA = s;
                return s.FullName + " (Shy" + (had ? "" : " added") + "): non-friends near " + others + ", of them child+, human, same room " + kept;
            }
            throw new McpException("shycountfilter_force: no NPC who could be Shy has a baby, toddler or a Sim in another room among the non-friends within AmongFriendsDistance (and fewer such same-room ones)");
        }

        // the fix's own count of EA's Feeling Shy loop: non-friends (EA) and of them child or older, human, same room (the fix)
        static bool RxfShyCounts(Sim me, out int others, out int kept)
        {
            others = 0; kept = 0;
            int friends = 0, room = me.RoomId;
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>(me.Position, BuffAmongFriends.AmongFriendsDistance))
            {
                if (o == null || o == me || o.IsPet) continue;
                Relationship r = Relationship.Get(me, o, false);
                if (r != null && r.AreFriendsOrRomantic()) { if (BuffAmongFriends.AmongFriendsSimCount <= ++friends) return false; continue; }
                others++;
                if (o.SimDescription != null && o.SimDescription.ChildOrAbove && o.IsHuman && o.RoomId == room) kept++;
            }
            return true;
        }

        static void RxfTrigger(string sw)
        {
            Sim s = sRxfA;
            if (sw == "vampiredangeronenter")
            {
                ReactionBroadcaster rb = new ReactionBroadcaster(sRxfB, new ReactionBroadcasterParams(), RxfNoop);
                try
                {
                    OccultVampire ov = new OccultVampire();
                    ((RxfSimRbFn)Delegate.CreateDelegate(typeof(RxfSimRbFn), ov, RxfMethod(typeof(OccultVampire), "VampireOnEnterCallback")))(s, rb);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    bool hunted = s.BuffManager.HasElement(BuffNames.Hunted);
                    ((RxfSimRbFn)Delegate.CreateDelegate(typeof(RxfSimRbFn), ov, RxfMethod(typeof(OccultVampire), "VampireOnExitCallback")))(s, rb);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    sRxfOk = hunted;
                    sRxfFacts = s.FullName + ": enter callback " + (hunted ? "added Hunted" : "did not add Hunted") + ", exit callback ran (Hunted " + (s.BuffManager.HasElement(BuffNames.Hunted) ? "kept" : "removed") + ")";
                }
                finally { rb.Dispose(); }
                return;
            }
            if (sw == "shycountfilter")
            {
                int others, kept;
                string repick = "";
                if (!RxfShyCounts(s, out others, out kept) || others <= kept)
                {
                    // Sims walk between setup and trigger (12-21 loads: the on arm refused twice); pick again now, in the
                    // same tick as EA's call. Shy added to the first NPC stays listed for undo.
                    repick = " (setup NPC's neighbours moved; picked again: " + RxfShyPick(RxfNpcs()) + ")";
                    s = sRxfA;
                    if (!RxfShyCounts(s, out others, out kept) || others <= kept) throw new McpException("shycountfilter_force: picked " + s.FullName + " but the counts changed in the same tick");
                }
                FieldInfo f = typeof(BuffFeelingShy).GetField("kFeelingShySimCount", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (f == null) throw new McpException("BuffFeelingShy.kFeelingShySimCount not found");
                object old = f.GetValue(null);
                s.BuffManager.RemoveElement(BuffNames.FeelingShy);
                f.SetValue(null, others);  // EA's unfiltered count reaches it, the fix's filtered count does not
                try { ((RxfVoidFn)Delegate.CreateDelegate(typeof(RxfVoidFn), new SimUpdate(s), RxfMethod(typeof(SimUpdate), "CalculateSimEnvironmentBuffs")))(); }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                finally { f.SetValue(null, old); }
                bool shy = s.BuffManager.HasElement(BuffNames.FeelingShy);
                if (shy) sRxfBuffs.Add(new KeyValuePair<Sim, BuffNames>(s, BuffNames.FeelingShy));
                bool off = ModOn(sw) != true;
                sRxfOk = off ? shy : !shy;
                sRxfFacts = s.FullName + repick + ": non-friends near " + others + " (child+, human, same room " + kept + "), kFeelingShySimCount set to " + others
                    + " for the call; Feeling Shy " + (shy ? "added" : "not added");
                return;
            }
            if (sw == "evilfirelaugh")
            {
                ReactionBroadcaster rb = new ReactionBroadcaster(s, new ReactionBroadcasterParams(), RxfNoop);
                bool react;
                try { react = FireSource.ShouldReactToFire(s, rb); }
                finally { rb.Dispose(); }
                bool off = ModOn(sw) != true;
                sRxfOk = off ? react : !react;
                sRxfFacts = s.FullName + " (Evil, away from home, Fiendishly Delighted): ShouldReactToFire = " + react;
                return;
            }
            if (sw == "heartbrokentravel")
            {
                BuffInstance tmpl;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.HeartBroken, out tmpl) || tmpl == null) throw new McpException("HeartBroken buff not in BuffManager.BuffDictionary");
                BuffHeartBroken.BuffInstanceHeartBroken bi = tmpl.Clone() as BuffHeartBroken.BuffInstanceHeartBroken;
                if (bi == null || bi.mBuff == null) throw new McpException("HeartBroken buff instance is not a BuffInstanceHeartBroken");
                bi.MissedSim = sRxfB.SimDescription;
                bi.AddBroadcaster = true;
                bi.mBuff.OnAddition(s.BuffManager, bi, true);
                ReactionBroadcaster rb = bi.HeartBrokenBroadcaster;
                object on = rb == null ? null : rb.BroadcastingObject;
                string where = rb == null ? "none made" : on == s ? "on the heartbroken Sim" : on == sRxfB ? "on the ex" : "on another object";
                if (rb != null) rb.Dispose();
                bi.HeartBrokenBroadcaster = null;
                bool off = ModOn(sw) != true;
                sRxfOk = off ? on == s : on == sRxfB;
                sRxfFacts = s.FullName + " (ex " + sRxfB.FullName + "): OnAddition(travelReaddition true) broadcaster " + where;
                return;
            }
            // interviewanims
            s.InteractionQueue.CancelAllInteractions();
            sRxfB.InteractionQueue.CancelAllInteractions();
            InteractionInstance ii = Sim.Interview.Singleton.CreateInstance(sRxfB, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ii == null || !s.InteractionQueue.Add(ii)) throw new McpException("interviewanims_force: EA's Interview could not be queued on " + s.FullName);
            sRxfOk = true;
            sRxfFacts = s.FullName + " interviews " + sRxfB.FullName + " (queued)";
        }
    }
}
