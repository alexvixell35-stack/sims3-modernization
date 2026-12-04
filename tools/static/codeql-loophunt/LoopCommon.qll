/**
 * Shared predicates for the loophunt queries (docs/958). Written for ILSpy output of the EA gameplay
 * assemblies, extracted with `codeql database create --build-mode=none`. Holds no EA code.
 */
import csharp

/** `e` sits inside loop `l` in the same callable (not in a nested lambda). */
predicate inLoop(Expr e, LoopStmt l) {
  e.getEnclosingStmt().getParent+() = l and e.getEnclosingCallable() = l.getEnclosingCallable()
}

/** the innermost loop around `e` */
LoopStmt innermost(Expr e) {
  inLoop(e, result) and not exists(LoopStmt i | inLoop(e, i) and i.getParent+() = result)
}

/** `v` is written somewhere inside `l` (assignment, ++/--, out/ref, declaration) */
predicate writtenIn(Assignable v, LoopStmt l) {
  exists(AssignableDefinition d | d.getTarget() = v and inLoop(d.getExpr(), l))
  or
  exists(LocalVariableDeclExpr d | d.getVariable() = v and inLoop(d, l))
  or
  l.(ForeachStmt).getAVariable() = v
}

/** the receiver of a call, for instance and extension calls alike */
Expr receiver(MethodCall c) {
  if c.getTarget() instanceof ExtensionMethod then result = c.getArgument(0) else result = c.getQualifier()
}

/**
 * `e` has the same value on every pass of `l`: it holds no method call (property reads allowed), and no variable or field read in it is written in `l`.
 * Bound on both sides: unbound, it joins every constant with every loop (that run filled 45 GB of disk cache).
 */
bindingset[e, l]
predicate invariantIn(Expr e, LoopStmt l) {
  not exists(Call c | c.getParent*() = e and not c instanceof AccessorCall) and
  not exists(AssignableAccess a | a.getParent*() = e and writtenIn(a.getTarget(), l))
}

/** a call that walks a world, lot, household or room population */
predicate populationScan(Callable t) {
  t.getName()
      .regexpMatch("GetObjects(InRadius|OnLot|InRoom|OfType|WithinRadius)?|GetSims(OnLot|InRadius|AtLot)?|GetAllActors|GetActorsOfType|FindObjects|GetAllObjectsOnLot|get_AllActors|get_Actors|get_AllLots|get_AllHouseholds|get_AllSimDescriptions|GetSimDescriptions|GetNearbySims|GetInRadiusSims|GetLotsOfType|GetAllSims|get_AllSims|get_AllHumanSims|GetObjectsOfTypeOnLot|GetClosestObject|GetNearestObject|GetRabbitHolesOfType")
  or
  t.getDeclaringType().getFullyQualifiedName().regexpMatch("Sims3\\.(Gameplay|SimIFace)\\.Queries.*|Sims3\\.SimIFace\\.Sims3_Queries.*")
}

/** `a` and `b` read the same variable of the same object: both unqualified/this, or qualified by the same variable */
predicate sameRef(AssignableAccess a, AssignableAccess b) {
  a.getTarget() = b.getTarget() and
  (
    (not exists(a.(MemberAccess).getQualifier()) or a.(MemberAccess).getQualifier() instanceof ThisAccess) and
    (not exists(b.(MemberAccess).getQualifier()) or b.(MemberAccess).getQualifier() instanceof ThisAccess)
    or
    sameRef(a.(MemberAccess).getQualifier(), b.(MemberAccess).getQualifier())
  )
}

/** a break/return/throw after `c` in a block that also holds `c`, inside `f`: the walk ends before the next MoveNext */
predicate leavesAfter(MethodCall c, LoopStmt f) {
  exists(Stmt s, BlockStmt b |
    (s instanceof BreakStmt or s instanceof ReturnStmt or s instanceof ThrowStmt) and
    s.getParent() = b and b.getParent*() = f and c.getEnclosingStmt().getParent*() = b and
    s.getLocation().getStartLine() > c.getLocation().getStartLine()
  )
}
