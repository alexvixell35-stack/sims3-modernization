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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.OnlineGiftingSystem;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12329, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSmallFinds2()
        {
            Dispatcher.Register("climbskill_force", SfifClimbSkill);
            Dispatcher.Register("cheatfriends_force", SfifCheatFriends);
            Dispatcher.Register("cheathappybot_force", SfifCheatHappyBot);
            Dispatcher.Register("exactprice2_force", SfifExactPrice);
            Dispatcher.Register("picnictable_force", SfifPicnicTable);
        }

        const BindingFlags kSfifAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SfifCond();
        delegate bool SfifWant(Sim s);
        public delegate void SfifBack();
        delegate void SfifSimCall(Sim s);

        static IEnumerator<string> sSfifRun;
        static string sSfifSwitch, sSfifState, sSfifError, sSfifWhat;
        static bool sSfifDone, sSfifBug, sSfifGood;
        static int[] sSfifBase;
        static int sSfifWould, sSfifFixed;
        static readonly List<SfifBack> sSfifBack = new List<SfifBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSfifPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SfifClimbSkill(Args a)
        {
            RequireLive();
            return SfifOp(a, "climbskill");
        }

        static object SfifCheatFriends(Args a)
        {
            RequireLive();
            return SfifOp(a, "cheatfriends");
        }

        static object SfifCheatHappyBot(Args a)
        {
            RequireLive();
            return SfifOp(a, "cheathappybot");
        }

        static object SfifExactPrice(Args a)
        {
            RequireLive();
            return SfifOp(a, "exactprice2");
        }

        static object SfifPicnicTable(Args a)
        {
            RequireLive();
            return SfifOp(a, "picnictable");
        }

        static object SfifOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SfifUndo(); return r; }
            if (op == "start")
            {
                SfifUndo();
                sSfifSwitch = sw;
                sSfifRun = SfifRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSfifSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSfifRun != null)
                {
                    try
                    {
                        if (sSfifRun.MoveNext()) sSfifState = sSfifRun.Current;
                        else { sSfifRun = null; sSfifDone = true; sSfifState = "done"; }
                    }
                    catch (Exception e) { sSfifRun = null; sSfifError = sSfifState + ": " + e.Message; }
                }
                r["done"] = sSfifDone; r["state"] = sSfifState;
                if (sSfifError != null) r["error"] = sSfifError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSfifDone) throw new McpException(sw + "_force: the run is not finished: " + (sSfifError ?? sSfifState));
            string verdict = sSfifBug && !sSfifGood && sSfifWould > 0 && sSfifFixed == 0 ? "BROKEN" : sSfifGood && !sSfifBug && sSfifFixed > 0 && sSfifWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSfifWhat + "; controls ok; would " + sSfifWould + ", fixed " + sSfifFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SfifRunOf(string sw)
        {
            switch (sw)
            {
                case "climbskill": return SfifClimbRun();
                case "cheatfriends": return SfifFriendsRun();
                case "cheathappybot": return SfifBotRun();
                case "exactprice2": return SfifPriceRun();
                default: return SfifPicnicRun();
            }
        }

        static int SfifUndo()
        {
            int n = sSfifBack.Count;
            sSfifRun = null; sSfifSwitch = null; sSfifState = null; sSfifError = null; sSfifWhat = null; sSfifBase = null;
            sSfifDone = sSfifBug = sSfifGood = false; sSfifWould = sSfifFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSfifBack[i](); }
                catch (Exception e) { sAsyncLog.Add("small finds 2 undo: " + e.Message); }
            sSfifBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] SfifCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117195) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SfifMark() { sSfifBase = (int[])SfifCounters().Clone(); }

        static int SfifMoved(int which)
        {
            string sw = sSfifSwitch;
            int slot = (sw == "climbskill" ? 117181 : sw == "cheatfriends" ? 117184 : sw == "cheathappybot" ? 117187 : sw == "exactprice2" ? 117190 : 117193) + which;
            return SfifCounters()[slot] - sSfifBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SfifTake()
        {
            sSfifWould = SfifMoved(0); sSfifFixed = SfifMoved(1);
            if (SfifMoved(2) != 0) throw new McpException("errors counted: " + SfifMoved(2));
        }

        static void SfifControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SfifMoved(0) != 0 || SfifMoved(1) != 0 || SfifMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SfifRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object SfifGet(object o, Type t, string f) { return t.GetField(f, kSfifAll).GetValue(o); }

        static IEnumerable<string> SfifUntil(string what, float minutes, SfifCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SfifPick(SfifWant want)
        {
            if (sSfifPicked.Count == 0) sSfifBack.Add(delegate { sSfifPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSfifPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSfifPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSfifBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void SfifDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static void SfifFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sSfifBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        // The Sim the player leads.
        static Sim SfifMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.Household == null || me.LotHome == null) throw new McpException("setup: no selected Sim with a home");
            return me;
        }

        // A cheat of the mailbox runs at once, as from the menu.
        static void SfifCheat(InteractionDefinition cheat, Sim me)
        {
            foreach (Sims3.Gameplay.Core.Mailbox m in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Core.Mailbox>())
            {
                if (m.LotCurrent != me.LotHome) continue;
                InteractionInstance i = cheat.CreateInstance(m, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                Simulator.AddObject(new ImmediateInteractionTask(me, i));
                return;
            }
            throw new McpException("setup: no mailbox at the selected Sim's home");
        }

        // ---- EA's lines on the Sim's own task ------------------------------------------------------------------------------

        // The order a test gives instead of EA's: nobody walks and EA's menu test (a tired Sim, a closed room) is not asked. EA's order takes
        // its place at the head of the queue while the lines run, because our hooks and EA's code look there for the order that runs.
        public sealed class SfifNow : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            sealed class Definition : InteractionDefinition<Sim, Sim, SfifNow>
            {
                protected override string GetInteractionName(Sim a, Sim t, InteractionObjectPair iop) { return "Ts3Agent: small finds 2"; }
                protected override bool Test(Sim a, Sim t, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return a == t; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public InteractionInstance Ea;
            public SfifBack Lines;  // nothing in them may pause
            public string Said = "the test order has not begun";

            protected override bool Run()
            {
                List<InteractionInstance> queue = (List<InteractionInstance>)SfifGet(Actor.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
                if (queue.IndexOf(this) != 0) { Said = "the test order is not the first in the queue"; return false; }
                queue[0] = Ea;
                try
                {
                    if (Actor.CurrentInteraction != Ea) Said = "EA's order does not count as the one that runs";
                    else { Lines(); Said = null; }
                }
                catch (ResetException) { throw; }
                catch (McpException e) { Said = e.Message; }
                catch (Exception e) { Said = "ended with " + e.GetType().Name; }
                finally
                {
                    int at = queue.IndexOf(Ea);
                    if (at >= 0) queue[at] = this;
                }
                return true;
            }
        }

        static IEnumerable<string> SfifRunLines(string what, Sim s, InteractionInstance ea, SfifBack lines)
        {
            SfifNow now = (SfifNow)SfifNow.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            now.Ea = ea; now.Lines = lines;
            if (!s.InteractionQueue.Add(now)) throw new McpException("setup: the queue refused the test order");
            foreach (string w in SfifUntil(what, 60f, delegate { return now.Said == null || !s.InteractionQueue.HasInteraction(now); })) yield return w;
            if (now.Said != null) throw new McpException("setup: " + now.Said);
            foreach (string w in SfifUntil(what, 60f, delegate { return !s.InteractionQueue.HasInteraction(now); })) yield return w;
        }

        // The Sim stands in the open at home, needs filled, with nothing to do.
        static IEnumerable<string> SfifStage(Sim s)
        {
            sSfifBack.Add(TstgBack);
            TstgHold(s, true);
            foreach (string w in SfifRest("the Sim's own orders end", 3)) yield return w;
            TstgPlace(s, s.LotHome);
            foreach (string w in SfifUntil("the Sim's own orders end", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
        }

        // ---- climbskill ----------------------------------------------------------------------------------------------------

        static SfifSimCall SfifWall(RockClimbingWall wall, string method)
        {
            return (SfifSimCall)Delegate.CreateDelegate(typeof(SfifSimCall), wall, typeof(RockClimbingWall).GetMethod(method, kSfifAll));  // bind-ok: concrete method of a concrete class
        }

        static float SfifFactor(InteractionInstance climb)
        {
            Dictionary<SkillNames, float> f = SfifGet(climb, typeof(InteractionInstance), "mSkillMultipliers") as Dictionary<SkillNames, float>;
            float v;
            return f != null && f.TryGetValue(SkillNames.Athletic, out v) ? v : 0f;
        }

        // The lines of EA's climb that set the skill gain, tell the wall and end both, without the walk, the animation and the wait between.
        // got: the factor, the gain per minute with it, the gain after the end.
        static IEnumerable<string> SfifClimbOn(string what, RockClimbingWall wall, Sim s, int level, float[] training, float[] got)
        {
            RockClimbingWall.ClimbOrTrain climb = new RockClimbingWall.ClimbOrTrain();
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(new RockClimbingWall.ClimbOrTrain.Definition(false, level), wall), s,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
            climb.Init(ref p);  // sets Actor and InstanceActor, as for EA's own orders
            if (climb.InstanceActor != s) throw new McpException("setup: the order has no InstanceActor");
            return SfifRunLines(what, s, climb, delegate
            {
                if (s.SkillManager.GetElement(SkillNames.Athletic) == null) s.SkillManager.AddElement(SkillNames.Athletic);
                Skill skill = s.SkillManager.GetElement(SkillNames.Athletic);
                climb.BeginCommodityUpdates();
                try
                {
                    climb.ModifyCommodityUpdate(CommodityKind.SkillAthletic, training[level]);
                    SfifWall(wall, "StartFitness")(s);
                    got[0] = SfifFactor(climb); got[1] = skill.SkillGainRate;
                    SfifWall(wall, "StopFitness")(s);
                }
                finally { climb.EndCommodityUpdates(true); }
                got[2] = skill.SkillGainRate;
            });
        }

        static IEnumerable<string> SfifClimbRun()
        {
            Sim s = SfifPick(delegate (Sim x) { return !x.SkillManager.HasElement(SkillNames.Athletic); });
            foreach (string w in SfifStage(s)) yield return w;
            RockClimbingWall wall = null;
            foreach (RockClimbingWall w in Sims3.Gameplay.Queries.GetObjects<RockClimbingWall>()) wall = w;
            string body = "a Store wall of this world";
            if (wall == null)
            {
                body = "EA's wall class on another object's body (no Store wall in this world)";
                wall = GlobalFunctions.CreateObjectOutOfWorld("PicnicBasket", typeof(RockClimbingWall)) as RockClimbingWall;
                if (wall == null) throw new McpException("setup: the game makes no object with the class RockClimbingWall");
                RockClimbingWall made = wall;
                sSfifBack.Add(delegate { SfifDestroy(made); });
            }
            sSfifBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.Athletic); });
            float[] climbing = (float[])SfifGet(null, typeof(RockClimbingWall), "kClimbingAthleticSkillMultiplier"), training = (float[])SfifGet(null, typeof(RockClimbingWall), "kTrainingAthleticSkillMultiplier");

            SfifMark();
            float[] easy = new float[3], hard = new float[3];
            foreach (string w in SfifClimbOn("beginner on the easy wall", wall, s, 0, training, easy)) yield return w;
            SfifTake();
            if (easy[1] <= 0f) throw new McpException("setup: the climb has no skill gain in the game's tuning");

            s.SkillManager.GetElement(SkillNames.Athletic).ForceSkillLevelUp(10);
            SfifMark();
            foreach (string w in SfifClimbOn("expert on the hard wall", wall, s, 2, training, hard)) yield return w;
            SfifControl("an expert on the hard wall keeps EA's " + training[2] + ", got " + hard[0], Math.Abs(hard[0] - training[2]) < 0.01f);

            bool ended = Math.Abs(easy[2]) < 0.01f;
            sSfifBug = Math.Abs(easy[0] - training[0]) < 0.01f && ended;
            sSfifGood = Math.Abs(easy[0] - climbing[2]) < 0.01f && ended;
            sSfifWhat = "SIMULATED, " + body + ": beginner on the easy wall x" + easy[0] + " (today's table " + training[0] + ", climbing table " + climbing[2] + "), gain per minute " + easy[1] + ", after the climb " + easy[2] + "; expert on the hard wall x" + hard[0];
        }

        // ---- cheatfriends --------------------------------------------------------------------------------------------------

        static string SfifBond(Sim me, Sim s)
        {
            Relationship r = Relationship.Get(me, s, false);
            return r == null || r.LTR.CurrentLTR == LongTermRelationshipTypes.Stranger ? "Stranger" : r.LTR.CurrentLTR + "/" + (int)r.LTR.LTRInteractionBits;
        }

        static Dictionary<Sim, string> SfifBonds(Sim me)
        {
            Dictionary<Sim, string> d = new Dictionary<Sim, string>();
            foreach (Sim s in LotManager.Actors) if (s != null && s != me && s.SimDescription != null) d[s] = SfifBond(me, s);
            return d;
        }

        static IEnumerable<string> SfifFriendsRun()
        {
            Sim me = SfifMe();
            int want = Cheats.NumFriendsForMe;
            List<Sim> strangers = new List<Sim>();
            foreach (KeyValuePair<Sim, string> p in SfifBonds(me)) if (p.Value == "Stranger") strangers.Add(p.Key);
            if (strangers.Count < 2 * want) throw new McpException("setup: only " + strangers.Count + " strangers in the world, " + 2 * want + " needed");
            sSfifBack.Add(delegate { foreach (Sim s in strangers) if (!s.HasBeenDestroyed) Relationship.Get(me, s, true).LTR.ForceChangeState(LongTermRelationshipTypes.Stranger); });

            SfifMark();
            SfifCheat(Cheats.MakeFriendsForMe.Singleton, me);
            foreach (string w in SfifRest("the cheat with enough strangers", 3)) yield return w;
            List<Sim> rest = strangers.FindAll(delegate (Sim s) { return SfifBond(me, s) == "Stranger"; });
            SfifControl("enough strangers: " + (strangers.Count - rest.Count) + " new friends of " + want, strangers.Count - rest.Count == want);

            // now the Sim knows everybody: strangers become acquaintances, the others stay as they are
            foreach (Sim s in new List<Sim>(LotManager.Actors)) if (s != null && s != me && s.SimDescription != null && SfifBond(me, s) == "Stranger")
                {
                    if (!strangers.Contains(s)) strangers.Add(s);
                    Relationship.Get(me, s, true).MakeAcquaintances();
                }
            Dictionary<Sim, string> before = SfifBonds(me);
            SfifMark();
            SfifCheat(Cheats.MakeFriendsForMe.Singleton, me);
            foreach (string w in SfifRest("the cheat without strangers", 3)) yield return w;
            SfifTake();
            int made = 0, lost = 0;
            string plain = LongTermRelationshipTypes.Acquaintance + "/";
            foreach (KeyValuePair<Sim, string> p in before)
            {
                string now = SfifBond(me, p.Key);
                if (now == p.Value || p.Key.HasBeenDestroyed || p.Value == "Stranger") continue;
                if (p.Value.StartsWith(plain) && now.StartsWith(LongTermRelationshipTypes.Friend + "/")) made++;
                else lost++;
            }
            sSfifBug = made == 0 && lost == 0;
            sSfifGood = made == want && lost == 0;
            sSfifWhat = "with nobody left to meet the cheat made " + made + " new friends of " + want + ", other relationships changed " + lost;
        }

        // ---- cheathappybot -------------------------------------------------------------------------------------------------

        static IEnumerable<string> SfifBotRun()
        {
            Sim me = SfifMe(), bot = null;
            CommodityKind[] needs = { CommodityKind.BatteryPower, CommodityKind.Maintenence };
            foreach (Sim s in me.Household.AllActors) if (s != null && s.Motives != null && s.Motives.HasMotive(needs[0]) && s.Motives.HasMotive(needs[1])) bot = s;
            string who = "the family's Plumbot";
            if (bot == null)
            {
                bot = me;
                who = "a Sim who was given a Plumbot's two needs (no Plumbot in this family)";
                foreach (CommodityKind k in needs)
                {
                    CommodityKind need = k;
                    if (me.Motives.HasMotive(need)) continue;
                    me.Motives.CreateMotive(need);
                    if (!me.Motives.HasMotive(need)) throw new McpException("setup: the Sim did not get the need " + need);
                    sSfifBack.Add(delegate { if (me.Motives.HasMotive(need)) me.Motives.RemoveMotive(need); });
                }
            }
            foreach (CommodityKind k in needs) bot.Motives.SetMax(k);
            float full0 = bot.Motives.GetValue(needs[0]), full1 = bot.Motives.GetValue(needs[1]);
            foreach (CommodityKind k in needs) bot.Motives.SetValue(k, 0f);
            SfifMark();
            SfifCheat(Cheats.MakeAllHappy.Singleton, me);
            foreach (string w in SfifRest("the cheat with both needs low", 3)) yield return w;
            SfifTake();
            float a = bot.Motives.GetValue(needs[0]), b = bot.Motives.GetValue(needs[1]);

            // the control: without a Plumbot in the family it is EA's cheat alone (left out when the family has a real one: its needs fall all the time)
            foreach (CommodityKind k in needs) bot.Motives.SetMax(k);
            SfifMark();
            if (bot == me) foreach (CommodityKind k in needs) me.Motives.RemoveMotive(k);
            SfifCheat(Cheats.MakeAllHappy.Singleton, me);
            foreach (string w in SfifRest("the cheat without a low need", 3)) yield return w;
            if (bot == me) SfifControl("the cheat without a Plumbot", !me.Motives.HasMotive(needs[0]));

            sSfifBug = a < full0 - 20f && b < full1 - 20f;
            sSfifGood = a > full0 - 5f && b > full1 - 5f;  // our own margin: the needs fall while we wait
            sSfifWhat = who + ": battery 0 > " + a + " (full " + full0 + "), maintenance 0 > " + b + " (full " + full1 + ")";
        }

        // ---- exactprice2 ---------------------------------------------------------------------------------------------------

        static IEnumerable<string> SfifPriceRun()
        {
            Sim me = PlumbBob.SelectedActor;
            if (me == null || me.Household == null) throw new McpException("setup: no selected Sim");
            OnlineGiftingWizardModel window = new OnlineGiftingWizardModel();
            SfifFunds(me, 101);
            SfifMark();
            bool more = window.CanHouseholdAfford(100);
            me.Household.SetFamilyFunds(99);
            bool less = window.CanHouseholdAfford(100);
            SfifControl("a gift for 100 with 101: " + more + ", with 99: " + less, more && !less);
            me.Household.SetFamilyFunds(100);
            SfifMark();
            bool exact = window.CanHouseholdAfford(100);
            SfifTake();
            sSfifBug = !exact;
            sSfifGood = exact;
            sSfifWhat = "the gift window's own question, a gift for 100: with 101 " + more + ", with 99 " + less + ", with 100 " + exact;
            yield break;
        }

        // ---- picnictable ---------------------------------------------------------------------------------------------------

        static void SfifInternal(PicnicBasket b, string method) { ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), b, typeof(PicnicBasket).GetMethod(method, kSfifAll, null, Type.EmptyTypes, null)))(); }  // bind-ok: a plain method with a body; a fix hooks it, Invoke would refuse the target

        // A served basket as EA's own picnic order makes it; on a table when there is one.
        static PicnicBasket SfifBasket(GameObject at, Vector3 p, PicnicTable table)
        {
            PicnicBasket b = GlobalFunctions.CreateObject("PicnicBasket", p, at.Level, at.ForwardVector) as PicnicBasket;
            if (b == null) throw new McpException("setup: the game makes no picnic basket");
            sSfifBack.Add(delegate
            {
                if (b.HasBeenDestroyed) return;
                SfifInternal(b, "EndPicnic");
                b.BeingServed = false;
                SfifInternal(b, "DoCleanUp");
                SfifDestroy(b);
            });
            b.IsCommunityBasket = true;
            SfifInternal(b, "DoServe");
            if (table != null) b.Blanket.OnHandToolPlacementInSlot(table, Slot.ContainmentSlot_4);
            b.Served = true;
            SfifInternal(b, "StartPicnic");
            return b;
        }

        // EA's own order puts a plate on the table and queues the meal; the meal is taken out of the queue again, so nobody walks or sits.
        static IEnumerable<string> SfifPlate(string what, PicnicBasket basket, Sim s, GameObject[] plate)
        {
            PicnicBasket.GrabPlate_PicnicTable order = (PicnicBasket.GrabPlate_PicnicTable)PicnicBasket.GrabPlate_PicnicTable.Singleton.CreateInstance(basket, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            SfifCond run = (SfifCond)Delegate.CreateDelegate(typeof(SfifCond), order, typeof(PicnicBasket.GrabPlate_PicnicTable).GetMethod("Run", kSfifAll, null, Type.EmptyTypes, null));  // bind-ok: concrete method of a concrete class
            return SfifRunLines(what, s, order, delegate
            {
                List<InteractionInstance> before = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
                bool ok = run(), meal = false;
                plate[0] = SfifGet(order, typeof(PicnicBasket.GrabPlate_PicnicTable), "FoodItem") as GameObject;
                GameObject made = plate[0];
                sSfifBack.Add(delegate { SfifDestroy(made); });
                foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                {
                    if (before.Contains(i)) continue;
                    if (made != null && i.Target == made) meal = true;
                    s.InteractionQueue.RemoveInteractionByRef(i);
                }
                if (!ok || made == null || !meal || made.HasBeenDestroyed) throw new McpException("EA's order put no plate with a meal on the table");
            });
        }

        // What EA's meal calls at the first bite, and at its end.
        static void SfifBite(Sim s, GameObject plate)
        {
            bool full = false, fat = false;
            Food.PreEat(s, plate, ref full, ref fat);
            Food.PostEat(s, plate, full, false, fat);
        }

        static IEnumerable<string> SfifPicnicRun()
        {
            Sim s = SfifPick(null);
            foreach (string w in SfifStage(s)) yield return w;
            // the base game's table for public places, by its key in the game's packages
            PicnicTable table = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0xEF1uL, 0x319E4F1Du, 0u)) as PicnicTable;
            if (table == null) throw new McpException("setup: the game makes no picnic table");
            sSfifBack.Add(delegate { SfifDestroy(table); });
            table.AddToWorld();
            TstgPlace(table, s.LotHome);
            int events = 0;
            EventListener ear = EventTracker.AddListener(EventTypeId.kHadAPicnic, delegate (Event e) { events++; return ListenerAction.Keep; }, s);
            sSfifBack.Add(delegate { EventTracker.RemoveListener(ear); });
            PicnicBasket basket = SfifBasket(table, table.Position, table);
            if (basket.Table != table) throw new McpException("setup: the basket does not stand on the table");
            yield return "the table is laid";

            // control: the plate is on the table, the order is called off before the first bite: no picnic
            GameObject[] plate = new GameObject[1];
            SfifMark();
            foreach (string w in SfifPlate("the first plate is put on the table", basket, s, plate)) yield return w;
            SfifControl("a meal called off: " + events + " picnics", events == 0);

            // control: the first bite of a plate that is from no picnic
            GameObject other = GlobalFunctions.CreateObjectOutOfWorld("PlatePaper") as GameObject;
            if (other == null) throw new McpException("setup: the game makes no paper plate");
            sSfifBack.Add(delegate { SfifDestroy(other); });
            SfifMark();
            SfifBite(s, other);
            foreach (string w in SfifRest("another plate", 2)) yield return w;
            SfifControl("a plate from no picnic: " + events + " picnics", events == 0);

            SfifMark();
            foreach (string w in SfifPlate("the second plate is put on the table", basket, s, plate)) yield return w;
            SfifBite(s, plate[0]);
            foreach (string w in SfifRest("the first bite", 2)) yield return w;
            SfifTake();
            sSfifBug = events == 0;
            sSfifGood = events == 1;
            sSfifWhat = "SIMULATED first bite: picnics at the table " + events + ", called off before the first bite 0, from another plate 0";
        }
    }
}
