using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Guitar = Sims3.Gameplay.Objects.HobbiesSkills.Guitar;
using Piano = Sims3.Gameplay.Objects.HobbiesSkills.Piano;

namespace Ts3Agent
{
    // Forced repros for docs/12281 (one agent step per switch; ops setup|trigger|act|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs with EA's own orders at an instrument placed for the test.
    public static partial class Handlers
    {
        static void RegisterForceSerenadeEnd()
        {
            Dispatcher.Register("serenadeinuse_force", delegate (Args a) { return FsrnRun(a, 0); });
            Dispatcher.Register("serenadeputback_force", delegate (Args a) { return FsrnRun(a, 1); });
            Dispatcher.Register("tipjarqueued_force", delegate (Args a) { return FsrnRun(a, 2); });
            Dispatcher.Register("serenadeinuse_saveload", FsrnSaveLoad);
        }

        static readonly string[] kFsrnSwitch = { "serenadeinuse", "serenadeputback", "tipjarqueued" };
        static readonly int[] kFsrnWould = { 116063, 116066, 116069 };
        const BindingFlags kFsrnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsrnBase;
        static bool sFsrnSet, sFsrnActed, sFsrnJarGone, sFsrnMarkGone;
        static readonly Sim[] sFsrnSims = new Sim[2];
        static BandInstrument sFsrnTool;
        static InteractionInstance sFsrnOrder;
        static Vector3 sFsrnPlace;
        static readonly List<GameObject> sFsrnMade = new List<GameObject>();

