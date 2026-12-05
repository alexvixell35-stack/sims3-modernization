/**
 * @name Event subscription with no matching removal
 * @description `E += h` on a static event or another object's event where no `E -= h` with the same handler method
 *              exists anywhere (lambdas can never be removed): the subscriber and its graph live as long as the source.
 * @kind problem
 * @id s3m/subscribe-no-unsubscribe
 * @problem.severity warning
 */
import csharp

string handler(Expr e) {
  result = e.(CallableAccess).getTarget().(Member).getDeclaringType().getName() + "." + e.getAChild*().(CallableAccess).getTarget().getName()
  or result = e.(ExplicitDelegateCreation).getArgument().(CallableAccess).getTarget().(Member).getDeclaringType().getName() + "." + e.getAChild*().(CallableAccess).getTarget().getName()
  or result = e.(ImplicitDelegateCreation).getArgument().(CallableAccess).getTarget().(Member).getDeclaringType().getName() + "." + e.getAChild*().(CallableAccess).getTarget().getName()
}

from AddEventExpr add, Event ev
where
  ev = add.getTarget() and
  (ev.isStatic() or exists(Expr q | q = add.getLeftOperand().(EventAccess).getQualifier() and not q instanceof ThisAccess)) and
  not exists(RemoveEventExpr rem | rem.getTarget() = ev and handler(rem.getRightOperand()) = handler(add.getRightOperand()))
select add, "'" + ev.getName() + "' += " + concat(string h | h = handler(add.getRightOperand()) | h) + " with no matching -="
