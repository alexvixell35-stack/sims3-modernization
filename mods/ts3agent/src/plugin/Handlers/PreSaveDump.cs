using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // presave_dump (docs/handoff/srm3-savefail-1220.md): read-only, harness only. Just before save_game, for every instantiated Sim (household flagged):
    // name, current interaction, posture, and the task the game would write: TaskControl.GetTaskContext(id, false) (what
    // TaskStateCollection.WriteTask reads), with its frame methods and every plain field of the context (sleep ticks, yield state).
    // "context" false = the game has no task context for this Sim, one of the reasons WriteTask returns Failed.
    public static partial class Handlers
    {
        static void RegisterPreSaveDump() { Dispatcher.Register("presave_dump", PreSaveDump); }

        static object PreSaveDump(Args a)
        {
            List<object> list = new List<object>();
            MethodInfo get = typeof(ScriptCore.ScriptProxy).Assembly.GetType("ScriptCore.TaskControl").GetMethod("GetTaskContext", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                Dictionary<string, object> o = Util.Obj();
                if (s == null || s.SimDescription == null || list.Count >= 80) continue;
                o["name"] = s.FullName;
                o["household"] = s.Household != null && s.Household == Household.ActiveHousehold;
                string cur = null;
                try { InteractionInstance ii = s.CurrentInteraction; if (ii != null) { try { cur = ii.GetInteractionName(); } catch (Exception) { cur = ii.GetType().Name; } } } catch (Exception) { }
                o["interaction"] = cur;
                o["queue"] = s.InteractionQueue != null ? s.InteractionQueue.Count : 0;
                try { o["posture"] = s.Posture != null ? s.Posture.GetType().Name : null; } catch (Exception) { o["posture"] = "failed"; }
                try { o["sleeping"] = s.IsSleeping; } catch (Exception) { }
                try
                {
                    object[] args = { s.ObjectId.Value, false, null };
                    bool ok = (bool)get.Invoke(null, args);
                    o["context"] = ok;
                    if (ok)
                    {
                        object c = args[2];
                        Dictionary<string, object> f = Util.Obj();
                        List<object> frames = new List<object>();
                        foreach (FieldInfo fi in c.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        {
                            object v = fi.GetValue(c);
                            if (fi.Name == "mFrames")
                            {
                                Array arr = v as Array;
                                if (arr == null) continue;
                                foreach (object fr in arr)
                                {
                                    try
                                    {
                                        RuntimeMethodHandle h = (RuntimeMethodHandle)fr.GetType().GetField("mMethodHandle").GetValue(fr);
                                        MethodBase m = MethodBase.GetMethodFromHandle(h);
                                        frames.Add(m.DeclaringType.Name + "." + m.Name);
                                    }
                                    catch (Exception x) { frames.Add("failed: " + x.GetType().Name); }
                                }
                            }
                            else if (v == null || v is string || fi.FieldType.IsPrimitive || fi.FieldType.IsEnum) f[fi.Name] = v == null ? null : v.ToString();
                        }
                        o["frames"] = frames;
                        o["fields"] = f;
                    }
                }
                catch (Exception x) { o["context_error"] = x.GetType().Name + " " + x.Message; }
                list.Add(o);
            }
            return list;
        }
    }
}