        // An idle adult human NPC on a lot; his actions are cancelled. where: 0 anywhere, 1 at his home, 2 on another lot than the first, 3 outside or on a community lot.
        static Sim FsrnPick(int where, Sim first)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != first && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && s.GetObjectInRightHand() == null
                    && (where != 1 || s.LotHome == s.LotCurrent) && (where != 2 || s.LotCurrent != first.LotCurrent) && (where != 3 || s.IsOutside || s.LotCurrent.IsCommunityLot))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("setup: no idle grown NPC " + new string[] { "on a lot", "at his home", "on another lot", "outside or on a community lot" }[where]);
        }

        static BandInstrument FsrnReal(Type t, Vector3 at)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(t.Name.ToLowerInvariant()) < 0) continue;
                BandInstrument o = null;
                GameObject any = null;
                try { any = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; o = any as BandInstrument; } catch (Exception) { }
                if (any == null) continue;
                if (o == null || (t == typeof(Piano) ? !(o is Piano) || o is KeyBoard : o.GetType() != t)) { any.Destroy(); continue; }  // a keyboard joins the list only after the walk
                sFsrnMade.Add(o);
                FrspPlace(o, at, t != typeof(Piano));  // a guitar outside: tips are allowed there, and EA needs room for the player
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue");
        }

        static InteractionInstance FsrnMake(InteractionDefinition d, IGameObject target, Sim actor)
        {
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static InteractionDefinition FsrnDef(Type owner, string name)
        {
            Type t = owner.GetNestedType(name, kFsrnAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kFsrnAll);
            if (f == null) throw new McpException(owner.Name + "+" + name + ".Singleton not found");
            return (InteractionDefinition)f.GetValue(null);
        }

        static object FsrnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsrnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FsrnUndo();
                sFsrnSet = true;
                sFsrnSims[0] = FsrnPick(part == 1 ? 1 : 0, null);
                sFsrnSims[1] = FsrnPick(part == 1 ? 2 : 0, sFsrnSims[0]);
                return r;
            }
            if (op == "undo") { r["undone"] = sFsrnSet; FsrnUndo(); return r; }
            if (!sFsrnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsrnBase = (int[])c.Clone(); sFsrnActed = false; FsrnTrigger(part); return r; }
            if (sFsrnBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "ready")
            {
                Sim s = sFsrnSims[0];
                if (!s.InteractionQueue.HasInteraction(sFsrnOrder)) throw new McpException("setup: his order ended before the test could cancel anything, he does " + FsrnDoes(s) + ", the other one " + FsrnDoes(sFsrnSims[1]));
                r["ready"] = s.CurrentInteraction == sFsrnOrder && s.GetObjectInRightHand() == (object)sFsrnTool;
                return r;
            }
            if (op == "act") { FsrnAct(part); sFsrnActed = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|ready|act|read|undo");
            if (!sFsrnActed) throw new McpException(sw + "_force: run op act before read");
            bool bad;
            string line = FsrnRead(part, out bad);
            int ws = kFsrnWould[part];
            int would = c[ws] - sFsrnBase[ws], fixd = c[ws + 1] - sFsrnBase[ws + 1], err = c[ws + 2] - sFsrnBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsrnTrigger(int part)
        {
            Sim one = sFsrnSims[0], two = sFsrnSims[1];
            sFsrnTool = FsrnReal(part == 0 ? typeof(Piano) : typeof(Guitar), one.Position);
            sFsrnPlace = sFsrnTool.Position;
            if (part == 2) { FsrnQueued(one, two); sFsrnActed = true; return; }
            if (part == 0) sFsrnTool.SetPosition(new Vector3(sFsrnPlace.x, sFsrnPlace.y + 40f, sFsrnPlace.z));  // out of reach: the walk fails every time
            else
            {
                if (part == 1 && sFsrnTool.LotCurrent != one.LotHome) throw new McpException("setup: no room for the guitar at his home");
                FrspStand(one, sFsrnPlace);
            }
            sFsrnOrder = FsrnMake(FsrnDef(typeof(BandInstrument), "Serenade"), two, one);
            sFsrnOrder.GetType().GetField("InstrumentToUse", kFsrnAll).SetValue(sFsrnOrder, sFsrnTool);
            one.SkillManager.AddElement(sFsrnTool.SkillName);  // EA's menu asks for the skill
            if (!one.InteractionQueue.Add(sFsrnOrder)) throw new McpException("setup: the order was not taken" + FrspWhy(sFsrnOrder, one));
        }

        static object FsrnJar() { return typeof(BandInstrument).GetField("mTipJar", kFsrnAll).GetValue(sFsrnTool); }

        static string FsrnDoes(Sim s) { return s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name; }

        static void FsrnAct(int part)
        {
            Sim one = sFsrnSims[0], two = sFsrnSims[1];
            if (part == 0) return;  // the walk has failed by itself
            if (one.CurrentInteraction != sFsrnOrder || one.GetObjectInRightHand() != (object)sFsrnTool)
                throw new McpException("setup: he does not wait with the guitar in his hand, he does " + FsrnDoes(one) + ", hand " + (one.GetObjectInRightHand() == null ? "empty" : "full"));
            one.InteractionQueue.CancelInteraction(sFsrnOrder.Id);
        }

        // SIMULATED, for this one command only: the first Sim's order to play for tips is put at the head of his queue as the one at work, with EA's
        // guitar case and marks. The second Sim's order at the same guitar waits on his list and is cancelled by EA's own queue. Nobody plays.
        static void FsrnQueued(Sim one, Sim two)
        {
            Type q = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue);
            FieldInfo lf = q.GetField("mInteractionList", kFsrnAll), active = q.GetField("mIsHeadInteractionActive", kFsrnAll), jarField = typeof(BandInstrument).GetField("mTipJar", kFsrnAll);
            if (lf == null || active == null || jarField == null) throw new McpException("setup: a field of the queue or of the instrument was not found");
            List<InteractionInstance> list = (List<InteractionInstance>)lf.GetValue(one.InteractionQueue), other = (List<InteractionInstance>)lf.GetValue(two.InteractionQueue);
            InteractionInstance plays = FsrnMake(FsrnDef(typeof(Guitar), "PlayForTips"), sFsrnTool, one), wait = FsrnMake(FsrnDef(typeof(Guitar), "Play"), sFsrnTool, two);
            if (plays == null || wait == null) throw new McpException("setup: EA made no order at the guitar");
            IGameObject jar = GlobalFunctions.CreateObject("GuitarCase", sFsrnPlace, 1, sFsrnTool.ForwardVector);  // as Guitar.PlaceTipsContainer
            if (jar == null) throw new McpException("setup: the game made no guitar case");
            plays.InteractionStartedAt = SimClock.CurrentTime();
            bool was = (bool)active.GetValue(one.InteractionQueue);
            list.Insert(0, plays);
            active.SetValue(one.InteractionQueue, true);
            sFsrnTool.AddToUseList(one);
            try
            {
                jarField.SetValue(sFsrnTool, jar);
                sFsrnTool.PlayingForTips = true;
                sFsrnTool.IsInBeingPlayedInteraction = true;
                if (one.CurrentInteraction != plays || !sFsrnTool.IsActorUsingMe(one)) throw new McpException("setup: the first Sim does not count as the player");
                // EA refuses an order at an instrument in use, so a player gives it before the first Sim begins: it goes on the list without the test
                other.Add(wait);
                if (two.CurrentInteraction == wait) { other.Remove(wait); throw new McpException("setup: the second order runs already"); }
                two.InteractionQueue.CancelInteraction(wait.Id);
                if (two.InteractionQueue.HasInteraction(wait)) { other.Remove(wait); throw new McpException("setup: the second order is still on the list"); }
                sFsrnJarGone = FsrnJar() == null || jar.HasBeenDestroyed;
                sFsrnMarkGone = !sFsrnTool.PlayingForTips;
            }
            finally
            {
                active.SetValue(one.InteractionQueue, was);
                list.Remove(plays);
                sFsrnTool.RemoveFromUseList(one);
                jarField.SetValue(sFsrnTool, null);
                if (!jar.HasBeenDestroyed) jar.Destroy();
                sFsrnTool.PlayingForTips = false;
                sFsrnTool.IsInBeingPlayedInteraction = false;
            }
        }

        static string FsrnRead(int part, out bool bad)
        {
            Sim one = sFsrnSims[0];
            if (part < 2 && one.InteractionQueue.HasInteraction(sFsrnOrder)) throw new McpException("setup: the serenade is still on the list, he does " + FsrnDoes(one));
            if (part == 0)
            {
                bad = sFsrnTool.IsActorUsingMe(one);
                return "serenade failed on the walk, piano still in use by him " + bad;
            }
            if (part == 1)
            {
                bool pocket = one.Inventory.Contains(sFsrnTool), hand = one.GetObjectInRightHand() == (object)sFsrnTool;
                float d = pocket || hand ? -1f : (sFsrnTool.Position - sFsrnPlace).Length();
                bad = pocket || hand || d > 0.5f;
                return "serenade cancelled before the song: guitar back in its place " + !bad + " (pocket " + pocket + ", hand " + hand + ", metres off " + d.ToString("0.0") + ")";
            }
            bad = sFsrnJarGone;
            return "SIMULATED, waiting order cancelled: tip jar of the player gone " + bad + ", mark for tips gone " + sFsrnMarkGone;
        }

        // The save test: the list entry as a failed serenade leaves it, then counted over all instruments that nobody plays.
        static object FsrnSaveLoad(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "census");
            if (op == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["emergency"] = why;
                return r;
            }
            if (op != "census") throw new McpException("serenadeinuse_saveload: op cansave|census");
            int all = 0, stuck = 0;
            foreach (BandInstrument m in Sims3.Gameplay.Queries.GetObjects<BandInstrument>())
            {
                if (m == null || m.HasBeenDestroyed || m is ICarryable) continue;
                all++;
                foreach (Sim s in m.ActorsUsingMe)
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    bool his = false;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    {
                        FieldInfo f = i == null ? null : i.GetType().GetField("InstrumentToUse", kFsrnAll);
                        if (i != null && ((object)i.Target == (object)m || f != null && f.GetValue(i) == (object)m)) his = true;
                    }
                    if (!his) { stuck++; break; }
                }
            }
            r["line"] = "serenadeinuse_saveload census (switch " + (ModOn("serenadeinuse") == true ? "on" : "off") + "): instruments " + all + ", in use by nobody at it " + stuck
                + "; verdict: " + (stuck > 0 ? "BROKEN" : all > 0 ? "FIXED" : "NOBUG");
            return r;
        }

        static void FsrnUndo()
        {
            foreach (Sim s in sFsrnSims) if (s != null && !s.HasBeenDestroyed && sFsrnMade.Count > 0) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFsrnMade)
                if (o != null && !o.HasBeenDestroyed)
                {
                    BandInstrument m = o as BandInstrument;
                    IGameObject jar = m == null ? null : typeof(BandInstrument).GetField("mTipJar", kFsrnAll).GetValue(m) as IGameObject;
                    if (jar != null) jar.Destroy();
                    o.Destroy();
                }
            sFsrnMade.Clear();
            FrspBack();
            sFsrnSims[0] = sFsrnSims[1] = null;
            sFsrnTool = null; sFsrnOrder = null; sFsrnBase = null;
            sFsrnSet = sFsrnActed = false;
        }
    }
}
