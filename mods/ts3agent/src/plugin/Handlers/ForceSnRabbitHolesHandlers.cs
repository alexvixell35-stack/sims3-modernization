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
        static readonly string[] kSrfSwitch = { "vaulttriviarank", "rhcancelpay", "caravantns" };
        const int kSrfFirst = 57000;  // would / fixed / errors, three slots a switch
        const BindingFlags kSrfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SrfBool();
        delegate void SrfVoid();
        delegate int SrfPlace(Sim s);

        static void RegisterForceSnRabbitHoles()
        {
            Dispatcher.Register("vaulttriviarank_force", delegate (Args a) { return ForceSrf(a, 0); });
            Dispatcher.Register("rhcancelpay_force", delegate (Args a) { return ForceSrf(a, 1); });
            Dispatcher.Register("caravantns_force", delegate (Args a) { return ForceSrf(a, 2); });
        }

        static Sim sSrfA, sSrfB;
        static bool sSrfDone, sSrfBroken, sSrfOk;
        static string sSrfDetail, sSrfError;
        static int[] sSrfBase;
        static List<ObjectGuid> sSrfItems;

        static int[] SrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 57008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim SrfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsVampire && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.Inventory != null && s.BuffManager != null && !s.BuffManager.HasElement(BuffNames.Historian)) return s;
            return null;
        }

        static T SrfMember<T>(T m, string what) where T : class
        {
            if (m == null) throw new McpException("force: not found: " + what);
            return m;
        }

        static InteractionInstance SrfInstance(Type building, string nested, Sims3.Gameplay.Interfaces.IGameObject target, Sim actor)
        {
            Type t = SrfMember(building.GetNestedType(nested, kSrfAll), building.Name + "." + nested);
            InteractionDefinition d = (InteractionDefinition)SrfMember(t.GetField("Singleton", kSrfAll), nested + ".Singleton").GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void SrfTrigger(int part)
        {
            Sim a = sSrfA;
            if (part == 0)
            {
                VaultOfAntiquity v = new VaultOfAntiquity();
                object list = SrfMember(typeof(VaultOfAntiquity).GetField("mTriviaContestants", kSrfAll), "mTriviaContestants").GetValue(v);
                Type c = SrfMember(typeof(VaultOfAntiquity).GetNestedType("Contestant", kSrfAll), "Contestant");
                ConstructorInfo make = SrfMember(c.GetConstructor(new Type[] { typeof(Sim), typeof(float) }), "Contestant(Sim, float)");
                MethodInfo add = SrfMember(list.GetType().GetMethod("Add"), "ListSorted.Add");
                add.Invoke(list, new object[] { make.Invoke(new object[] { sSrfB, 5f }) });
                add.Invoke(list, new object[] { make.Invoke(new object[] { a, 50f }) });
                MethodInfo m = SrfMember(typeof(VaultOfAntiquity).GetMethod("GetCompetitionWinningPlacement", kSrfAll), "GetCompetitionWinningPlacement");
                // EA's concrete, non-generic method on an instance of its own class (Invoke on a hooked method throws)
                int place = ((SrfPlace)Delegate.CreateDelegate(typeof(SrfPlace), v, m))(a);  // bind-ok: as above
                sSrfBroken = place == 2; sSrfOk = place == 1;
                sSrfDetail = "score 50 against 5 is placed " + place;
                sSrfDone = true;
            }
            else if (part == 1)
            {
                InteractionInstance i = SrfInstance(typeof(VaultOfAntiquity), "TakeHistoryLesson", new VaultOfAntiquity(), a);
                MethodInfo m = SrfMember(i.GetType().GetMethod("InRabbitHole", kSrfAll | BindingFlags.DeclaredOnly), "TakeHistoryLesson.InRabbitHole");
                SrfBool lesson = (SrfBool)Delegate.CreateDelegate(typeof(SrfBool), i, m);  // bind-ok: as above
                Simulator.AddObject(new OneShotFunctionTask(delegate  // EA's body waits for an exit reason; here it is already set
                {
                    // Finished: what the NPC's own last action may leave behind; set here so that both arms always start with it
                    try { a.AddExitReason(ExitReason.Finished); a.AddExitReason(ExitReason.UserCanceled); lesson(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sSrfError = e.GetType().Name + ": " + e.Message; }
                    bool paid = a.BuffManager != null && a.BuffManager.HasElement(BuffNames.Historian);
                    sSrfBroken = paid; sSrfOk = !paid;
                    sSrfDetail = "history lesson cancelled at once, Historian moodlet " + paid;
                    sSrfDone = true;
                }));
            }
            else
            {
                InteractionInstance i = SrfInstance(typeof(GypsyCaravan), "HaveFortuneTold", new GypsyCaravan(), a);
                SrfMember(i.GetType().GetField("TimeUntilItem", kSrfAll), "TimeUntilItem").SetValue(i, 1000f);
                MethodInfo m = SrfMember(i.GetType().GetMethod("HaveFortuneToldTNSAlarmCallback", kSrfAll), "HaveFortuneToldTNSAlarmCallback");
                ((SrfVoid)Delegate.CreateDelegate(typeof(SrfVoid), i, m))();  // bind-ok: as above
                AlarmHandle h = (AlarmHandle)SrfMember(i.GetType().GetField("TNSAlarm", kSrfAll), "TNSAlarm").GetValue(i);
                float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes);
                AlarmManager.Global.RemoveAlarm(h);
                float max = (float)SrfMember(typeof(GypsyCaravan).GetField("kMaxTimeBetweenTNS", kSrfAll) ?? i.GetType().GetField("kMaxTimeBetweenTNS", kSrfAll), "kMaxTimeBetweenTNS").GetValue(null);
                sSrfBroken = left > max + 1f; sSrfOk = left > 0f && !sSrfBroken;
                sSrfDetail = "next flavour line in " + (int)left + " minutes, EA's longest time " + (int)max;
                sSrfDone = true;
            }
        }

        static object ForceSrf(Args args, int part)
        {
            RequireLive();
            string sw = kSrfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sSrfA != null; SrfUndo(); return r; }
            if (op == "setup")
            {
                SrfUndo();
                Sim a = SrfPick(null), b = SrfPick(a);
                if (a == null || b == null) throw new McpException(sw + "_force: not enough adult NPCs in the world");
                sSrfA = a; sSrfB = b;
                sSrfItems = new List<ObjectGuid>();
                foreach (Book k in a.Inventory.FindAll<Book>(false)) sSrfItems.Add(k.ObjectId);
                r["sim"] = a.FullName; r["sim2"] = b.FullName;
                return r;
            }
            if (sSrfA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sSrfBase = (int[])SrfCounters().Clone();
                SrfTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSrfBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (sSrfError != null) throw new McpException(sw + "_force: EA's code threw " + sSrfError);
            if (!sSrfDone) throw new McpException(sw + "_force: EA's code still runs");
            int[] c = SrfCounters();
            int ws = kSrfFirst + part * 3;
            int would = c[ws] - sSrfBase[ws], fixd = c[ws + 1] - sSrfBase[ws + 1], err = c[ws + 2] - sSrfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sSrfBroken ? "BROKEN" : fixd > 0 && would == 0 && sSrfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSrfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SrfUndo()
        {
            Sim a = sSrfA;
            if (a != null && !a.HasBeenDestroyed && sSrfItems != null)
            {
                a.BuffManager.RemoveElement(BuffNames.Historian);  // the picked Sim had none
                foreach (Book k in a.Inventory.FindAll<Book>(false))
                    if (!sSrfItems.Contains(k.ObjectId)) { a.Inventory.RemoveByForce(k); k.Destroy(); }
            }
            sSrfA = null; sSrfB = null; sSrfDone = false; sSrfBroken = false; sSrfOk = false;
            sSrfDetail = null; sSrfError = null; sSrfBase = null; sSrfItems = null;
        }
    }
}
