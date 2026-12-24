using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Sculptures and the sculpting station (docs/8200). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   sculptopppay        [69000-69002] an opportunity pays for every sculpture handed in, not only for objects of class Sculpture
    //   sculptfinishedkeep  [69003-69005] a sculpture is still finished after a trip, the library or the bin
    //   icemeltkeep         [69006-69008] an ice sculpture that was melting goes on melting after a trip
    //   sculptstuckdone     [69009-69011] a sculpture cut off in the last seconds is finished instead of blocking the station
    //   sculptclockreset    [69012-69014] a new sculpture starts with its own first stage, not the rest of a scrapped one
    //   npcsculptsell       [69015-69017] an NPC sells the finished sculpture on a community station, as painters do at an easel
    public static partial class Fixes
    {
        const int kHscPay = 69000, kHscFin = 69003, kHscMelt = 69006, kHscStuck = 69009, kHscClock = 69012, kHscSell = 69015;
        const int kHscNone = -1, kHscUntouched = 0, kHscGone = 4;  // SculptingStation.SculptureState
        const BindingFlags kHscAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HscDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HscTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HscDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HscHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sHscPay = typeof(OpportunitiesVariableRewardFunctions).GetField("kSculptureValueMultiplier", kHscAll);
        static readonly FieldInfo sHscState = typeof(SculptingStation).GetField("mCurState", kHscAll), sHscTime = typeof(SculptingStation).GetField("mSculptTimeRemaining", kHscAll);
        static readonly FieldInfo sHscMelting = typeof(SculptureComponent).GetField("mMeltingAlarm", kHscAll), sHscMeltHours = typeof(SculptureComponent).GetField("kIceMeltToBlock", kHscAll);
        static readonly MethodInfo sHscAdvance = typeof(SculptureComponent).GetMethod("AdvanceMeltStage", kHscAll), sHscStage = typeof(SculptingStation).GetMethod("TimePerStage", kHscAll);
        static readonly Type sHscSellType = typeof(SculptingStation).GetNestedType("Sell", kHscAll);
        static readonly Type sHscReset = typeof(GameObject).GetNestedType("ResetInformation", kHscAll);
        static readonly uint sHscKeyDone = ResourceUtils.HashString32("ts3fixes.SculptureComponent.IsFinished"), sHscKeyMelts = ResourceUtils.HashString32("ts3fixes.SculptureComponent.Melts");
        delegate float HscFloatFn();
        static List<IGameObject> sHscHanded;  // the last list EA collected for a hand-in, and what it was worth then
        static int sHscWorth;

        // From Apply, before EA's start-up binds the variable rewards to delegates (RewardsManager); from ApplyTuned the hook is refused as "already
        // compiled". The tuning is not read yet, and need not be: RewardHook acts only on a list CollectHook has noted, and that one goes in from ApplySculpture.
        static void ApplySculptureReward()
        {
            Patch(typeof(OpportunitiesVariableRewardFunctions), "CalculateSculptureReward", new Type[] { typeof(List<IGameObject>) }, typeof(HscPayHook), "RewardHook", "RewardOrig");
        }

        static void ApplySculpture()
        {
            if (ShortcutOn("sculptopppay") && HscHave("sculptopppay", sHscPay, "OpportunitiesVariableRewardFunctions.kSculptureValueMultiplier"))
                Patch(typeof(Opportunity), "RemoveTurnInObjectsFromInventory", Type.EmptyTypes, typeof(HscPayHook), "CollectHook", "CollectOrig");
            bool fin = ShortcutOn("sculptfinishedkeep") && HscHave("sculptfinishedkeep", sHscState, "SculptingStation.mCurState");
            bool melt = ShortcutOn("icemeltkeep") && HscHave("icemeltkeep", sHscMelting, "SculptureComponent.mMeltingAlarm") && HscHave("icemeltkeep", sHscMeltHours, "SculptureComponent.kIceMeltToBlock")
                && HscHave("icemeltkeep", sHscAdvance, "SculptureComponent.AdvanceMeltStage");
            if (fin || melt)  // for sculptfinishedkeep
            {
                Patch(typeof(SculptureComponent), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(HscKeepHook), "ExportHook", "ExportOrig");
                Patch(typeof(SculptureComponent), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(HscKeepHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("sculptfinishedkeep") && fin)
            {
                Patch(typeof(SculptureComponent), "IsViewable", new Type[] { typeof(Sim) }, typeof(HscViewHook), "ViewHook", "ViewOrig");
                Patch(typeof(SculptingStation), "OnHandToolChildSlotted", new Type[] { typeof(IGameObject), typeof(Slot) }, typeof(HscViewHook), "SlottedHook", "SlottedOrig");
            }
            bool stuck = ShortcutOn("sculptstuckdone") && HscHave("sculptstuckdone", sHscState, "SculptingStation.mCurState") && HscHave("sculptstuckdone", sHscReset, "GameObject+ResetInformation");
            if (ShortcutOn("sculptstuckdone") && stuck)
                Patch(typeof(SculptingStation), "DoReset", new Type[] { sHscReset }, typeof(HscStuckHook), "ResetHook", "ResetOrig");
            if (fin || stuck)
            {
                World.OnWorldLoadFinishedEventHandler -= HscWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += HscWorldLoaded;
            }
            if (ShortcutOn("sculptclockreset") && HscHave("sculptclockreset", sHscTime, "SculptingStation.mSculptTimeRemaining") && HscHave("sculptclockreset", sHscStage, "SculptingStation.TimePerStage"))
                Patch(typeof(SculptingStation), "AddMediaAndDoInit", new Type[] { typeof(Sim), typeof(SculptureComponent.SculptureMaterial), typeof(SculptingSkill), typeof(uint) }, typeof(HscClockHook), "MediaHook", "MediaOrig");
            if (ShortcutOn("npcsculptsell") && HscHave("npcsculptsell", sHscSellType, "SculptingStation+Sell"))
                Patch(typeof(SculptingStation), "FinishSculpture", new Type[] { typeof(Sim) }, typeof(HscSellHook), "FinishHook", "FinishOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // What a hand-in pays: EA's multiplier on the value the pieces had before they were destroyed.
        internal static int HscPay(int worth, float mult) { return (int)((float)worth * mult); }

        // Is a piece finished after an import? noted: the flag was exported. Unfinished pieces only stand on a station, with their menu off.
        internal static bool HscFinished(bool noted, bool flag, bool medium) { return !medium && (!noted || flag); }

        // A piece that is on no station and has its menu cannot be unfinished.
        internal static bool HscSurelyDone(bool finished, bool onStation, bool menuOff, bool medium) { return !finished && !onStation && !menuOff && !medium; }

        // ---- shared --------------------------------------------------------------------------------------------------------

        static bool HscMedium(GameObject o) { return o.ObjectInstanceName == "sculptingStationMedia"; }

        // The piece in the station's slot 0 (a statue stands on a base), as EA's GetCurrentSculpture.
        static GameObject HscPiece(SculptingStation st)
        {
            GameObject o = st.GetContainedObject(Slot.ContainmentSlot_0) as GameObject;
            SimSculptureBase b = o as SimSculptureBase;
            return b != null ? b.Target : o;
        }

        static bool HscOnStation(GameObject o)
        {
            IGameObject p = o.Parent;
            if (p is ISimSculptureBase) p = p.Parent;
            return p is ISculptingStation;
        }

        // One second later. The stopwatch counts real time: TickStyles.Minutes would be a real minute, in which the player can press Continue.
        static void HscSoon(Sims3.Gameplay.Function f) { Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(f, StopWatch.TickStyles.Seconds, 1f)); }

        static int HscState(SculptingStation st) { return Convert.ToInt32(sHscState.GetValue(st)); }

        // ---- sculptopppay ------------------------------------------------------------------------------------------------

        public class HscPayHook
        {
            public List<IGameObject> CollectHook()
            {
                List<IGameObject> l = CollectOrig();
                try
                {
                    int worth = 0;
                    if (l != null)
                        foreach (IGameObject o in l)
                        {
                            if (o == null || o.SculptureComponent == null) continue;
                            worth += o.Value;
                            ISimSculptureBase b = o as ISimSculptureBase;
                            if (b != null && b.Target != null && !l.Contains(b.Target)) worth += b.Target.Value;  // the statue on the base
                        }
                    sHscHanded = l; sHscWorth = worth;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscPay + 2]++; }
                return l;
            }
            public List<IGameObject> CollectOrig() { return null; }

            public static int RewardHook(List<IGameObject> objList)
            {
                int ea = RewardOrig(objList);
                try
                {
                    if (objList == null || objList != sHscHanded) return ea;
                    int due = HscPay(sHscWorth, (float)sHscPay.GetValue(null));
                    if (due <= ea || !HscTry("sculptopppay", kHscPay)) return ea;
                    HscDone(true, kHscPay);
                    return due;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscPay + 2]++; }
                return ea;
            }
            public static int RewardOrig(List<IGameObject> objList) { return 0; }
        }

        // ---- sculptfinishedkeep, icemeltkeep --------------------------------------------------------------------------------

        public class HscKeepHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    SculptureComponent c = (SculptureComponent)(object)this;
                    // EA's reader skips keys it does not know
                    if (ShortcutOn("sculptfinishedkeep")) writer.WriteBool(sHscKeyDone, c.IsFinished);
                    if (sHscMelting != null && c.Material == SculptureComponent.SculptureMaterial.Ice && (AlarmHandle)sHscMelting.GetValue(c) != AlarmHandle.kInvalidHandle) writer.WriteBool(sHscKeyMelts, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscFin + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                SculptureComponent c = (SculptureComponent)(object)this;
                try
                {
                    bool flag;
                    bool noted = reader.ReadBool(sHscKeyDone, out flag, false);
                    if (!c.IsFinished && c.Owner != null && HscFinished(noted, flag, HscMedium(c.Owner)) && HscTry("sculptfinishedkeep", kHscFin)) { c.IsFinished = true; HscDone(c.IsFinished, kHscFin); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscFin + 2]++; }
                try
                {
                    bool melts;
                    if (sHscMelting == null || !reader.ReadBool(sHscKeyMelts, out melts, false) || !melts || !HscTry("icemeltkeep", kHscMelt)) return r;
                    HscSoon(delegate { HscMeltOn(c); });  // not inside EA's import
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscMelt + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        static void HscMeltOn(SculptureComponent c)
        {
            try
            {
                GameObject o = c.Owner;
                if (o == null || o.HasBeenDestroyed || o.SculptureComponent != c || (AlarmHandle)sHscMelting.GetValue(c) != AlarmHandle.kInvalidHandle) return;
                // EA's StartMelting without its need for a sculptor who is here. The Ice Personality challenge was tested when the piece was made.
                AlarmHandle h = o.AddAlarm((float)sHscMeltHours.GetValue(null), TimeUnit.Hours, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), c, sHscAdvance), "Ice Sculpture Melt Stage", AlarmType.AlwaysPersisted);
                sHscMelting.SetValue(c, h);
                HscDone(h != AlarmHandle.kInvalidHandle, kHscMelt);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHscMelt + 2]++; }
        }

        public class HscViewHook
        {
            // Pieces an earlier trip left "unfinished": repaired the first time a Sim or a menu asks.
            public bool ViewHook(Sim viewingSim)
            {
                bool r = ViewOrig(viewingSim);
                if (r) return true;
                try
                {
                    SculptureComponent c = (SculptureComponent)(object)this;
                    GameObject o = c.Owner;
                    if (o == null || !HscSurelyDone(c.IsFinished, HscOnStation(o), o.InteractionsDisabled, HscMedium(o)) || !HscTry("sculptfinishedkeep", kHscFin)) return r;
                    c.IsFinished = true;
                    HscDone(c.IsFinished, kHscFin);
                    return ViewOrig(viewingSim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscFin + 2]++; }
                return r;
            }
            public bool ViewOrig(Sim viewingSim) { return false; }

            // Put back on a station by hand: EA switches the menu of an "unfinished" piece off.
            public void SlottedHook(IGameObject objectPlacedInSlot, Slot slot)
            {
                try
                {
                    SculptingStation st = (SculptingStation)(object)this;
                    ISimSculptureBase b = objectPlacedInSlot as ISimSculptureBase;
                    GameObject o = (b != null && b.Target != null ? b.Target : objectPlacedInSlot) as GameObject;
                    if (o != null && o.SculptureComponent != null && HscState(st) == kHscNone && HscSurelyDone(o.SculptureComponent.IsFinished, false, o.InteractionsDisabled, HscMedium(o)) && HscTry("sculptfinishedkeep", kHscFin))
                    {
                        o.SculptureComponent.IsFinished = true;
                        HscDone(o.SculptureComponent.IsFinished, kHscFin);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscFin + 2]++; }
                SlottedOrig(objectPlacedInSlot, slot);
            }
            public void SlottedOrig(IGameObject objectPlacedInSlot, Slot slot) { }
        }

        // ---- repairs at load; sculptstuckdone --------------------------------------------------------------------------------

        static void HscWorldLoaded(object sender, EventArgs e)
        {
            foreach (SculptingStation st in Sims3.Gameplay.Queries.GetObjects<SculptingStation>())
            {
                HscRepairStation(st);
                HscFinishSoon(st);
            }
        }

        // The station holds no work (state None) but its piece has no menu: nobody can sell, view, continue or scrap it.
        internal static void HscRepairStation(SculptingStation st)
        {
            try
            {
                if (sHscState == null || st.InUse || HscState(st) != kHscNone) return;
                GameObject o = HscPiece(st);
                if (o == null || o.SculptureComponent == null || o.SculptureComponent.IsFinished) return;
                bool started = st.GetContainedObject(Slot.ContainmentSlot_1) != null;
                if (!HscTry("sculptfinishedkeep", kHscFin)) return;
                // the block of material is still there: work that was exported with the lot. EA does not export the stage; from the start again
                if (started) sHscState.SetValue(st, Enum.ToObject(sHscState.FieldType, kHscUntouched));
                else { o.SculptureComponent.IsFinished = true; if (o.InteractionsDisabled) o.EnableInteractions(); }
                HscDone(started ? HscState(st) == kHscUntouched : o.SculptureComponent.IsFinished && !o.InteractionsDisabled, kHscFin);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHscFin + 2]++; }
        }

        // The last stage is over but EA's FinishSculpture never ran: Continue would wait for a stage that never comes.
        static void HscFinishSoon(SculptingStation st)
        {
            try
            {
                if (sHscState == null || HscState(st) != kHscGone) return;
                HscSoon(delegate { HscFinishNow(st); });  // after EA has reset the Sims as well
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHscStuck + 2]++; }
        }

        static void HscFinishNow(SculptingStation st)
        {
            try
            {
                if (st.HasBeenDestroyed || st.InUse || HscState(st) != kHscGone || !HscTry("sculptstuckdone", kHscStuck)) return;
                st.FinishSculpture(null);  // EA's own: credit for the sculptor, no notice
                HscDone(HscState(st) == kHscNone, kHscStuck);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHscStuck + 2]++; }
        }

        public class HscStuckHook
        {
            public void ResetHook(object resetInformation)
            {
                ResetOrig(resetInformation);
                HscFinishSoon((SculptingStation)(object)this);
            }
            public void ResetOrig(object resetInformation) { }
        }

        // ---- sculptclockreset -----------------------------------------------------------------------------------------------

        public class HscClockHook
        {
            public void MediaHook(Sim actor, SculptureComponent.SculptureMaterial material, SculptingSkill skill, uint fullMaterialType)
            {
                MediaOrig(actor, material, skill, fullMaterialType);
                try
                {
                    SculptingStation st = (SculptingStation)(object)this;
                    float stage = ((HscFloatFn)Bind(typeof(HscFloatFn), st, sHscStage))();
                    if (Math.Abs((float)sHscTime.GetValue(st) - stage) < 0.01f || !HscTry("sculptclockreset", kHscClock)) return;
                    sHscTime.SetValue(st, stage);  // as EA's GoToState does for each later stage
                    st.LastTurnTimeRemaining = stage;
                    HscDone((float)sHscTime.GetValue(st) == stage, kHscClock);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscClock + 2]++; }
            }
            public void MediaOrig(Sim actor, SculptureComponent.SculptureMaterial material, SculptingSkill skill, uint fullMaterialType) { }
        }

        // ---- npcsculptsell --------------------------------------------------------------------------------------------------

        public class HscSellHook
        {
            public void FinishHook(Sim actor)
            {
                FinishOrig(actor);
                try
                {
                    SculptingStation st = (SculptingStation)(object)this;
                    if (actor == null || !actor.IsNPC || actor.HasBeenDestroyed || st.LotCurrent == null || !st.LotCurrent.IsCommunityLot || !st.HasFinishedSculpture() || !HscTry("npcsculptsell", kHscSell)) return;
                    InteractionDefinition d = (InteractionDefinition)sHscSellType.GetField("Singleton", kHscAll).GetValue(null);
                    HscDone(actor.InteractionQueue.AddNext(d.CreateInstance(st, actor, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true)), kHscSell);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHscSell + 2]++; }
            }
            public void FinishOrig(Sim actor) { }
        }
    }
}
