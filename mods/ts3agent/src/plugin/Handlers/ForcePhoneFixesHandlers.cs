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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Controllers;

namespace Ts3Agent
{
    // Forced repros for docs/8503 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the phone is made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForcePhoneFixes()
        {
            Dispatcher.Register("blogtravel_force", delegate (Args a) { return FpnRun(a, 0); });
            Dispatcher.Register("askcooldown_force", delegate (Args a) { return FpnRun(a, 1); });
            Dispatcher.Register("selfphotostuck_force", delegate (Args a) { return FpnRun(a, 2); });
            Dispatcher.Register("groupsrefresh_force", delegate (Args a) { return FpnRun(a, 3); });
        }

        static readonly string[] kFpnSwitch = { "blogtravel", "askcooldown", "selfphotostuck", "groupsrefresh" };
        static readonly int[] kFpnWould = { 72090, 72093, 72096, 72099 };
        const BindingFlags kFpnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpnBase;
        static bool sFpnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpnPick(params Sim[] not)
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
        static T FpnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpnMade = new List<GameObject>();
        delegate void FpnVoidFn();
        static object FpnGet(object o, Type t, string f) { return t.GetField(f, kFpnAll).GetValue(o); }
        static void FpnSet(object o, Type t, string f, object v) { t.GetField(f, kFpnAll).SetValue(o, v); }
        // With the parameters of the delegate: EA has two methods called Test, and the name alone is ambiguous.
        static Delegate FpnFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] ps = d.GetMethod("Invoke").GetParameters();
            Type[] types = new Type[ps.Length];
            for (int i = 0; i < ps.Length; i++) types[i] = ps[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFpnAll, null, types, null);
            if (f == null) throw new McpException("force step: " + t.FullName + "." + m + " with these parameters not found");
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FpnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFpnSims = new Sim[2];
        static PhoneSmart sFpnPhone;
        static bool sFpnSkill;
        static bool sFpnBug;
        static string sFpnWhat;
        delegate bool FpnTestFn(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        // An NPC who gets the Social Networking skill for the test.
        static void FpnBlogger(int n)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != sFpnSims[0] && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.SkillManager != null && !s.SkillManager.HasElement(SkillNames.SocialNetworking) && s.Household != null && !s.Household.IsActive)
                { sFpnSims[n] = s; break; }
            if (sFpnSims[n] == null) throw new McpException("no NPC without the Social Networking skill");
            sFpnSkill = true;
            if (sFpnSims[n].SkillManager.AddElement(SkillNames.SocialNetworking) == null) throw new McpException("no Social Networking skill (University Life missing?)");
        }

        static object FpnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpnUndo(); sFpnSet = true; FpnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpnSet; FpnUndo(); return r; }
            if (!sFpnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 72101) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpnBase = (int[])c.Clone(); FpnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpnWould[part];
            int would = c[ws] - sFpnBase[ws], fixd = c[ws + 1] - sFpnBase[ws + 1], err = c[ws + 2] - sFpnBase[ws + 2];
            bool bug;
            string detail = FpnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpnSwitch[part];
            switch (sw)
            {
                case "blogtravel":
                {
                    FpnBlogger(0); FpnBlogger(1);
                    break;
                }
                case "askcooldown":
                {
                    sFpnSims[0] = FpnPick();
                    sFpnPhone = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as PhoneSmart;
                    if (sFpnPhone == null) sFpnPhone = FpnObj<PhoneSmart>();
                    else sFpnMade.Add(sFpnPhone);
                    break;
                }
                case "selfphotostuck":
                {
                    sFpnSims[0] = FpnPick();
                    sFpnPhone = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as PhoneSmart;
                    if (sFpnPhone == null) sFpnPhone = FpnObj<PhoneSmart>();
                    else sFpnMade.Add(sFpnPhone);
                    break;
                }
                case "groupsrefresh":
                {
                    sFpnSims[0] = FpnPick();
                    break;
                }
            }
        }

        static void FpnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpnSwitch[part];
            switch (sw)
            {
                case "blogtravel":
                {
                    SocialNetworkingSkill home = sFpnSims[0].SkillManager.GetSkill<SocialNetworkingSkill>(SkillNames.SocialNetworking), away = sFpnSims[1].SkillManager.GetSkill<SocialNetworkingSkill>(SkillNames.SocialNetworking);
                    home.CurrentBlogType = BlogAppTypes.None;
                    away.CurrentBlogType = BlogAppTypes.Personal;  // begun on the trip
                    FieldInfo made = typeof(SocialNetworkingSkill).GetField("mBlogsCreated", kFpnAll);
                    made.SetValue(away, Enum.ToObject(made.FieldType, 1u));
                    home.MergeTravelData(away);  // as at the return
                    bool type = home.CurrentBlogType == BlogAppTypes.Personal, kinds = Convert.ToUInt32(made.GetValue(home)) == 1u;
                    sFpnBug = !type || !kinds;
                    sFpnWhat = "a blog begun on a trip is there at home " + type + ", its type counts for the set " + kinds;
                    break;
                }
                case "askcooldown":
                {
                    Type t = typeof(Phone.AskFollowersForMoreDonations).GetNestedType("Definition", kFpnAll);
                    object d = typeof(Phone.AskFollowersForMoreDonations).GetField("Singleton", kFpnAll).GetValue(null);
                    FieldInfo at = t.GetField("mTicksUntilReuse", kFpnAll);
                    Dictionary<ulong, long> own = FpnOwnWaits();
                    ulong id = sFpnSims[0].SimDescription.SimDescriptionId;
                    own.Remove(id);
                    at.SetValue(d, SimClock.CurrentTicks + SimClock.ConvertToTicks(1f, TimeUnit.Hours));  // another Sim has just asked
                    GreyedOutTooltipCallback tip = null;
                    ((FpnTestFn)FpnFn(typeof(FpnTestFn), d, t, "Test"))(sFpnSims[0], sFpnPhone, false, ref tip);
                    bool other = (long)at.GetValue(d) > SimClock.CurrentTicks;
                    // his own wait from another save with a later clock: three days, far more than EA's longest wait
                    long far = SimClock.CurrentTicks + SimClock.ConvertToTicks(72f, TimeUnit.Hours);
                    bool old;
                    try
                    {
                        own[id] = far; at.SetValue(d, far);
                        ((FpnTestFn)FpnFn(typeof(FpnTestFn), d, t, "Test"))(sFpnSims[0], sFpnPhone, false, ref tip);
                        old = (long)at.GetValue(d) > SimClock.CurrentTicks;
                    }
                    finally { own.Remove(id); at.SetValue(d, 0L); }
                    sFpnBug = other || old;
                    sFpnWhat = "a Sim who has not asked must wait because another one has " + other + ", he must wait for a time left over from another save " + old;
                    break;
                }
                case "selfphotostuck":
                {
                    sFpnPhone.PhotoType = SmartphoneSelfPortraitPhotoTypes.Solo;
                    sFpnPhone.PhotoPoseIndex = 1;
                    sFpnPhone.MakeSelfPhoto(sFpnSims[0], null);  // EA takes no picture of an NPC
                    break;
                }
                case "groupsrefresh":
                {
                    FieldInfo last = typeof(SmartphoneModel).GetField("mLastTicks_MeetOtherMembers_GotNewSims", kFpnAll);
                    SmartphoneModel m = (SmartphoneModel)Activator.CreateInstance(typeof(SmartphoneModel), true);
                    m.UpdateSimsToShow(sFpnSims[0]);
                    sFpnBug = (long)last.GetValue(null) == 0L;
                    sFpnWhat = "the app forgets when it chose the members it shows " + sFpnBug;
                    break;
                }
            }
        }

        // ts3fixes' list of who has asked for donations, and until when he waits
        static Dictionary<ulong, long> FpnOwnWaits()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t != null ? t.GetField("sPhnMoneyUntil", kFpnAll) : null;
                if (f != null) return (Dictionary<ulong, long>)f.GetValue(null);
            }
            throw new McpException("askcooldown_force: ts3fixes without askcooldown");
        }

        static string FpnRead(int part, out bool bug)
        {
            if (kFpnSwitch[part] == "selfphotostuck")
            {
                sFpnBug = sFpnPhone.PhotoPoseIndex != -1;
                sFpnWhat = "with no picture taken the pose stays set and the Sim waits on " + sFpnBug;
            }
            bug = sFpnBug;
            return sFpnWhat;
        }

        static void FpnUndo()
        {
            foreach (Sim s in sFpnSims) if (sFpnSkill && s != null && !s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.SocialNetworking);
            foreach (GameObject g in sFpnMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFpnMade.Clear();
            FieldInfo shown = typeof(SmartphoneModel).GetField("mLastTicks_MeetOtherMembers_GotNewSims", kFpnAll);
            if (shown != null) shown.SetValue(null, 0L);
            sFpnSims[0] = null; sFpnSims[1] = null; sFpnPhone = null; sFpnSkill = false; sFpnWhat = null; sFpnBug = false;
            sFpnSet = false; sFpnBase = null;
        }
    }
}
