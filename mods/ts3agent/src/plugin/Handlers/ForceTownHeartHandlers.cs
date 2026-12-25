using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12398 (one agent step per switch; ops trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas of the trigger).
    // SIMULATED: trigger prepares the Sims, calls the one method and puts everything back in the same command. Nobody walks, no phone rings.
    public static partial class Handlers
    {
        static void RegisterForceTownHeart()
        {
            Dispatcher.Register("loveletterbars_force", delegate (Args a) { return FthrRun(a, 0); });
            Dispatcher.Register("datecallvenue_force", delegate (Args a) { return FthrRun(a, 1); });
            Dispatcher.Register("weddinggiftdead_force", delegate (Args a) { return FthrRun(a, 2); });
        }

        static readonly string[] kFthrSwitch = { "loveletterbars", "datecallvenue", "weddinggiftdead" };
        static readonly int[] kFthrWould = { 119531, 119534, 119537 };
        const BindingFlags kFthrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static string sFthrLine;
        static bool sFthrBad, sFthrControl;
        static int sFthrPart = -1, sFthrWould, sFthrFixed, sFthrErr;
        delegate void FthrVoidFn();
        delegate bool FthrCallFn(AttractionDateCall c);
        delegate List<ulong> FthrListFn();

        static FieldInfo FthrField(Type t, string n)
        {
            FieldInfo f = t.GetField(n, kFthrAll);
            if (f == null) throw new McpException("setup: " + t.Name + "." + n + " not found");
            return f;
        }

        static Delegate FthrOwn(Type fn, object target, string n)
        {
            MethodInfo m = target.GetType().GetMethod(n, kFthrAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("setup: " + n + " not found");
            return Delegate.CreateDelegate(fn, target, m);  // bind-ok: concrete methods of EA's classes
        }

        // A public static method of TownHeart.cs (the agent has no reference to ts3fixes).
        static Delegate FthrOurs(string n, Type fn)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(n, BindingFlags.Static | BindingFlags.Public);
                if (m != null) return Delegate.CreateDelegate(fn, m);  // bind-ok: public static methods of ours
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + n + " not found (ts3fixes not loaded, or an older package)");
        }

        // Adults of town nobody plays, and not related to or partnered with the given Sim.
        static List<Sim> FthrTown(SimDescription not)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s.HasBeenDestroyed || s.IsSelectable || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsDead || s.SimDescription.IsEP11Bot || s.Service != null || s.Autonomy == null
                    || s.Household == null || s.Household.IsSpecialHousehold || s.SimDescription == not || not != null && (s.SimDescription == not.Partner || s.Household == not.Household)) continue;
                l.Add(s);
            }
            return l;
        }

        // One alarm of an admirer at the luck of 100 %: how many letters came.
        static int FthrLetter(Sim played, Sim writer, Sims3.Gameplay.Core.Mailbox box)
        {
            Relationship r = Relationship.Get(played.SimDescription, writer.SimDescription, true);
            AttractionNPCBehaviorController was = r.AttractionNPCController;
            AttractionNPCBehaviorController ctrl = new AttractionNPCBehaviorController(r);
            r.AttractionNPCController = ctrl;
            try
            {
                List<LoveLetter> before = box.Inventory.FindAll<LoveLetter>(false);
                ((FthrVoidFn)FthrOwn(typeof(FthrVoidFn), ctrl, "AttractionLoveLetterAlarm"))();
                if ((AlarmHandle)FthrField(typeof(AttractionNPCBehaviorController), "mLoveLetterAlarmHandle").GetValue(ctrl) == AlarmHandle.kInvalidHandle) throw new McpException("setup: EA ended the admiration, or no alarm for tomorrow was set");
                int n = 0;
                foreach (LoveLetter l in box.Inventory.FindAll<LoveLetter>(false))
                    if (!before.Contains(l)) { n++; box.Inventory.TryToRemove(l); l.Destroy(); }
                return n;
            }
            finally { ctrl.Dispose(); r.AttractionNPCController = was; }
        }

        static void FthrLetters()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("setup: Seasons is not installed");
            Sim played = Sim.ActiveActor;
            Sims3.Gameplay.Core.Mailbox box = played == null || played.LotHome == null ? null : played.LotHome.FindMailbox();
            if (box == null) throw new McpException("setup: the played Sim has no mailbox");
            ActionData row = ActionData.Get("Write Love Letter");
            List<TraitNames> bars = row == null ? null : row.ActorTraitsRestrictWhenAutonomous;
            if (bars == null || bars.Count == 0) throw new McpException("setup: EA's row bars nobody");
            Sim writer = null;
            foreach (Sim s in FthrTown(played.SimDescription))
            {
                bool barred = false;
                foreach (TraitNames t in bars) barred |= s.HasTrait(t);
                if (!barred) { writer = s; break; }
            }
            if (writer == null) throw new McpException("setup: no townsperson for a writer");
            FieldInfo max = FthrField(typeof(AttractionNPCBehaviorController), "kAttractionGiftLetterMaxChancePerDay"), ends = FthrField(typeof(AttractionNPCBehaviorController), "kAttractionLTRThresholds");
            object wasMax = max.GetValue(null), wasEnds = ends.GetValue(null);
            // SIMULATED: the trait stands in his list for the one call; EA's AddElement refuses it without a word (full slots, or a trait that is not a hidden one)
            FieldInfo own = FthrField(typeof(TraitManager), "mValues");
            System.Collections.IDictionary traits = own.GetValue(writer.TraitManager) as System.Collections.IDictionary;
            Trait data = TraitManager.GetTraitFromDictionary(bars[0]);
            if (traits == null || data == null) throw new McpException("setup: the list of traits or the trait was not found");
            bool added = false;
            int plain, held;
            try
            {
                // SIMULATED: EA's chance is raised so that every alarm brings a letter whatever the liking
                max.SetValue(null, 1000000f);
                ends.SetValue(null, new float[] { -1000f, 100f });
                plain = FthrLetter(played, writer, box);
                traits.Add((ulong)bars[0], data);
                added = true;
                if (!writer.HasTrait(bars[0])) throw new McpException("setup: the writer cannot get the trait " + bars[0]);
                held = FthrLetter(played, writer, box);
            }
            finally
            {
                max.SetValue(null, wasMax);
                ends.SetValue(null, wasEnds);
                if (added) traits.Remove((ulong)bars[0]);
            }
            sFthrControl = plain == 1;
            sFthrBad = held > 0;
            sFthrLine = "letters of one admirer: without a barred trait " + plain + ", with " + bars[0] + " " + held;
        }

        static void FthrVenues()
        {
            Sim played = Sim.ActiveActor;
            if (played == null) throw new McpException("setup: nobody is played");
            List<Sim> town = FthrTown(played.SimDescription);
            if (town.Count == 0) throw new McpException("setup: no townsperson for a caller");
            Sim caller = town[0];
            Lot liked = null, other = null;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
            {
                if (l.LotType != LotType.Commercial || l.IsDivingLot) continue;
                if (liked == null) liked = l; else { other = l; break; }
            }
            if (other == null) throw new McpException("setup: fewer than two community lots");
            FieldInfo lot = FthrField(typeof(AttractionDateCall), "mDateLot"), text = FthrField(typeof(AttractionDateCall), "mDialogText");
            FthrCallFn ask = (FthrCallFn)FthrOurs("ThrVenue", typeof(FthrCallFn));
            Dictionary<IMetaObject, bool> was = caller.Autonomy.PreferredVenues;
            Lot plain, got;
            bool said;
            try
            {
                // SIMULATED: EA's draw fell on the other lot; the question itself is not shown
                caller.Autonomy.PreferredVenues = new Dictionary<IMetaObject, bool>();
                AttractionDateCall a = new AttractionDateCall("old", played, caller.SimDescription, other, null);
                ask(a);
                plain = (Lot)lot.GetValue(a);
                caller.Autonomy.PreferredVenues[liked] = true;
                AttractionDateCall b = new AttractionDateCall("old", played, caller.SimDescription, other, null);
                ask(b);
                got = (Lot)lot.GetValue(b);
                said = (string)text.GetValue(b) != "old";
            }
            finally { caller.Autonomy.PreferredVenues = was; }
            sFthrControl = plain == other;
            sFthrBad = got != liked || !said;
            sFthrLine = "caller who likes one place: the call names " + (got == liked ? "that place" : "another place") + ", text written anew " + said + "; caller who likes none keeps EA's draw " + (plain == other);
        }

        static void FthrGifts()
        {
            Sim one = null;
            foreach (Sim s in FthrTown(null)) if (s.Partner != null && s.IsHuman) { one = s; break; }
            if (one == null) throw new McpException("setup: no couple in town");
            List<Sim> friends = new List<Sim>();
            foreach (Sim s in FthrTown(one.SimDescription)) if (s.Partner == null || s.SimDescription.Partner != one.SimDescription) { friends.Add(s); if (friends.Count == 2) break; }
            if (friends.Count < 2) throw new McpException("setup: fewer than two townspeople for friends");
            SimDescription dead = friends[0].SimDescription, alive = friends[1].SimDescription;
            FieldInfo liking = FthrField(typeof(LongTermRelationship), "mLiking"), death = FthrField(typeof(SimDescription), "mDeathStyle");
            Relationship rd = Relationship.Get(one.SimDescription, dead, true), ra = Relationship.Get(one.SimDescription, alive, true);
            object wasD = liking.GetValue(rd.LTR), wasA = liking.GetValue(ra.LTR), wasDeath = death.GetValue(dead);
            List<ulong> given = new List<ulong>();  // everybody else has given already, or the day's number could be full
            foreach (SimDescription half in new SimDescription[] { one.SimDescription, one.SimDescription.Partner })
                foreach (Relationship r in Relationship.Get(half))
                {
                    SimDescription o = r.GetOtherSimDescription(half);
                    if (o != dead && o != alive) given.Add(o.SimDescriptionId);
                }
            BuffJustMarried.BuffInstanceJustMarried buff = new BuffJustMarried.BuffInstanceJustMarried();
            FthrField(buff.GetType(), "mTargetSimID").SetValue(buff, one.SimDescription.SimDescriptionId);
            FthrField(buff.GetType(), "mSimsWhoHaveGivenGifts").SetValue(buff, given);
            List<ulong> got;
            try
            {
                // SIMULATED: the friend is dead for this one call
                liking.SetValue(rd.LTR, 100f);
                liking.SetValue(ra.LTR, 100f);
                death.SetValue(dead, SimDescription.DeathType.OldAge);
                got = ((FthrListFn)FthrOwn(typeof(FthrListFn), buff, "PickSimsToGiveGifts"))();
            }
            finally
            {
                death.SetValue(dead, wasDeath);
                liking.SetValue(rd.LTR, wasD);
                liking.SetValue(ra.LTR, wasA);
            }
            if (got == null) throw new McpException("setup: EA's list of givers is missing");
            sFthrControl = got.Contains(alive.SimDescriptionId);
            sFthrBad = got.Contains(dead.SimDescriptionId);
            sFthrLine = "givers of the day: a dead friend " + sFthrBad + ", a living friend " + sFthrControl;
        }

        static object FthrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFthrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFthrLine != null; sFthrLine = null; sFthrPart = -1; return r; }  // the trigger has put everything back
            int ws = kFthrWould[part];
            if (op == "trigger")
            {
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 119539) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
                sFthrLine = null; sFthrBad = false; sFthrControl = false; sFthrPart = part;
                int would = c[ws], fixd = c[ws + 1], err = c[ws + 2];
                if (part == 0) FthrLetters(); else if (part == 1) FthrVenues(); else FthrGifts();
                sFthrWould = c[ws] - would; sFthrFixed = c[ws + 1] - fixd; sFthrErr = c[ws + 2] - err;
                r["line"] = sFthrLine;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op trigger|read|undo");
            if (sFthrLine == null || sFthrPart != part) throw new McpException(sw + "_force: run op trigger before read");
            bool? on = ModOn(sw);
            string verdict = sFthrErr > 0 || !sFthrControl ? "NOBUG" : sFthrWould > 0 && sFthrFixed == 0 && sFthrBad ? "BROKEN" : sFthrFixed > 0 && sFthrWould == 0 && !sFthrBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFthrLine + "; " + (sFthrControl ? "control ok" : "control failed") + "; would " + sFthrWould + ", fixed " + sFthrFixed + ", errors " + sFthrErr + "; verdict: " + verdict;
            r["would"] = sFthrWould; r["fixed"] = sFthrFixed; r["errors"] = sFthrErr;
            return r;
        }
    }
}
