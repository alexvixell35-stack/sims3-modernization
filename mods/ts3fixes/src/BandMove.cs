using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2313 bandmove: EA's export of the band skill writes the gig statistics, but not the band. A household that moves to another town comes out of that export, so its band is gone.
    //   NRaas Traveler puts the band back, but stops at the first child or teen of the household.
    // The export of a move notes each member's band in memory; once the household stands in the new town, members who came along form it again. Who stayed behind is out.
    public static partial class Fixes
    {
        static readonly FieldInfo sBmvBand = typeof(RockBand).GetField("mBandInfo", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBmvMove = typeof(GameStates).GetField("sMovingWorldData", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly List<KeyValuePair<string, RockBandInfo>> sBmvNotes = new List<KeyValuePair<string, RockBandInfo>>();   // full name and band; ids change on the way
        static object sBmvFor;   // the move the notes belong to

        static void ApplyBandMove()
        {
            if (sBmvBand == null || sBmvMove == null) { AppliedLog().Add("bandmove: a field was not found"); return; }
            if (Patch(typeof(GameStates), "SetupPostMoveData", Type.EmptyTypes, typeof(BandArriveHook), "ArriveHook", "ArriveOrig"))
                Patch(typeof(RockBand), "ExportContent", new Type[] { typeof(IPropertyStreamWriter) }, typeof(BandExportHook), "ExportHook", "ExportOrig");
        }

        static void BmvNote(RockBand skill)
        {
            object move = sBmvMove.GetValue(null);
            if (move == null || !ShortcutOn("bandmove")) return;
            if (!ReferenceEquals(move, sBmvFor)) { sBmvNotes.Clear(); sBmvFor = move; }
            RockBandInfo band = (RockBandInfo)sBmvBand.GetValue(skill);
            if (band != null && skill.SkillOwner != null) sBmvNotes.Add(new KeyValuePair<string, RockBandInfo>(skill.SkillOwner.FullName, band));
        }

        static void BmvArrive()
        {
            object move = sBmvMove.GetValue(null);
            bool mine = move != null && ReferenceEquals(move, sBmvFor);
            List<KeyValuePair<string, RockBandInfo>> notes = new List<KeyValuePair<string, RockBandInfo>>(sBmvNotes);
            if (move != null) { sBmvNotes.Clear(); sBmvFor = null; }
            Household home = Household.ActiveHousehold;
            if (!mine || home == null || !ShortcutOn("bandmove")) return;
            while (notes.Count > 0)
            {
                RockBandInfo old = notes[0].Value;
                List<RockBand> here = new List<RockBand>();
                for (int i = 0; i < notes.Count; )
                {
                    if (notes[i].Value != old) { i++; continue; }
                    RockBand skill = BmvSkill(home, notes[i].Key);
                    if (skill != null && !here.Contains(skill)) here.Add(skill);
                    notes.RemoveAt(i);
                }
                foreach (RockBand s in here) sBmvBand.SetValue(s, null);   // Traveler's copy still names who stayed behind
                for (int i = 1; i < here.Count; i++) here[0].AddBandMember(here[i].SkillOwner);
                if (here.Count < 2) continue;
                ((RockBandInfo)sBmvBand.GetValue(here[0])).OnSetBandName(old.BandName);
                DiagLine("bandmove: a band of " + here.Count + " is together again after the move");
            }
        }

        // null also when two members share the name: nobody can tell them apart
        static RockBand BmvSkill(Household home, string name)
        {
            SimDescription found = null;
            foreach (SimDescription sd in home.SimDescriptions)
            {
                if (sd.FullName != name) continue;
                if (found != null) return null;
                found = sd;
            }
            return found == null || found.SkillManager == null ? null : found.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
        }

        public class BandExportHook
        {
            public bool ExportHook(IPropertyStreamWriter writer)
            {
                object o = this;
                try { BmvNote((RockBand)o); }
                catch (Exception e) { DiagLine("bandmove: " + e.GetType().Name + " " + e.Message); }   // the export must go on
                return ExportOrig(writer);
            }

            public bool ExportOrig(IPropertyStreamWriter writer) { return true; }   // receives EA's body
        }

        public class BandArriveHook
        {
            public static void ArriveHook()
            {
                try { BmvArrive(); }
                catch (Exception e) { DiagLine("bandmove: " + e.GetType().Name + " " + e.Message); }
                ArriveOrig();
            }

            public static void ArriveOrig() { }   // receives EA's body
        }
    }
}
