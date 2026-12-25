using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // npc_census (docs/12403): what the townies do all day. Reads only; nothing it finds is ever thrown, only counted.
    //   {op: "start", arm: "off", hours: 24, every: 2}   looks at every Sim nobody plays once per `every` sim-minutes, a few Sims a tick
    //   {op: "look"} and {op: "part", name}               camera and parts of a run: NpcCensusWhyHandlers.cs, with the reasons for idle time
    //   {op: "status"}                                    done, hours, errors and the totals so far
    //   {op: "stop"}
    //   {op: "check", list: "a,b"}                        which of these ts3fixes switches the loaded build has (missing = not in it)
    //   {op: "switches", list: "a,b", on: false}          turns them for this session; "restore" puts the earlier state back
    // Log, each sim hour and at the end: "ts3fixes: npc census (arm) hour N time: key=value ..." and "... acts: ...", then "total"
    // in place of "hour N". No Sim names anywhere.
    // An action or talk shorter than `every` can fall between two looks and is then missed, in both arms alike.
    public static partial class Handlers
    {
        static void RegisterNpcCensus() { Dispatcher.Register("npc_census", NpcCensus); }

        const int kCenPerTick = 8;
        static readonly string[] kCenPlaces = { "home", "other_home", "community", "street" };
        static readonly string[] kCenStates = { "asleep", "at_work", "reacting", "walking", "talking", "no_action", "using", "other" };
        static readonly string[] kCenTies = { "partner", "friend", "acquaintance", "enemy", "stranger" };
        const int kCenTalking = 4, kCenIdle = 5;

        // minutes and counts of one hour, or of the whole run
        sealed class CenSums
        {
            public float Watched, Seen, Staff, TalkMinutes, IdleMax;
            public readonly float[] Place = new float[4], State = new float[8];
            public readonly int[] Tie = new int[5];
            public int Starts, Autonomous, Fits, Against, Talks, TalksByPlayed, TalksEnded, Nothing;
        }

        sealed class CenSim
        {
            public int Round;            // the last round he was seen in
            public float At;             // sim-minutes since the start at that look
            public ulong Action;         // his action's id, 0 = none
            public float IdleRun;        // sim-minutes idle in a row
            public int FoundNothing;     // searches without a result since his last action
            public float HourWatched, HourIdle;
            public int HourStarts;
            public readonly Dictionary<string, bool> Kinds = new Dictionary<string, bool>();
        }

        sealed class CenTalk { public float First, Last; public int Round; public bool Old, Seen; }

        static int sCenGen, sCenRound, sCenNext, sCenHours, sCenHoursMax, sCenErrors, sCenPets;
        static float sCenEvery;
        static bool sCenRunning, sCenDone;
        static string sCenArm = "-", sCenFirstError;
        static DateAndTime sCenStart;
        static float sCenRoundAt;
        static CenSums sCenHour = new CenSums(), sCenAll = new CenSums();
        static readonly List<Sim> sCenList = new List<Sim>();
        static readonly Dictionary<ulong, CenSim> sCenSims = new Dictionary<ulong, CenSim>();
        static readonly Dictionary<Conversation, CenTalk> sCenTalks = new Dictionary<Conversation, CenTalk>();
        static readonly Dictionary<string, int> sCenActions = new Dictionary<string, int>();
        static readonly Dictionary<string, bool?> sCenSaved = new Dictionary<string, bool?>();

        static object NpcCensus(Args a)
        {
            string op = a.Str("op", "status");
            if (op == "check") return CenCheck(a.Str("list"));
            if (op == "switches") return CenSwitches(a.Str("list"), a.Bool("on", true));
            if (op == "restore") return CenRestore();
            if (op == "start") { RequireLive(); CenStart(a); }
            else if (op == "look") return CenLookNext();
            else if (op == "part")
            {
                if (!sCenRunning) throw new McpException("npc_census: part needs a running census");
                CenPartOpen(a.Str("name"), SimClock.ElapsedTime(TimeUnit.Minutes, sCenStart));
            }
            else if (op == "stop") { CenPartsWrite(); CenStop(); CenCameraFree(); }
            else if (op != "status") throw new McpException("npc_census: op start|look|part|status|stop|check|switches|restore");
            return CenStatus();
        }

        // ---- switches

        static List<string> CenNames(string list)
        {
            List<string> names = new List<string>();
            foreach (string part in list.Split(','))
            {
                string n = part.Trim();
                if (n.Length > 0) names.Add(n);
            }
            return names;
        }

        // ts3fixes answers "off" for a name it does not know, so look for the setting itself: Instantiator.k<Name>, any case.
        static object CenCheck(string list)
        {
            Type settings = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                settings = asm.GetType("Ts3Fixes.Instantiator", false);
                if (settings != null) break;
            }
            Dictionary<string, bool> have = new Dictionary<string, bool>();
            if (settings != null)
                foreach (FieldInfo f in settings.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.FieldType == typeof(bool) && f.Name.StartsWith("k")) have[f.Name.Substring(1).ToLower()] = true;
            List<object> missing = new List<object>();
            List<string> names = CenNames(list);
            foreach (string n in names) if (!have.ContainsKey(n.ToLower())) missing.Add(n);
            Dictionary<string, object> r = Util.Obj();
            r["ts3fixes"] = settings != null;
            r["asked"] = names.Count;
            r["found"] = names.Count - missing.Count;
            r["missing"] = missing;
            string text = "";
            foreach (object n in missing) text += " " + n;
            DiagLine("npc census switches: " + (names.Count - missing.Count) + " of " + names.Count + " are in this build" + (missing.Count > 0 ? ", missing:" + text : ""));
            return r;
        }

        static Dictionary<string, bool> CenTable()
        {
            AppDomain d = AppDomain.CurrentDomain;
            Dictionary<string, bool> t = d.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (t == null) { t = new Dictionary<string, bool>(); d.SetData("ts3fixes.switches", t); }
            return t;
        }

        static object CenSwitches(string list, bool on)
        {
            Dictionary<string, bool> t = CenTable();
            List<string> names = CenNames(list);
            foreach (string n in names)
            {
                bool old;
                if (!sCenSaved.ContainsKey(n)) sCenSaved[n] = t.TryGetValue(n, out old) ? old : (bool?)null;
                t[n] = on;
            }
            Util.SwitchesChanged();
            List<object> wrong = new List<object>();
            foreach (string n in names) if (ModOn(n) != on) wrong.Add(n);
            Dictionary<string, object> r = Util.Obj();
            r["on"] = on; r["set"] = names.Count; r["wrong"] = wrong;
            return r;
        }

        static object CenRestore()
        {
            Dictionary<string, bool> t = CenTable();
            foreach (KeyValuePair<string, bool?> e in sCenSaved)
                if (e.Value.HasValue) t[e.Key] = e.Value.Value; else t.Remove(e.Key);
            Dictionary<string, object> r = Util.Obj();
            r["restored"] = sCenSaved.Count;
            sCenSaved.Clear();
            Util.SwitchesChanged();
            return r;
        }

        // ---- the run

        static void CenStart(Args a)
        {
            CenStop();
            sCenHour = new CenSums(); sCenAll = new CenSums();
            sCenSims.Clear(); sCenActions.Clear();
            sCenRound = sCenNext = sCenHours = sCenErrors = sCenPets = 0;
            sCenFirstError = null;
            sCenDone = false;
            sCenHoursMax = Math.Max(1, (int)a.Long("hours", 24));
            sCenEvery = Math.Max(1, (int)a.Long("every", 2));
            sCenArm = a.Str("arm", "-");
            sCenStart = SimClock.CurrentTime();
            sCenRoundAt = -sCenEvery;
            sCenRunning = true;
            sCenParts.Clear(); sCenPart = null;
            CenPartOpen(a.Str("part", "all"), 0f);
            int gen = sCenGen;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                while (gen == sCenGen)
                {
                    try { CenTick(); } catch (Exception e) { CenError(e); }
                    Simulator.Sleep(1);
                }
            }));
        }

        static void CenStop()
        {
            sCenGen++;
            sCenRunning = false;
            sCenList.Clear(); sCenTalks.Clear(); sCenQueue.Clear();
        }

        // the type only: a message could hold a Sim's name
        static void CenError(Exception e)
        {
            sCenErrors++;
            if (sCenFirstError != null) return;
            sCenFirstError = e.GetType().Name;
            DiagLine("npc census error: " + sCenFirstError);
        }

        static void CenTick()
        {
            float now = SimClock.ElapsedTime(TimeUnit.Minutes, sCenStart);
            if (now >= (sCenHours + 1) * 60f)
            {
                CenHourEnd();
                if (sCenHours >= sCenHoursMax)
                {
                    CenPartsWrite();
                    CenLines("total", "", sCenAll, CenTotals());
                    sCenDone = true;
                    CenStop();
                    return;
                }
            }
            CenQueueTick(now);
            if (sCenNext >= sCenList.Count)
            {
                if (now - sCenRoundAt < sCenEvery) return;
                CenTalksGone();
                sCenRoundAt = now;
                sCenRound++;
                sCenNext = 0;
                sCenList.Clear();
                foreach (Sim s in LotManager.Actors) sCenList.Add(s);
                sCenPets = 0;
                CenHoldCamera(now);
            }
            for (int i = 0; i < kCenPerTick && sCenNext < sCenList.Count; i++)
            {
                Sim s = sCenList[sCenNext++];
                try { CenLook(s, now); } catch (Exception e) { CenError(e); }
            }
        }

        static bool CenStaff(Sim s)
        {
            return s.SimDescription.HasActiveRole || s.Service != null && Sims3.Gameplay.Services.ServiceSituation.FindServiceSituationInvolving(s) != null;
        }

        static bool CenSeen(Sim s)
        {
            if (s.WasHiddenForLowAutonomy || s.SimInRabbitHolePosture) return false;   // there, but invisible
            Vector3 p = s.Position;
            return World.IsObjectOnScreen(s) && ((p - CameraController.GetPosition()).Length() < 100f || (p - CameraController.GetTarget()).Length() < 100f);
        }

        static int CenPlace(Sim s)
        {
            Lot l = s.LotCurrent;
            if (l == null || l.IsWorldLot) return 3;
            if (l == s.LotHome) return 0;
            return l.IsCommunityLot ? 2 : 1;
        }

        static int CenState(Sim s, InteractionInstance now)
        {
            if (s.IsSleeping) return 0;
            Sims3.Gameplay.Careers.CareerManager jobs = s.CareerManager;
            if (s.IsAtWork || jobs != null && jobs.School != null && jobs.School.IsAtWork) return 1;
            if (now != null)
            {
                string type = now.GetType().Name;
                if (type.IndexOf("React") >= 0 && type.IndexOf("TalkReaction") < 0) return 2;
            }
            if (s.IsRouting || s.Parent is Vehicle) return 3;
            if (s.Conversation != null) return kCenTalking;
            if (now == null) return kCenIdle;
            GameObject target = now.Target as GameObject;
            return target != null && !(target is Sim) && !(target is Lot) && !(target is Terrain) ? 6 : 7;
        }

        static bool CenPlayed(Sim s) { return s.IsSelectable || s.Household != null && s.Household == Household.ActiveHousehold; }

        // a human, child or older, whom nobody plays
        static bool CenTownie(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.SimDescription != null && !CenPlayed(s) && s.SimDescription.IsHuman && !s.SimDescription.ToddlerOrBelow;
        }

        static void CenLook(Sim s, float now)
        {
            if (!CenTownie(s))
            {
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && !CenPlayed(s)) sCenPets++;
                return;
            }
            SimDescription sd = s.SimDescription;
            CenSim t;
            if (!sCenSims.TryGetValue(sd.SimDescriptionId, out t)) sCenSims[sd.SimDescriptionId] = t = new CenSim();
            bool known = t.Round > 0 && t.Round >= sCenRound - 1;    // also seen in the round before: he was in the world in between
            float dt = known ? Math.Min(now - t.At, 3f * sCenEvery) : 0f;
            t.Round = sCenRound; t.At = now;
            InteractionInstance act = s.CurrentInteraction;
            ulong id = act == null ? 0UL : act.Id;
            bool began = known && id != 0 && id != t.Action;
            t.Action = id;
            if (id != 0) t.FoundNothing = 0;
            bool seen = CenSeen(s);
            if (CenStaff(s))
            {
                if (sCenPart != null) { sCenPart.All.Staff += dt; if (seen) sCenPart.Seen.Staff += dt; }
                sCenHour.Staff += dt; sCenAll.Staff += dt;
                t.IdleRun = 0f;
                return;
            }
            int place = CenPlace(s), state = CenState(s, act);
            bool own = began && !(act is SocialInteractionB);       // SocialInteractionB is the other half of someone else's social: not his own start
            if (seen && own) CenGapAdd(t.IdleRun);
            t.IdleRun = state == kCenIdle ? t.IdleRun + dt : 0f;
            t.HourWatched += dt;
            if (state == kCenIdle) t.HourIdle += dt;
            CenAdd(sCenHour, dt, place, state, seen, t.IdleRun);
            CenAdd(sCenAll, dt, place, state, seen, t.IdleRun);
            if (sCenPart != null) CenAdd(sCenPart.All, dt, place, state, seen, t.IdleRun);
            if (sCenPart != null && seen) CenAdd(sCenPart.Seen, dt, place, state, true, t.IdleRun);
            if (sCenPart != null && seen) CenAt(sCenPart, s.LotCurrent).Minutes += dt;
            if (state == kCenIdle) CenIdleAdd(s, t, dt, seen, place);
            if (seen) CenSeenAdd(s, act, state, dt, own);
            if (own) CenBegan(s, t, act, seen);
            if (s.Conversation != null) CenTalkSeen(s.Conversation, now, seen);
        }

        // where a count goes: the hour, the run, the part, and the part's seen Sims
        static List<CenSums> CenSumsFor(bool seen)
        {
            List<CenSums> l = new List<CenSums>();
            l.Add(sCenHour); l.Add(sCenAll);
            if (sCenPart != null) { l.Add(sCenPart.All); if (seen) l.Add(sCenPart.Seen); }
            return l;
        }

        static void CenAdd(CenSums c, float dt, int place, int state, bool seen, float idleRun)
        {
            c.Watched += dt;
            c.Place[place] += dt;
            c.State[state] += dt;
            if (seen) c.Seen += dt;
            if (idleRun > c.IdleMax) c.IdleMax = idleRun;
        }

        static string CenKind(InteractionInstance act)
        {
            SocialInteractionA.Definition social = act.InteractionDefinition as SocialInteractionA.Definition;
            if (social != null) return "social " + social.ActionKey;
            string n = (act.InteractionDefinition != null ? act.InteractionDefinition.GetType() : act.GetType()).FullName;
            int cut = n.IndexOf('[');                               // type arguments
            if (cut > 0) n = n.Substring(0, cut);
            n = n.Substring(n.LastIndexOf('.') + 1);
            return n.EndsWith("+Definition") ? n.Substring(0, n.Length - 11) : n;
        }

        static void CenBegan(Sim s, CenSim t, InteractionInstance act, bool seen)
        {
            string kind = CenKind(act);
            t.HourStarts++;
            t.Kinds[kind] = true;
            int n;
            sCenActions.TryGetValue(kind, out n);
            sCenActions[kind] = n + 1;
            bool fits = false, against = false;
            if (act.Autonomous) CenTraits(s, act, out fits, out against);
            foreach (CenSums c in CenSumsFor(seen))
            {
                c.Starts++;
                if (act.Autonomous) c.Autonomous++;
                if (fits) c.Fits++;
                if (against) c.Against++;
            }
        }

        // One of his own traits speaks for the action (EA's tuning gives that trait a gain) or against it (a loss).
        static void CenTraits(Sim s, InteractionInstance act, out bool fits, out bool against)
        {
            fits = against = false;
            TraitManager traits = s.TraitManager;
            if (traits == null) return;
            SocialInteractionA.Definition social = act.InteractionDefinition as SocialInteractionA.Definition;
            if (social != null)
            {
                ActionData data = ActionData.Get(social.ActionKey);
                fits = data != null && (CenHasOne(traits, data.ActorTraitsEncourage) || CenHasOne(traits, data.ActorTraitsRequired));
                return;
            }
            InteractionObjectPair pair = act.InteractionObjectPair;
            InteractionTuning tuning = pair == null ? null : pair.Tuning;
            if (tuning == null || tuning.mTradeoff == null || tuning.mTradeoff.mOutputs == null) return;
            foreach (CommodityChange c in tuning.mTradeoff.mOutputs)
            {
                TraitNames trait = Trait.GetTraitFromCommodity(c.Commodity);
                if (trait == TraitNames.Unknown || !traits.HasElement(trait)) continue;
                if (c.ConstantChange >= 0f) fits = true; else against = true;
            }
        }

        static bool CenHasOne(TraitManager traits, List<TraitNames> names)
        {
            if (names != null) foreach (TraitNames n in names) if (traits.HasElement(n)) return true;
            return false;
        }

        // ---- talks

        static void CenTalkSeen(Conversation c, float now, bool seen)
        {
            if (c.NumMembers < 2) return;
            CenTalk t;
            if (sCenTalks.TryGetValue(c, out t)) { t.Last = now; t.Round = sCenRound; return; }
            sCenTalks[c] = t = new CenTalk();
            t.First = t.Last = now; t.Round = sCenRound; t.Seen = seen;
            t.Old = sCenRound <= 1;                                 // was going on before the first look
            if (t.Old) return;
            Sim a = null, b = null;
            foreach (Sim m in c.Members) { if (a == null) a = m; else { b = m; break; } }
            if (a == null || b == null || a.SimDescription == null || b.SimDescription == null) return;
            int tie = CenTie(a.SimDescription, b.SimDescription);
            if (seen && sCenPart != null && a.Household != null && a.Household == b.Household) sCenPart.SeenFamilyTalks++;
            if (seen && sCenPart != null) CenTalkPlace(sCenPart, a, b);
            foreach (CenSums s in CenSumsFor(seen))
            {
                s.Talks++;
                s.Tie[tie]++;
                if (a.IsSelectable) s.TalksByPlayed++;               // EA lists the Sim who began it first
            }
        }

        static int CenTie(SimDescription a, SimDescription b)
        {
            if (a.Partner == b) return 0;
            Relationship r = Relationship.Get(a, b, false);
            if (r == null) return 4;
            if (r.AreEnemies()) return 3;
            if (r.AreFriends()) return 1;
            return Relationship.AreStrangers(a, b) ? 4 : 2;
        }

        // at the start of a round: talks nobody was seen in during the round just finished are over
        static void CenTalksGone()
        {
            List<Conversation> gone = new List<Conversation>();
            foreach (KeyValuePair<Conversation, CenTalk> e in sCenTalks) if (e.Value.Round < sCenRound) gone.Add(e.Key);
            foreach (Conversation c in gone)
            {
                CenTalk t = sCenTalks[c];
                sCenTalks.Remove(c);
                if (t.Old) continue;
                foreach (CenSums s in CenSumsFor(t.Seen)) { s.TalksEnded++; s.TalkMinutes += t.Last - t.First; }
            }
        }

        // ---- lines and answers

        static void CenHourEnd()
        {
            foreach (CenSim t in sCenSims.Values)
            {
                if (t.HourWatched >= 50f && t.HourStarts == 0 && t.HourIdle >= 0.95f * t.HourWatched) { sCenHour.Nothing++; sCenAll.Nothing++; }
                t.HourWatched = t.HourIdle = 0f;
                t.HourStarts = 0;
            }
            sCenHours++;
            CenLines("hour " + sCenHours, "clock=" + (int)SimClock.HoursPassedOfDay + " ", sCenHour, "");
            sCenHour = new CenSums();
        }

        static string CenNum(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        static float CenPct(float v, float of) { return of > 0f ? 100f * v / of : 0f; }

        // the numbers of one line, in the order they are written; the same ones go into the status answer
        static List<KeyValuePair<string, float>> CenRow(CenSums c)
        {
            List<KeyValuePair<string, float>> r = new List<KeyValuePair<string, float>>();
            float hours = c.Watched / 60f;
            CenPut(r, "sim_hours", hours);
            CenPut(r, "staff_hours", c.Staff / 60f);
            CenPut(r, "seen_pct", CenPct(c.Seen, c.Watched));
            for (int i = 0; i < kCenPlaces.Length; i++) CenPut(r, kCenPlaces[i] + "_pct", CenPct(c.Place[i], c.Watched));
            for (int i = 0; i < kCenStates.Length; i++) CenPut(r, kCenStates[i] + "_pct", CenPct(c.State[i], c.Watched));
            CenPut(r, "starts", c.Starts);
            CenPut(r, "starts_per_sim_hour", hours > 0f ? c.Starts / hours : 0f);
            CenPut(r, "autonomous", c.Autonomous);
            CenPut(r, "trait_fits", c.Fits);
            CenPut(r, "trait_against", c.Against);
            CenPut(r, "talks", c.Talks);
            CenPut(r, "talks_by_played", c.TalksByPlayed);
            CenPut(r, "talk_minutes_avg", c.TalksEnded > 0 ? c.TalkMinutes / c.TalksEnded : 0f);
            for (int i = 0; i < kCenTies.Length; i++) CenPut(r, "talks_" + kCenTies[i], c.Tie[i]);
            CenPut(r, "no_action_max_min", c.IdleMax);
            CenPut(r, "nothing_all_hour", c.Nothing);
            return r;
        }

        static void CenPut(List<KeyValuePair<string, float>> r, string key, float v) { r.Add(new KeyValuePair<string, float>(key, v)); }

        // two lines, "time" and "acts": the log takes 479 characters a line
        static void CenLines(string what, string before, CenSums c, string after)
        {
            string time = "", acts = "";
            bool counts = false;
            foreach (KeyValuePair<string, float> e in CenRow(c))
            {
                counts |= e.Key == "starts";
                string part = " " + e.Key + "=" + CenNum(e.Value);
                if (counts) acts += part; else time += part;
            }
            string head = "npc census (" + sCenArm + ") " + what + " ";
            DiagLine(head + "time: " + before + time.Substring(1));
            DiagLine(head + "acts:" + acts + after);
        }

        static float CenKindsPerSim()
        {
            int kinds = 0, sims = 0;
            foreach (CenSim t in sCenSims.Values) if (t.Kinds.Count > 0) { sims++; kinds += t.Kinds.Count; }
            return sims > 0 ? (float)kinds / sims : 0f;
        }

        static string CenTotals()
        {
            return " sims=" + sCenSims.Count + " kinds=" + sCenActions.Count + " kinds_per_sim=" + CenNum(CenKindsPerSim()) + " errors=" + sCenErrors;
        }

        static object CenStatus()
        {
            Dictionary<string, object> r = Util.Obj();
            r["running"] = sCenRunning; r["done"] = sCenDone; r["arm"] = sCenArm;
            r["minutes"] = sCenRunning ? SimClock.ElapsedTime(TimeUnit.Minutes, sCenStart) : sCenHours * 60f;
            r["people_seen"] = CenSeenLeast(); r["on_lot"] = sCenLotPeople;
            r["hours"] = sCenHours; r["errors"] = sCenErrors; r["first_error"] = sCenFirstError;
            r["sims"] = sCenSims.Count; r["pets_and_small"] = sCenPets;
            r["kinds"] = sCenActions.Count; r["kinds_per_sim"] = CenNum(CenKindsPerSim());
            Dictionary<string, object> total = Util.Obj();
            foreach (KeyValuePair<string, float> e in CenRow(sCenAll)) total[e.Key] = CenNum(e.Value);
            r["total"] = total;
            List<KeyValuePair<string, int>> top = new List<KeyValuePair<string, int>>(sCenActions);
            top.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return x.Value != y.Value ? y.Value - x.Value : string.CompareOrdinal(x.Key, y.Key); });
            Dictionary<string, object> actions = Util.Obj();
            for (int i = 0; i < top.Count && i < 25; i++) actions[top[i].Key] = top[i].Value;
            r["top_actions"] = actions;
            return r;
        }
    }
}
