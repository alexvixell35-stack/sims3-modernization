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
            Dispatcher.Register("boardinggifts_force", delegate (Args a) { return BsfqRun(a, 0); });
            Dispatcher.Register("inventoryrefused_force", delegate (Args a) { return BsfqRun(a, 1); });
            Dispatcher.Register("scavengeragain_force", delegate (Args a) { return BsfqRun(a, 2); });
        }

        static readonly string[] kBsfqSwitch = { "boardinggifts", "inventoryrefused", "scavengeragain" };
        static readonly int[] kBsfqWould = { 74060, 74063, 74069 };
        const BindingFlags kBsfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sBsfqBase;
        static bool sBsfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim BsfqPick(params Sim[] not)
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
        static T BsfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sBsfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T BsfqNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sBsfqMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sBsfqMade = new List<GameObject>();
        delegate void BsfqVoidFn();
        static object BsfqGet(object o, Type t, string f) { return t.GetField(f, kBsfqAll).GetValue(o); }
        static void BsfqSet(object o, Type t, string f, object v) { t.GetField(f, kBsfqAll).SetValue(o, v); }
        static Delegate BsfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kBsfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance BsfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kBsfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sBsfqSims = new Sim[1];
        static BoardingSchool.BoardingSchoolInfo sBsfqStore;
        static IGameObject sBsfqThing;
        static bool sBsfqBug;
        static string sBsfqWhat;
        delegate ScavengerManager BsfqFindFn(Sim s);

        static object BsfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kBsfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { BsfqUndo(); sBsfqSet = true; BsfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sBsfqSet; BsfqUndo(); return r; }
            if (!sBsfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sBsfqBase = (int[])c.Clone(); BsfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sBsfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kBsfqWould[part];
            int would = c[ws] - sBsfqBase[ws], fixd = c[ws + 1] - sBsfqBase[ws + 1], err = c[ws + 2] - sBsfqBase[ws + 2];
            bool bug;
            string detail = BsfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void BsfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kBsfqSwitch[part];
            switch (sw)
            {
                case "boardinggifts":
                {
                    sBsfqSims[0] = BsfqPick();
                    Sim s = sBsfqSims[0];
                    if (s.Inventory.IsEmpty)
                    {
                        IGameObject phone = GlobalFunctions.CreateObjectOutOfWorld("PhoneCell");
                        s.Inventory.TryToAdd(phone);
                    }
                    sBsfqStore = new BoardingSchool.BoardingSchoolInfo(s.SimDescription, (BoardingSchool.BoardingSchoolData)null);
                    BsfqSet(sBsfqStore, typeof(BoardingSchool.BoardingSchoolInfo), "mSkillsGained", new List<SkillNames>(new SkillNames[] { SkillNames.Guitar }));
                    sBsfqStore.RemoveInventoryItems();  // what EA does when the student leaves
                    break;
                }
                case "inventoryrefused":
                {
                    sBsfqSims[0] = BsfqPick();
                    sBsfqThing = GlobalFunctions.CreateObjectOutOfWorld("BicycleChildStreet");
                    if (sBsfqThing == null || sBsfqSims[0].Inventory.CanAdd(sBsfqThing)) throw new McpException("inventoryrefused_force: the bicycle is not refused");
                    break;
                }
                case "scavengeragain":
                {
                    sBsfqSims[0] = PlumbBob.SelectedActor;
                    if (sBsfqSims[0] == null) throw new McpException("scavengeragain_force: no selected Sim");
                    break;
                }
            }
        }

        static void BsfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kBsfqSwitch[part];
            switch (sw)
            {
                case "boardinggifts":
                {
                    Sim s = sBsfqSims[0];
                    List<IGameObject> gifts = sBsfqStore.GetGraduationObjects();  // the lines of BoardingSchool.RemoveCommon
                    foreach (IGameObject g in gifts) { s.Inventory.TryToAdd(g); sBsfqThing = g; }
                    sBsfqStore.OnRemovedFromSchool();
                    break;
                }
                case "inventoryrefused":
                {
                    List<InventoryItem> l = new List<InventoryItem>();
                    l.Add(new InventoryItem(sBsfqThing, 0u));
                    sBsfqSims[0].Inventory.RestoreInventoryFromList(l);
                    break;
                }
                case "scavengeragain":
                {
                    Sim s = sBsfqSims[0];
                    FieldInfo age = typeof(SimDescription).GetField("mSimFlags", kBsfqAll) ?? typeof(SimDescription).BaseType.GetField("mSimFlags", kBsfqAll);
                    object was = age.GetValue(s.SimDescription);
                    Type t = typeof(ScavengerManager);
                    try
                    {
                        age.SetValue(s.SimDescription, (CASAgeGenderFlags)was | CASAgeGenderFlags.Child);  // a child for these few lines; nothing waits here
                        ScavengerManager.AddSimToManager(s);
                        ScavengerManager m = ((BsfqFindFn)BsfqFn(typeof(BsfqFindFn), null, t, "GetScavengerManagerForSim"))(s);
                        s.RemoveAlarm((AlarmHandle)BsfqGet(m, t, "mScavengerHuntAlarm"));  // the old Sim object is gone, and his alarm with it
                        ScavengerManager.AddSimToManager(s);  // he is back
                        sBsfqBug = AlarmManager.Global.GetTimeLeft((AlarmHandle)BsfqGet(m, t, "mScavengerHuntAlarm"), TimeUnit.Hours) <= 0f;
                        sBsfqWhat = "a child who came back gets a next scavenger hunt " + !sBsfqBug;
                        ScavengerManager.RemoveSimFromManager(s);
                    }
                    finally { age.SetValue(s.SimDescription, was); }
                    break;
                }
            }
        }

        static string BsfqRead(int part, out bool bug)
        {
            string sw = kBsfqSwitch[part];
            if (sw != "scavengeragain")
            {
                bool there = sBsfqThing != null && !sBsfqThing.HasBeenDestroyed && (sBsfqSims[0].Inventory.Contains(sBsfqThing) || sBsfqSims[0].Household.SharedFamilyInventory.Inventory.Contains(sBsfqThing));
                sBsfqBug = !there;
                sBsfqWhat = (sw == "boardinggifts" ? "the guitar he earned is still his " : "the bicycle he has outgrown is still there ") + there;
            }
            bug = sBsfqBug;
            return sBsfqWhat;
        }

        static void BsfqUndo()
        {
            if (sBsfqThing != null && !sBsfqThing.HasBeenDestroyed)
            {
                if (sBsfqSims[0].Inventory.Contains(sBsfqThing)) sBsfqSims[0].Inventory.RemoveByForce(sBsfqThing);
                else if (sBsfqSims[0].Household.SharedFamilyInventory.Inventory.Contains(sBsfqThing)) sBsfqSims[0].Household.SharedFamilyInventory.Inventory.RemoveByForce(sBsfqThing);
                sBsfqThing.Destroy();
            }
            sBsfqThing = null; sBsfqStore = null; sBsfqSims[0] = null; sBsfqWhat = null; sBsfqBug = false;
            sBsfqSet = false; sBsfqBase = null;
        }
    }
}
