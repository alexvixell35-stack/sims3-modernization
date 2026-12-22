using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/8702 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The student is an NPC who keeps his age. scavengeragain needs a Sim the player can select; he is a child only inside one step.
    public static partial class Handlers
    {
        static void RegisterForceBoardingReturn()
        {
            Dispatcher.Register("boardinggifts_force", delegate (Args a) { return BsfRun(a, 0); });
            Dispatcher.Register("inventoryrefused_force", delegate (Args a) { return BsfRun(a, 1); });
            Dispatcher.Register("scavengeragain_force", delegate (Args a) { return BsfRun(a, 2); });
        }

        static readonly string[] kBsfSwitch = { "boardinggifts", "inventoryrefused", "scavengeragain" };
        static readonly int[] kBsfWould = { 74060, 74063, 74069 };
        const BindingFlags kBsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sBsfBase;
        static bool sBsfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim BsfPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T BsfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sBsfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T BsfNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sBsfMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sBsfMade = new List<GameObject>();
        delegate void BsfVoidFn();
        static object BsfGet(object o, Type t, string f) { return t.GetField(f, kBsfAll).GetValue(o); }
        static void BsfSet(object o, Type t, string f, object v) { t.GetField(f, kBsfAll).SetValue(o, v); }
        static Delegate BsfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kBsfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance BsfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kBsfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sBsfSims = new Sim[1];
        static BoardingSchool.BoardingSchoolInfo sBsfStore;
        static IGameObject sBsfThing;
        static bool sBsfBug;
        static string sBsfWhat;
        delegate ScavengerManager BsfFindFn(Sim s);

        static object BsfRun(Args a, int part)
        {
            RequireLive();
            string sw = kBsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { BsfUndo(); sBsfSet = true; BsfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sBsfSet; BsfUndo(); return r; }
            if (!sBsfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sBsfBase = (int[])c.Clone(); BsfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sBsfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kBsfWould[part];
            int would = c[ws] - sBsfBase[ws], fixd = c[ws + 1] - sBsfBase[ws + 1], err = c[ws + 2] - sBsfBase[ws + 2];
            bool bug;
            string detail = BsfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void BsfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kBsfSwitch[part];
            switch (sw)
            {
                case "boardinggifts":
                {
                    sBsfSims[0] = BsfPick();
                    Sim s = sBsfSims[0];
                    if (s.Inventory.IsEmpty)
                    {
                        IGameObject phone = GlobalFunctions.CreateObjectOutOfWorld("PhoneCell");
                        s.Inventory.TryToAdd(phone);
                    }
                    sBsfStore = new BoardingSchool.BoardingSchoolInfo(s.SimDescription, (BoardingSchool.BoardingSchoolData)null);
                    BsfSet(sBsfStore, typeof(BoardingSchool.BoardingSchoolInfo), "mSkillsGained", new List<SkillNames>(new SkillNames[] { SkillNames.Guitar }));
                    sBsfStore.RemoveInventoryItems();  // what EA does when the student leaves
                    break;
                }
                case "inventoryrefused":
                {
                    sBsfSims[0] = BsfPick();
                    sBsfThing = GlobalFunctions.CreateObjectOutOfWorld("BicycleChildStreet");
                    if (sBsfThing == null || sBsfSims[0].Inventory.CanAdd(sBsfThing)) throw new McpException("inventoryrefused_force: the bicycle is not refused");
                    break;
                }
                case "scavengeragain":
                {
                    sBsfSims[0] = PlumbBob.SelectedActor;
                    if (sBsfSims[0] == null) throw new McpException("scavengeragain_force: no selected Sim");
                    break;
                }
            }
        }

        static void BsfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kBsfSwitch[part];
            switch (sw)
            {
                case "boardinggifts":
                {
                    Sim s = sBsfSims[0];
                    List<IGameObject> gifts = sBsfStore.GetGraduationObjects();  // the lines of BoardingSchool.RemoveCommon
                    foreach (IGameObject g in gifts) { s.Inventory.TryToAdd(g); sBsfThing = g; }
                    sBsfStore.OnRemovedFromSchool();
                    break;
                }
                case "inventoryrefused":
                {
                    List<InventoryItem> l = new List<InventoryItem>();
                    l.Add(new InventoryItem(sBsfThing, 0u));
                    sBsfSims[0].Inventory.RestoreInventoryFromList(l);
                    break;
                }
                case "scavengeragain":
                {
                    Sim s = sBsfSims[0];
                    FieldInfo age = typeof(SimDescription).GetField("mSimFlags", kBsfAll) ?? typeof(SimDescription).BaseType.GetField("mSimFlags", kBsfAll);
                    object was = age.GetValue(s.SimDescription);
                    Type t = typeof(ScavengerManager);
                    try
                    {
                        age.SetValue(s.SimDescription, (CASAgeGenderFlags)was | CASAgeGenderFlags.Child);  // a child for these few lines; nothing waits here
                        ScavengerManager.AddSimToManager(s);
                        ScavengerManager m = ((BsfFindFn)BsfFn(typeof(BsfFindFn), null, t, "GetScavengerManagerForSim"))(s);
                        s.RemoveAlarm((AlarmHandle)BsfGet(m, t, "mScavengerHuntAlarm"));  // the old Sim object is gone, and his alarm with it
                        ScavengerManager.AddSimToManager(s);  // he is back
                        sBsfBug = AlarmManager.Global.GetTimeLeft((AlarmHandle)BsfGet(m, t, "mScavengerHuntAlarm"), TimeUnit.Hours) <= 0f;
                        sBsfWhat = "a child who came back gets a next scavenger hunt " + !sBsfBug;
                        ScavengerManager.RemoveSimFromManager(s);
                    }
                    finally { age.SetValue(s.SimDescription, was); }
                    break;
                }
            }
        }

        static string BsfRead(int part, out bool bug)
        {
            string sw = kBsfSwitch[part];
            if (sw != "scavengeragain")
            {
                bool there = sBsfThing != null && !sBsfThing.HasBeenDestroyed && (sBsfSims[0].Inventory.Contains(sBsfThing) || sBsfSims[0].Household.SharedFamilyInventory.Inventory.Contains(sBsfThing));
                sBsfBug = !there;
                sBsfWhat = (sw == "boardinggifts" ? "the guitar he earned is still his " : "the bicycle he has outgrown is still there ") + there;
            }
            bug = sBsfBug;
            return sBsfWhat;
        }

        static void BsfUndo()
        {
            if (sBsfThing != null && !sBsfThing.HasBeenDestroyed)
            {
                if (sBsfSims[0].Inventory.Contains(sBsfThing)) sBsfSims[0].Inventory.RemoveByForce(sBsfThing);
                else if (sBsfSims[0].Household.SharedFamilyInventory.Inventory.Contains(sBsfThing)) sBsfSims[0].Household.SharedFamilyInventory.Inventory.RemoveByForce(sBsfThing);
                sBsfThing.Destroy();
            }
            sBsfThing = null; sBsfStore = null; sBsfSims[0] = null; sBsfWhat = null; sBsfBug = false;
            sBsfSet = false; sBsfBase = null;
        }
    }
}
