using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2322: three endings that stop half way.
    //   ghostjobreset: a ghost hunter is reset during a Possessed Objects job. The reset stops the animations of the possessed objects, which belong to the hunter; to free an object EA asks the dead animation for its exit and throws.
    //   weddingreactend: a cancelled wedding ends, but guests who had not begun to react yet do so afterwards, without end.
    //   studyclubtrophy: a teen whose first club is the Study Club grows up without the trophies of the other clubs.
    public static partial class Fixes
    {
        static readonly Type sHeInfo = typeof(GhostHunter.GhostHunterJob).GetNestedType("PossessedObjectInfo", BindingFlags.NonPublic);
        static readonly FieldInfo sHeInfoSmc = sHeInfo == null ? null : sHeInfo.GetField("mStateMachineClient", kInstAll);

        static void ApplyHalfEndings()
        {
            if (sHeInfoSmc != null) Patch(typeof(GhostHunter.GhostHunterJob).GetNestedType("PossessedObjectInfo", BindingFlags.NonPublic), "Dispose", Type.EmptyTypes, typeof(HeGhostHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(WeddingCeremony.WeddingCanceled), "CleanUp", Type.EmptyTypes, typeof(HeWeddingHook), "CleanUpHook", "CleanUpOrig");
            Patch(typeof(AfterschoolActivity), "GiveActivityRecitalReward", new Type[] { typeof(Sim), typeof(GameObject), typeof(OpportunityNames) }, typeof(HeClubHook), "GiveHook", "GiveOrig");
        }

        public class HeGhostHook
        {
            public void DisposeHook()
            {
                StateMachineClient m = sHeInfoSmc.GetValue(this) as StateMachineClient;
                if (m != null && !m.IsValid && ShortcutOn("ghostjobreset"))
                {
                    m.Dispose();
                    sHeInfoSmc.SetValue(this, null);
                }
                DisposeOrig();
            }

            public void DisposeOrig() { }   // receives EA's body
        }

        public class HeWeddingHook
        {
            public void CleanUpHook()
            {
                // EA's body forgets the parent
                List<Sim> guests = new List<Sim>(((WeddingCeremony.WeddingCanceled)(object)this).Parent.Audience);
                CleanUpOrig();
                if (!ShortcutOn("weddingreactend")) return;
                foreach (Sim s in guests)
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                    foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                        if (i is PlayWeddingCanceledReactionsIndefinitely && !s.InteractionQueue.IsRunning(i, true)) s.InteractionQueue.RemoveInteractionByRef(i);
                }
            }

            public void CleanUpOrig() { }   // receives EA's body
        }

        public class HeClubHook
        {
            public static void GiveHook(Sim s, GameObject target, OpportunityNames oppGuid)
            {
                // only the birthday asks without a recital; EA's answer for one teen club pays for all of them
                if (oppGuid == OpportunityNames.Undefined && s.School != null && s.School.AfterschoolActivities != null && ShortcutOn("studyclubtrophy"))
                    foreach (AfterschoolActivity a in s.School.AfterschoolActivities)
                    {
                        OpportunityNames o = AfterschoolActivity.GetRecitalOppNameForActivityType(a.CurrentActivityType);
                        if (o == OpportunityNames.Undefined || AfterschoolActivity.HasCompletedRecitalForType(s.School, a.CurrentActivityType)) continue;
                        oppGuid = o;
                        break;
                    }
                GiveOrig(s, target, oppGuid);
            }

            public static void GiveOrig(Sim s, GameObject target, OpportunityNames oppGuid) { }   // receives EA's body
        }
    }
}
