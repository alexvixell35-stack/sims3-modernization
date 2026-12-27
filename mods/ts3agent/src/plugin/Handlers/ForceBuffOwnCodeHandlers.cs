using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12567. Each op is one step and puts everything back before it ends.
    // slobnotdisgusted_force: EA's AddElement gives the Disgusted moodlet (vomit pile). run = a Sim with the Slob trait (a hidden one for
    //   the length of the call when nobody has it), control = a Sim without it, who takes the moodlet in both arms.
    // newlywedpining_force: a real couple of the town counts as just married for the length of the call and has the My Love moodlet;
    //   EA's own SimUpdate.CheckForLover is called for one of them. run = he plays the reaction, control = married long ago, nothing.
    //   hold / held: for newlywedpining-saveload, see FboHold.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFboSlob = 120576, kFboWed = 120579;

        static void RegisterForceBuffOwnCode()
        {
            Dispatcher.Register("slobnotdisgusted_force", ForceSlobnotdisgusted);
            Dispatcher.Register("newlywedpining_force", ForceNewlywedpining);
        }

        static object ForceSlobnotdisgusted(Args a)
        {
            RequireLive();
            return FboRun(a, "slobnotdisgusted", "SlobnotdisgustedCheck", kFboSlob);
        }

        static object ForceNewlywedpining(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "hold" || op == "held") return FboHold(op == "hold");
            return FboRun(a, "newlywedpining", "NewlywedpiningCheck", kFboWed);
        }

        static object FboRun(Args a, string sw, string check, int slot)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFboWed + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            MethodInfo m = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) m = t.GetMethod(check, BindingFlags.Static | BindingFlags.Public);
            }
            if (m == null) throw new McpException("setup: Ts3Fixes.Fixes." + check + " not found");
            bool control = op == "control", bug, right;
            int would = c[slot], fix = c[slot + 1], err = c[slot + 2];
            m.Invoke(null, new object[] { "apply" });  // the switch was set a moment ago; the moodlet table follows it only at start and at a world load
            if (control) { would = c[slot]; fix = c[slot + 1]; }
            string what = slot == kFboSlob ? FboSlob(control, out bug, out right) : FboWed(control, out bug, out right);
            would = c[slot] - would; fix = c[slot + 1] - fix; err = c[slot + 2] - err;
            bool on = ModOn(sw) == true;
            string tail = what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            Dictionary<string, object> r = Util.Obj();
            if (control) r["line"] = sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == 1 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        static bool FboFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsEP11Bot && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost
                && s.BuffManager != null && s.TraitManager != null;
        }

        // ---- slobnotdisgusted ----
        static string FboSlob(bool control, out bool bug, out bool right)
        {
            Sim sim = null;
            bool lent = false, got;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (!FboFree(s) || s.BuffManager.HasElement(BuffNames.Disgusted) || s.TraitManager.HasElement(TraitNames.Slob) == control) continue;
                sim = s;
                break;
            }
            if (sim == null && !control)
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (!FboFree(s) || s.BuffManager.HasElement(BuffNames.Disgusted) || !s.TraitManager.AddHiddenElement(TraitNames.Slob)) continue;
                    if (!s.TraitManager.HasElement(TraitNames.Slob)) continue;
                    sim = s;
                    lent = true;
                    break;
                }
            if (sim == null) throw new McpException("setup: no adult " + (control ? "without" : "with") + " the Slob trait and without the moodlet");
            try
            {
                sim.BuffManager.AddElement(BuffNames.Disgusted, Origin.FromVomitPile);
                got = sim.BuffManager.HasElement(BuffNames.Disgusted);
            }
            finally
            {
                sim.BuffManager.RemoveElement(BuffNames.Disgusted);
                if (lent) sim.TraitManager.RemoveElement(TraitNames.Slob);
            }
            bug = got; right = got == control;
            return (control ? "Sim without the Slob trait" : "slob") + " at a vomit pile: disgusted " + got;
        }

        // ---- newlywedpining ----
        static string FboWed(bool control, out bool bug, out bool right)
        {
            Sim one = null, two = null;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (!FboFree(s) || s.SimDescription.Partner == null) continue;
                Sim p = s.SimDescription.Partner.CreatedSim;
                Relationship q = p == null || !FboFree(p) ? null : Relationship.Get(s, p, false);
                if (q == null || q.LTR.CurrentLTR != LongTermRelationshipTypes.Spouse || q.LTR.Liking <= 0f) continue;
                one = s; two = p;
                break;
            }
            if (one == null) throw new McpException("setup: no married couple in the world whose liking is above 0");
            Relationship r = Relationship.Get(one, two, false);
            object married = FdtGet(r, typeof(Relationship), "mMarriedInGame"), since = FdtGet(r.LTR, typeof(LongTermRelationship), "mWhenStateStarted");
            SimUpdate update = ((ObjectGuid)FdtGet(one, typeof(Sim), "mSimUpdateId")).ObjectFromId<SimUpdate>();
            MethodInfo look = typeof(SimUpdate).GetMethod("CheckForLover", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (update == null || look == null) throw new McpException("setup: SimUpdate or its CheckForLover not found");
            bool there, found, played;
            try
            {
                FdtSet(r, typeof(Relationship), "mMarriedInGame", true);
                FdtSet(r.LTR, typeof(LongTermRelationship), "mWhenStateStarted", control ? SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 10f) : SimClock.CurrentTime());
                one.BuffManager.RemoveElement(BuffNames.MyLove);
                // EA's delay of the first appearance is skipped with the private AddBuff
                FboAdd(one.BuffManager, BuffNames.MyLove, Origin.FromLover);
                there = one.BuffManager.HasElement(BuffNames.MyLove);
                object[] args = { two, r, false };
                found = (bool)look.Invoke(update, args);
                played = (bool)args[2];
            }
            finally
            {
                FdtSet(r, typeof(Relationship), "mMarriedInGame", married);
                FdtSet(r.LTR, typeof(LongTermRelationship), "mWhenStateStarted", since);
                one.BuffManager.RemoveElement(BuffNames.MyLove);
            }
            bug = there && found && !played;
            right = there && (control ? !found && !played : found && played);
            return (control ? "married 10 days ago" : "just married") + ", moodlet there " + there + ", lover seen " + found + ", reaction played " + played;
        }

        // For the save test, game paused: hold = one of a couple has My Love with his lover, another Sim is disgusted; both ops count
        // these moodlets in the world and look whether each has its table entry, a sane effect and a place in the mood.
        static object FboHold(bool give)
        {
            RequireLive();
            if (give)
            {
                Sim one = null, other = null;
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (!FboFree(s)) continue;
                    SimDescription p = s.SimDescription.Partner;
                    if (one == null && p != null && p.CreatedSim != null) one = s;
                    else if (other == null && !s.TraitManager.HasElement(TraitNames.Slob)) other = s;
                }
                if (one == null || other == null) throw new McpException("setup: no couple, or nobody without the Slob trait, in the world");
                one.BuffManager.RemoveElement(BuffNames.MyLove);
                FboAdd(one.BuffManager, BuffNames.MyLove, Origin.FromLover);
                BuffMyLove.BuffInstanceMyLove love = one.BuffManager.GetElement(BuffNames.MyLove) as BuffMyLove.BuffInstanceMyLove;
                if (love != null) love.Lover = one.SimDescription.Partner.CreatedSim;
                other.BuffManager.AddElementPaused(BuffNames.Disgusted, Origin.FromVomitPile);
            }
            int loves = 0, lovers = 0, disgusted = 0, wrong = 0;
            BuffInstance entry;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.BuffManager == null) continue;
                foreach (BuffNames n in new BuffNames[] { BuffNames.MyLove, BuffNames.Disgusted })
                {
                    BuffInstance b = s.BuffManager.GetElement(n);
                    if (b == null) continue;
                    if (n == BuffNames.Disgusted) disgusted++;
                    else
                    {
                        loves++;
                        BuffMyLove.BuffInstanceMyLove love = b as BuffMyLove.BuffInstanceMyLove;
                        if (love != null && love.Lover != null && love.Lover == (s.SimDescription.Partner == null ? null : s.SimDescription.Partner.CreatedSim)) lovers++;
                    }
                    if (!BuffManager.BuffDictionary.TryGetValue((ulong)n, out entry) || b.mBuff != entry.mBuff || b.EffectValue == 0 || string.IsNullOrEmpty(b.BuffName)) wrong++;
                }
            }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "moodlets " + (give ? "given" : "found") + ": my love " + loves + " (with lover " + lovers + "), disgusted " + disgusted + ", broken " + wrong
                + ", table " + BuffManager.BuffDictionary[(ulong)BuffNames.MyLove].mBuff.GetType().Name;
            return r;
        }

        static void FboAdd(BuffManager buffs, BuffNames name, Origin origin)
        {
            foreach (MethodInfo m in typeof(BuffManager).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                ParameterInfo[] p = m.GetParameters();
                if (m.Name != "AddBuff" || p.Length != 7 || p[0].ParameterType != typeof(BuffNames)) continue;
                m.Invoke(buffs, new object[] { name, int.MaxValue, float.MaxValue, false, MoodAxis.None, origin, false });
                return;
            }
            throw new McpException("setup: BuffManager.AddBuff not found");
        }
    }
}
