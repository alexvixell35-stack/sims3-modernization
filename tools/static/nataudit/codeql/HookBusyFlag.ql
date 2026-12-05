/**
 * @name Re-entry flag in a hook that is not per-thread
 * @description A hook sets a plain global or static (bool / int, not __declspec(thread), not Interlocked) before calling on
 *              and clears it after: a re-entry guard or "inside" marker. When the hooked function runs on two threads
 *              (render, sim, route workers), one thread's flag skips or misattributes the other's call, and a nested
 *              call on the same thread clears the outer flag early. docs/942 §4.
 * @kind problem
 * @problem.severity warning
 * @id s3m/nataudit/hook-busy-flag
 */
import cpp
import NatCommon

predicate plainFlag(Variable v) {
  (v instanceof GlobalVariable or v.(LocalVariable).isStatic()) and
  not v.getType().isVolatile() and
  not exists(Attribute a | a = v.getAnAttribute() and a.getName() = "thread") and
  not v.isThreadLocal() and
  (v.getType().getUnspecifiedType() instanceof BoolType or v.getType().getUnspecifiedType() instanceof IntegralType)
}

predicate setTo(Function f, Variable v, Assignment a, boolean on) {
  a.getEnclosingFunction() = f and a.getLValue() = v.getAnAccess() and
  (if a.getRValue().getValue() = ["0", "false"] then on = false else on = true)
}

from HookEntry h, Variable v, Assignment set, Assignment clr
where
  plainFlag(v) and
  setTo(h, v, set, true) and
  setTo(h, v, clr, false) and
  set.getLocation().getStartLine() < clr.getLocation().getStartLine() and
  not h.getFile().getBaseName().matches("%test%")
select set, "Hook " + h.getName() + " brackets its call with plain flag " + v.getName() + " (cleared at line " +
  clr.getLocation().getStartLine() + ")."
