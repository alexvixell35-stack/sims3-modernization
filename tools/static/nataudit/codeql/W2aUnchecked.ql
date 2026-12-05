/**
 * @name WideCharToMultiByte result ignored on a fixed buffer
 * @description The conversion fails on a text that does not fit and can leave the buffer unterminated; the next string
 *              read runs past it. Use WToA (ts3native.cpp) or check the result and terminate. docs/942 §5.
 * @kind problem
 * @problem.severity warning
 * @id s3m/nataudit/w2a-unchecked
 */
import cpp

from FunctionCall c, Variable buf
where
  c.getTarget().getName() = "WideCharToMultiByte" and
  not c.getArgument(5).getValue() = "0" and
  buf.getAnAccess() = c.getArgument(4).getAChild*() and
  // the result is not tested
  (c.getParent() instanceof ExprStmt or c.getParent() instanceof CommaExpr) and
  // and the buffer is not terminated afterwards in the same function
  not exists(Assignment a, ArrayExpr ae |
    a.getEnclosingFunction() = c.getEnclosingFunction() and
    a.getLValue() = ae and ae.getArrayBase().getAChild*().(VariableAccess).getTarget() = buf and
    a.getRValue().getValue() = "0" and
    a.getLocation().getStartLine() > c.getLocation().getStartLine()
  ) and
  not c.getFile().getBaseName().matches("%test%")
select c, "WideCharToMultiByte into " + buf.getName() + " with its result ignored and no terminator after it."
