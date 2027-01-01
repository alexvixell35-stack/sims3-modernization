using System;
using System.Reflection;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // Every instance delegate ts3fixes makes from a MethodInfo goes through Bind (gate: tools/swap-stack-audit.ts rawDelegates).
        // Delegate.CreateDelegate(Type, object, MethodInfo) binds the exact method, no virtual dispatch, in the game's Mono. On an
        // abstract or interface method the interpreter then transforms a method with no IL header and the game dies at
        // 0x00E6463F (2026-11-18: UnseenService88 SvcServe on the abstract BarInteraction.RunOrderBehavior, docs/51 §531).
        // Bind takes the override on the target's own class chain instead; any other method binds exactly as before (a call
        // to a base body on purpose, e.g. the BaseDispose sites, keeps working).
        internal static Delegate Bind(Type delegateType, object target, MethodInfo m)
        {
            if (m != null && target != null && !m.IsStatic && (m.IsAbstract || m.DeclaringType.IsInterface)) m = BodyOn(target.GetType(), m);
            return Delegate.CreateDelegate(delegateType, target, m);
        }

        // The implementation of abstract / interface method m that an instance of t runs. Throws when there is none (better a
        // managed exception the caller's try/catch sees than an access violation in EA's transform).
        internal static MethodInfo BodyOn(Type t, MethodInfo m)
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            ParameterInfo[] ps = m.GetParameters();
            Type[] sig = new Type[ps.Length];
            for (int i = 0; i < ps.Length; i++) sig[i] = ps[i].ParameterType;
            bool iface = m.DeclaringType.IsInterface;
            MethodInfo root = iface ? m : m.GetBaseDefinition();
            for (Type c = t; c != null; c = c.BaseType)
            {
                MethodInfo o = c.GetMethod(m.Name, inst, null, sig, null);
                if (o == null && iface) o = c.GetMethod(m.DeclaringType.FullName.Replace('+', '.') + "." + m.Name, inst, null, sig, null);  // explicit implementation
                // A MethodInfo kept since the start of the game is not the object a lookup gives now, though the method is the same
                // (seen in game: every walk from a kept one ended in "no body"): compare the method, not the object.
                if (o != null && !iface && !o.IsAbstract && o.GetBaseDefinition().MethodHandle.Value == root.MethodHandle.Value) return o;
                if (o == null || o.IsAbstract) continue;
                // A body that Patch swapped names the hook's class as its declarer, and GetBaseDefinition walks from that class: it never
                // finds root, so the walk went on to the base body (docs/2816). The swap keeps the flags of a virtual method: read those.
                bool swapped = !iface && o.DeclaringType != c && o.IsVirtual && ((o.Attributes & MethodAttributes.NewSlot) == 0 || o.MethodHandle.Value == m.MethodHandle.Value);
                if (iface || swapped || o.GetBaseDefinition() == root) return o;  // same vtable slot, not a `new` method that hides it
            }
            throw new InvalidOperationException("no body for " + m.DeclaringType.Name + "." + m.Name + " on " + t.Name);
        }
    }
}
