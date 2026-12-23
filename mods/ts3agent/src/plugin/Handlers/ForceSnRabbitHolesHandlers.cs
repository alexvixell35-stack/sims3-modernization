using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6800 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The three buildings stand in no Baseline world, so EA's code runs on a building object made for the test (never in the world).
    //   vaulttriviarank_force: two NPCs in the Vault's contestant list with the scores 50 and 5; asks EA for the place of the first.
    //   rhcancelpay_force:     Take History Lesson of an NPC that cancels at once. BROKEN = it got the Historian moodlet.
    //   caravantns_force:      the caravan's flavour line callback with the item time set to 1000 minutes. BROKEN = the next line waits
    //                          longer than EA's longest time between lines.
    public static partial class Handlers
    {
        static readonly string[] kSrfqSwitch = { "vaulttriviarank", "rhcancelpay", "caravantns" };
        const int kSrfqFirst = 57000;  // would / fixed / errors, three slots a switch
        const BindingFlags kSrfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SrfqBool();
        delegate void SrfqVoid();
        delegate int SrfqPlace(Sim s);

        static void RegisterForceSnRabbitHoles()
        {
            Dispatcher.Register("vaulttriviarank_force", delegate (Args a) { return ForceSrf(a, 0); });
            Dispatcher.Register("rhcancelpay_force", delegate (Args a) { return ForceSrf(a, 1); });
            Dispatcher.Register("caravantns_force", delegate (Args a) { return ForceSrf(a, 2); });
        }

        static Sim sSrfqA, sSrfqB;
        static bool sSrfqDone, sSrfqBroken, sSrfqOk;
        static string sSrfqDetail, sSrfqError;
        static int[] sSrfqBase;
        static List<ObjectGuid> sSrfqItems;

        static int[] SrfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 57008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim SrfqPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsVampire && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.Inventory != null && s.BuffManager != null && !s.BuffManager.HasElement(BuffNames.Historian)) return s;
            return null;
        }

        static T SrfqMember<T>(T m, string what) where T : class
        {
            if (m == null) throw new McpException("force: not found: " + what);
            return m;
        }

        static InteractionInstance SrfqInstance(Type building, string nested, Sims3.Gameplay.Interfaces.IGameObject target, Sim actor)
        {
            Type t = SrfqMember(building.GetNestedType(nested, kSrfqAll), building.Name + "." + nested);
            InteractionDefinition d = (InteractionDefinition)SrfqMember(t.GetField("Singleton", kSrfqAll), nested + ".Singleton").GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void SrfqTrigger(int part)
        {
            Sim a = sSrfqA;
            if (part == 0)
            {
                VaultOfAntiquity v = new VaultOfAntiquity();
                object list = SrfqMember(typeof(VaultOfAntiquity).GetField("mTriviaContestants", kSrfqAll), "mTriviaContestants").GetValue(v);
                Type c = SrfqMember(typeof(VaultOfAntiquity).GetNestedType("Contestant", kSrfqAll), "Contestant");
                ConstructorInfo make = SrfqMember(c.GetConstructor(new Type[] { typeof(Sim), typeof(float) }), "Contestant(Sim, float)");
                MethodInfo add = SrfqMember(list.GetType().GetMethod("Add"), "ListSorted.Add");
                add.Invoke(list, new object[] { make.Invoke(new object[] { sSrfqB, 5f }) });
                add.Invoke(list, new object[] { make.Invoke(new object[] { a, 50f }) });
                MethodInfo m = SrfqMember(typeof(VaultOfAntiquity).GetMethod("GetCompetitionWinningPlacement", kSrfqAll), "GetCompetitionWinningPlacement");
                // EA's concrete, non-generic method on an instance of its own class (Invoke on a hooked method throws)
                int place = ((SrfqPlace)Delegate.CreateDelegate(typeof(SrfqPlace), v, m))(a);  // bind-ok: as above
                sSrfqBroken = place == 2; sSrfqOk = place == 1;
                sSrfqDetail = "score 50 against 5 is placed " + place;
                sSrfqDone = true;
            }
            else if (part == 1)
            {
                InteractionInstance i = SrfqInstance(typeof(VaultOfAntiquity), "TakeHistoryLesson", new VaultOfAntiquity(), a);
                MethodInfo m = SrfqMember(i.GetType().GetMethod("InRabbitHole", kSrfqAll | BindingFlags.DeclaredOnly), "TakeHistoryLesson.InRabbitHole");
                SrfqBool lesson = (SrfqBool)Delegate.CreateDelegate(typeof(SrfqBool), i, m);  // bind-ok: as above
                Simulator.AddObject(new OneShotFunctionTask(delegate  // EA's body waits for an exit reason; here it is already set
                {
                    // Finished: what the NPC's own last action may leave behind; set here so that both arms always start with it
                    try { a.AddExitReason(ExitReason.Finished); a.AddExitReason(ExitReason.UserCanceled); lesson(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sSrfqError = e.GetType().Name + ": " + e.Message; }
                    bool paid = a.BuffManager != null && a.BuffManager.HasElement(BuffNames.Historian);
                    sSrfqBroken = paid; sSrfqOk = !paid;
                    sSrfqDetail = "history lesson cancelled at once, Historian moodlet " + paid;
                    sSrfqDone = true;
                }));
            }
            else
            {
                InteractionInstance i = SrfqInstance(typeof(GypsyCaravan), "HaveFortuneTold", new GypsyCaravan(), a);
                SrfqMember(i.GetType().GetField("TimeUntilItem", kSrfqAll), "TimeUntilItem").SetValue(i, 1000f);
                MethodInfo m = SrfqMember(i.GetType().GetMethod("HaveFortuneToldTNSAlarmCallback", kSrfqAll), "HaveFortuneToldTNSAlarmCallback");
                ((SrfqVoid)Delegate.CreateDelegate(typeof(SrfqVoid), i, m))();  // bind-ok: as above
                AlarmHandle h = (AlarmHandle)SrfqMember(i.GetType().GetField("TNSAlarm", kSrfqAll), "TNSAlarm").GetValue(i);
                float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes);
                AlarmManager.Global.RemoveAlarm(h);
                float max = (float)SrfqMember(typeof(GypsyCaravan).GetField("kMaxTimeBetweenTNS", kSrfqAll) ?? i.GetType().GetField("kMaxTimeBetweenTNS", kSrfqAll), "kMaxTimeBetweenTNS").GetValue(null);
                sSrfqBroken = left > max + 1f; sSrfqOk = left > 0f && !sSrfqBroken;
                sSrfqDetail = "next flavour line in " + (int)left + " minutes, EA's longest time " + (int)max;
                sSrfqDone = true;
            }
        }

        static object ForceSrf(Args args, int part)
        {
            RequireLive();
            string sw = kSrfqSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sSrfqA != null; SrfqUndo(); return r; }
            if (op == "setup")
            {
                SrfqUndo();
                Sim a = SrfqPick(null), b = SrfqPick(a);
                if (a == null || b == null) throw new McpException(sw + "_force: not enough adult NPCs in the world");
                sSrfqA = a; sSrfqB = b;
                sSrfqItems = new List<ObjectGuid>();
                foreach (Book k in a.Inventory.FindAll<Book>(false)) sSrfqItems.Add(k.ObjectId);
                r["sim"] = a.FullName; r["sim2"] = b.FullName;
                return r;
            }
            if (sSrfqA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sSrfqBase = (int[])SrfqCounters().Clone();
                SrfqTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSrfqBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (sSrfqError != null) throw new McpException(sw + "_force: EA's code threw " + sSrfqError);
            if (!sSrfqDone) throw new McpException(sw + "_force: EA's code still runs");
            int[] c = SrfqCounters();
            int ws = kSrfqFirst + part * 3;
            int would = c[ws] - sSrfqBase[ws], fixd = c[ws + 1] - sSrfqBase[ws + 1], err = c[ws + 2] - sSrfqBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sSrfqBroken ? "BROKEN" : fixd > 0 && would == 0 && sSrfqOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSrfqDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SrfqUndo()
        {
            Sim a = sSrfqA;
            if (a != null && !a.HasBeenDestroyed && sSrfqItems != null)
            {
                a.BuffManager.RemoveElement(BuffNames.Historian);  // the picked Sim had none
                foreach (Book k in a.Inventory.FindAll<Book>(false))
                    if (!sSrfqItems.Contains(k.ObjectId)) { a.Inventory.RemoveByForce(k); k.Destroy(); }
            }
            sSrfqA = null; sSrfqB = null; sSrfqDone = false; sSrfqBroken = false; sSrfqOk = false;
            sSrfqDetail = null; sSrfqError = null; sSrfqBase = null; sSrfqItems = null;
        }
    }
}
