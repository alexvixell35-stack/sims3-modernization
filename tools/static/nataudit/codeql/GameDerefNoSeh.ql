/**
 * @name Pointer chase through game memory outside __try
 * @description A pointer read from game memory (an integer-addressed read) is dereferenced again in a function that
 *              a hook or our own thread reaches, with no __try in that function and no __try around any call path from
 *              the entry. A stale game object faults here and takes the game down. docs/942 §3.
 * @kind problem
 * @problem.severity warning
 * @id s3m/nataudit/game-deref-no-seh
 */
import cpp
import semmle.code.cpp.dataflow.new.DataFlow
import NatCommon

/** Where game addresses come from: a fixed address, a global set from one, or a hook's own argument. */
predicate gameSrc(Expr e) {
  e.(IntToPtrCast).getExpr().isConstant()
  or
  exists(GlobalVariable g | e = g.getAnAccess() and g.getInitializer().getExpr().getAChild*() instanceof IntToPtrCast)
  or
  exists(HookEntry h | e = h.getAParameter().getAnAccess())
}

predicate flowsTo(Expr s, Expr t) { s = t or DataFlow::localFlow(DataFlow::exprNode(s), DataFlow::exprNode(t)) }

/** `r` reads game memory `d` pointer hops away from a game source (d = 1: a field of a fixed or hook-given object). */
predicate gameRead(MemRead r, int d) {
  d = 1 and exists(Expr s | gameSrc(s) and flowsTo(s, addrRoot(r.getBase())))
  or
  exists(MemRead r0, int d0 | gameRead(r0, d0) and d0 < 3 and d = d0 + 1 and flowsTo(r0, addrRoot(r.getBase())))
}

/** A read at least two hops in: the object pointer itself came out of game memory and may be stale or freed. */
predicate chasedRead(MemRead r) { gameRead(r, _) and not gameRead(r, 1) }

/** `f` can run with no __try anywhere on the call path from an entry. */
predicate unguarded(Function f) {
  (f instanceof HookEntry or f instanceof OurThreadProc)
  or
  exists(FunctionCall c | c.getTarget() = f and unguarded(c.getEnclosingFunction()) and not inSehTry(c))
}

from MemRead r, Function f
where
  chasedRead(r) and
  f = r.getEnclosingFunction() and
  unguarded(f) and
  not inSehTry(r) and
  not f.getFile().getBaseName().matches("%test%") and
  not f.getFile().getBaseName() = "selftest.cpp"
select r, "Pointer chase through game memory in " + f.getName() + " with no __try on the path from a hook or thread."
