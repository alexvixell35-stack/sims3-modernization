using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros relrelatives-force, kinnews-force (docs/12399), SIMULATED. Each command: {op: "trigger"} makes test Sims in a
    // household of their own, links one of them to the active Sim as a child, asks EA's list or EA's event handlers directly, and
    // removes everything again; {op: "read"} gives the verdict line; {op: "undo"} only cleans up. Run on a save that is not kept.
    public static partial class Handlers
    {
        static void RegisterForceKinfolk()
        {
            Dispatcher.Register("relrelatives_force", ForceRelRelatives);
            Dispatcher.Register("kinnews_force", ForceKinNews);
        }

        static object ForceRelRelatives(Args a) { RequireLive(); return KfkRun(a, "relrelatives", 119571, KfkPanel); }
        static object ForceKinNews(Args a) { RequireLive(); return KfkRun(a, "kinnews", 119581, KfkNews); }

        const BindingFlags kKfkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sKfkSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sKfkLines = new Dictionary<string, string>();
        static Genealogy sKfkParent, sKfkChild;

        delegate string KfkBody(out bool control, out bool good, out bool bad);
        delegate ListenerAction KfkHandlerFn(Event e);
        delegate void KfkClearFn();

        static object KfkRun(Args a, string name, int slot, KfkBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { KfkUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sKfkLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119590) throw new McpException("setup: ts3fixes counters missing or too short");
            int w0 = c[slot], f0 = c[slot + 1], e0 = c[slot + 2];
            bool control, good, bad, on = (bool)KfkFix("ShortcutOn").Invoke(null, new object[] { name });
            string text;
            try { text = body(out control, out good, out bad); }
            finally { KfkUndo(); }
            int would = c[slot] - w0, done = c[slot + 1] - f0, errors = c[slot + 2] - e0;
            line = name + " force SIMULATED (switch " + (on ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sKfkLines[name] = line;
            res["line"] = line;
            return res;
        }

        static MethodInfo KfkFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kKfkAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        // Parent and child in the family tree, written into EA's two lists: Genealogy.AddChild would also send the birth events.
        static void KfkLink(bool link)
        {
            if (sKfkParent == null || sKfkChild == null) return;
            List<Genealogy> children = (List<Genealogy>)typeof(Genealogy).GetField("mChildren", kKfkAll).GetValue(sKfkParent);
            List<Genealogy> parents = (List<Genealogy>)typeof(Genealogy).GetField("mNaturalParents", kKfkAll).GetValue(sKfkChild);
            children.Remove(sKfkChild);
            parents.Remove(sKfkParent);
            if (link) { children.Add(sKfkChild); parents.Add(sKfkParent); }
            MethodInfo clear = typeof(Genealogy).GetMethod("ClearDerivedData", kKfkAll);
            foreach (Genealogy g in new Genealogy[] { sKfkParent, sKfkChild })
                ((KfkClearFn)Delegate.CreateDelegate(typeof(KfkClearFn), g, clear))(); // bind-ok: private instance method of a concrete class, with its target (hooked, so no Invoke)
            if (!link) sKfkParent = sKfkChild = null;
        }

        static void KfkUndo()
        {
            if (sKfkSims.Count > 0) try { PhoneService.StopAllCalls(); } catch (Exception) { }  // no call about a test Sim keeps ringing
            try { KfkLink(false); } catch (Exception) { }
            foreach (SimDescription d in sKfkSims)
            {
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sKfkSims.Clear();
        }

        // A grown-up test Sim whom the active Sim knows this well.
        static SimDescription KfkMake(Household h, LongTermRelationshipTypes ltr)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Female;
            s.GivenName = "Made" + sKfkSims.Count; s.FamilyName = "Kfk";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sKfkSims.Add(d);
            h.Add(d);
            Relationship r = Relationship.Get(Sim.ActiveActor.SimDescription, d, true);
            r.LTR.ForceChangeState(ltr);
            if (r.CurrentLTR != ltr) throw new McpException("setup: the relationship is " + r.CurrentLTR + ", not " + ltr);
            return d;
        }

        // {child of the active Sim, stranger to the family}, both acquaintances, in a household of their own.
        static SimDescription[] KfkPair()
        {
            Sim player = Sim.ActiveActor;
            if (player == null || !player.IsHuman) throw new McpException("setup: no active human Sim");
            Household h = Household.Create();
            h.Name = "Kfk";
            SimDescription kin = KfkMake(h, LongTermRelationshipTypes.Acquaintance), other = KfkMake(h, LongTermRelationshipTypes.Acquaintance);
            sKfkParent = player.SimDescription.Genealogy; sKfkChild = kin.Genealogy;
            KfkLink(true);
            if (!sKfkParent.IsBloodRelated(kin.Genealogy) || sKfkParent.IsBloodRelated(other.Genealogy)) throw new McpException("setup: the family tree of the test Sims is not as made");
            return new SimDescription[] { kin, other };
        }

        static string KfkPanel(out bool control, out bool good, out bool bad)
        {
            SimDescription[] p = KfkPair();
            HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
            if (hud == null) throw new McpException("setup: no HUD");
            Dictionary<IMiniSimDescription, IRelationship> l = hud.CurrentRelationships;
            IRelationship kin, other;
            if (!l.TryGetValue(p[0], out kin) || !l.TryGetValue(p[1], out other)) throw new McpException("setup: the panel's list lacks the test Sims");
            if (string.IsNullOrEmpty(kin.FamilialString)) throw new McpException("setup: EA has no family word for the child");
            bool kinIn = (kin.Type & RelationshipCategory.kRelative) != 0, otherIn = (other.Type & RelationshipCategory.kRelative) != 0;
            int home = 0, homeIn = 0;  // housemates stay in, as in EA
            foreach (KeyValuePair<IMiniSimDescription, IRelationship> e in l)
            {
                SimDescription sd = e.Key as SimDescription;
                if (sd == null || sd.Household != Sim.ActiveActor.Household) continue;
                home++;
                if ((e.Value.Type & RelationshipCategory.kRelative) != 0) homeIn++;
            }
            control = !otherIn && string.IsNullOrEmpty(other.FamilialString) && home == homeIn;
            good = kinIn; bad = !kinIn;
            return "child in another house listed as relative " + kinIn + ", unrelated acquaintance listed " + otherIn + ", housemates listed " + homeIn + " of " + home;
        }

        static uint KfkCalls() { return (uint)typeof(PhoneCall).GetField("sNextCallId", kKfkAll).GetValue(null); }

        // The calls that EA's handler of this event places.
        static uint KfkSend(string handler, Event e)
        {
            Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            object notes = t.GetField("sNotifications", kKfkAll).GetValue(null);
            if (notes == null) throw new McpException("setup: EA's notifications do not run");
            KfkHandlerFn f = (KfkHandlerFn)Delegate.CreateDelegate(typeof(KfkHandlerFn), notes, t.GetMethod(handler, kKfkAll)); // bind-ok: private instance method of a concrete class, with its target
            uint n = KfkCalls();
            f(e);
            return KfkCalls() - n;
        }

        static uint KfkOld(SimDescription d) { return KfkSend("OnSimGettingOld", new MiniSimDescriptionEvent(EventTypeId.kSimGettingOld, d)); }

        static uint KfkDied(SimDescription d, SimDescription.DeathType death)
        {
            typeof(SimDescription).GetField("mDeathStyle", kKfkAll).SetValue(d, death);
            return KfkSend("OnSimDied", new SimDescriptionEvent(EventTypeId.kSimDied, d));
        }

        // The whole family leaves town, as EmigrateHousehold reports it; nobody is moved. EA's handler also writes a newspaper article: taken out again.
        static uint KfkAway(Household h)
        {
            Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.News");
            object news = t.GetField("sNews", kKfkAll).GetValue(null);
            FieldInfo f = t.GetField("mCurrentEvents", kKfkAll);
            IList was = news == null ? null : (IList)f.GetValue(news);
            ArrayList old = was == null ? new ArrayList() : new ArrayList(was);
            try { return KfkSend("OnFamilyMovedAwayFromTown", new HouseholdUpdateEvent(EventTypeId.kFamilyMovedAwayFromTown, h)); }
            finally
            {
                IList now = news == null ? null : (IList)f.GetValue(news);
                for (int i = now == null ? -1 : now.Count - 1; i >= 0; i--) if (!old.Contains(now[i])) now.RemoveAt(i);
            }
        }

        static string KfkNews(out bool control, out bool good, out bool bad)
        {
            SimDescription[] p = KfkPair();
            uint old = KfkOld(p[0]), died = KfkDied(p[0], SimDescription.DeathType.OldAge), noText = KfkDied(p[0], SimDescription.DeathType.None);
            uint otherOld = KfkOld(p[1]), otherDied = KfkDied(p[1], SimDescription.DeathType.OldAge);
            Household h = p[0].Household;
            uint away = KfkAway(h);
            // a child who is also a friend: EA calls, and there is no second call
            Relationship.Get(Sim.ActiveActor.SimDescription, p[0], true).LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
            uint friendOld = KfkOld(p[0]), friendDied = KfkDied(p[0], SimDescription.DeathType.OldAge);
            uint friendAway = KfkAway(h);
            // the same family, acquaintances again and without the blood tie
            Relationship.Get(Sim.ActiveActor.SimDescription, p[0], true).LTR.ForceChangeState(LongTermRelationshipTypes.Acquaintance);
            KfkLink(false);
            uint otherAway = KfkAway(h);
            control = noText == 0 && otherOld == 0 && otherDied == 0 && otherAway == 0 && friendOld == 1 && friendDied == 1 && friendAway == 1;
            good = old == 1 && died == 1 && away == 1; bad = old == 0 && died == 0 && away == 0;
            return "calls about a child who is an acquaintance: old age " + old + ", death " + died + ", family leaves town " + away + "; unrelated acquaintance " + otherOld + ", " + otherDied + ", " + otherAway + "; child who is a friend " + friendOld + ", " + friendDied + ", " + friendAway;
        }
    }
}
