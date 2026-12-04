/** Shared definitions for the ts3native stability queries (docs/942). */
import cpp

/** A cast from an integer to a pointer: how ts3native addresses game memory (`(T*)TS3A(0x...)`, `(T*)(uintptr_t)v`). */
class IntToPtrCast extends Cast {
  IntToPtrCast() {
    this.getType().getUnspecifiedType() instanceof PointerType and
    this.getExpr().getUnspecifiedType() instanceof IntegralType and
    not this.isImplicit()
  }
}

/** A memory read through a pointer: `*p`, `p[i]`, `p->f`. */
class MemRead extends Expr {
  Expr base;
  MemRead() {
    base = this.(PointerDereferenceExpr).getOperand()
    or
    base = this.(ArrayExpr).getArrayBase() and base.getUnspecifiedType() instanceof PointerType
    or
    base = this.(PointerFieldAccess).getQualifier()
  }
  Expr getBase() { result = base }
}

/** Strip pointer arithmetic, offsets and pointer-to-pointer casts down to where the address comes from; stops at an
 * integer-to-pointer cast of a constant (a fixed game address) or any other leaf; a cast of a
 * computed integer is looked through, so `(T*)(uintptr_t)*(DWORD*)(p + 8)` roots at the inner read. */
Expr addrRoot(Expr e) {
  result = addrRoot(e.(PointerArithmeticOperation).getAnOperand()) and
  e.(PointerArithmeticOperation).getAnOperand().getUnspecifiedType() instanceof PointerType
  or
  result = addrRoot(e.(AddExpr).getAnOperand())
  or
  result = addrRoot(e.(SubExpr).getLeftOperand())
  or
  result = addrRoot(e.(Conversion).getExpr()) and not e.(IntToPtrCast).getExpr().isConstant()
  or
  not e instanceof PointerArithmeticOperation and
  not e instanceof AddExpr and
  not e instanceof SubExpr and
  (not e instanceof Conversion or e.(IntToPtrCast).getExpr().isConstant()) and
  result = e
}

/** Holds if `e` is inside the protected block of a `__try` (any __except / __finally form) in its own function. */
predicate inSehTry(Expr e) {
  exists(MicrosoftTryStmt t | t.getStmt() = e.getEnclosingStmt().getParentStmt*())
}

/** A function whose address is handed to the detour installer or written into a vtable / slot: a hook entry. */
class HookEntry extends Function {
  HookEntry() {
    exists(FunctionCall c, FunctionAccess fa |
      c.getTarget().getName().regexpMatch("InstallDetour|DetourCore|Patch.*|Hook.*|Install.*|.*Swap.*") and
      fa = c.getAnArgument().getAChild*() and
      fa.getTarget() = this
    )
    or
    exists(FunctionAccess fa | fa.getTarget() = this |
      exists(Assignment a | a.getRValue().getAChild*() = fa and a.getLValue().getType().getUnspecifiedType() instanceof IntegralType)
      or
      // hook tables: {"name", site, prologue, len, (void*)XxxHook, &orig, ...} in a global initializer
      exists(GlobalVariable g | g.getInitializer().getExpr().getAChild*() = fa)
      or
      exists(AggregateLiteral al | al.getAChild*() = fa)
    ) and
    not this.getFile().getBaseName().matches("%test%")
  }
}

/** A thread start routine we create (CreateThread / _beginthreadex / timer and wait callbacks). */
class OurThreadProc extends Function {
  OurThreadProc() {
    exists(FunctionCall c, FunctionAccess fa |
      c.getTarget().getName().regexpMatch("CreateThread|_beginthreadex|CreateTimerQueueTimer|RegisterWaitForSingleObject|QueueUserWorkItem|TrySubmitThreadpoolCallback") and
      fa = c.getAnArgument().getAChild*() and
      fa.getTarget() = this
    )
  }
}

/** Calls from `f` into `g` (direct calls only; function pointers are not followed). */
predicate calls(Function f, Function g) { exists(FunctionCall c | c.getEnclosingFunction() = f and c.getTarget() = g) }

/** `f` is reachable from entry `e` in at most a few direct calls. */
predicate reachableFrom(Function e, Function f) {
  (e instanceof HookEntry or e instanceof OurThreadProc) and
  (f = e or exists(Function g | reachableFrom(e, g) and calls(g, f)))
}
