/**
 * @name Dictionary indexer read with no key check
 * @description A read of Dictionary<K,V>[key] (not a store) in a method that never calls ContainsKey/TryGetValue on the
 *              same field or local, outside a foreach over it and outside a try: KeyNotFoundException when the key is gone.
 * @kind problem
 * @id s3m/dict-indexer-no-key-check
 * @problem.severity warning
 */
import csharp

predicate sameTarget(Expr a, Expr b) {
  exists(Assignable v | a.(AssignableAccess).getTarget() = v and b.(AssignableAccess).getTarget() = v)
}

from IndexerAccess ia, Callable c
where
  ia.getEnclosingCallable() = c and
  ia.getQualifier().getType().getUnboundDeclaration().hasFullyQualifiedName("System.Collections.Generic", "Dictionary`2") and
  not ia = any(AssignExpr ae).getLeftOperand() and
  not exists(MethodCall mc |
    mc.getEnclosingCallable() = c and
    mc.getTarget().getName() = ["ContainsKey", "TryGetValue", "Remove"] and
    sameTarget(mc.getQualifier(), ia.getQualifier())) and
  not exists(ForeachStmt f | f.getEnclosingCallable() = c and
    (sameTarget(f.getIterableExpr(), ia.getQualifier()) or sameTarget(f.getIterableExpr().(PropertyAccess).getQualifier(), ia.getQualifier()))) and
  not exists(TryStmt t | t.getBlock() = ia.getEnclosingStmt().getParent*() and exists(t.getACatchClause()))
select ia, "Dictionary indexer read on '" + ia.getQualifier().toString() + "' with no ContainsKey/TryGetValue in the method"
