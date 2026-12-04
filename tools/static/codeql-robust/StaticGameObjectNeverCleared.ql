/**
 * @name Static field holds a game object and is never cleared
 * @description A static field whose type is (or holds a collection of) a Sim, GameObject, Lot, SimDescription,
 *              Household or interaction, written outside its declaration, never assigned null, never Clear/Remove'd:
 *              it keeps the object (and its graph) alive after reset, destroy or a world change.
 * @kind problem
 * @id s3m/static-gameobject-never-cleared
 * @problem.severity warning
 */
import csharp

predicate gameObj(Type t) {
  exists(RefType b | b = t.(RefType).getABaseType*() |
    b.getName() = ["GameObject", "IGameObject", "SimDescription", "MiniSimDescription", "Household", "Lot", "InteractionInstance"] and
    b.getNamespace().getFullName().matches("Sims3%"))
  or gameObj(t.(ArrayType).getElementType())
  or gameObj(t.(ConstructedGeneric).getATypeArgument())
}

from Field f
where
  f.isStatic() and f.fromSource() and gameObj(f.getType()) and
  exists(AssignExpr a | a.getLeftOperand() = f.getAnAccess() and not a.getEnclosingCallable() instanceof StaticConstructor) and
  not exists(AssignExpr a | a.getLeftOperand() = f.getAnAccess() and a.getRightOperand() instanceof NullLiteral) and
  not exists(MethodCall mc | mc.getQualifier() = f.getAnAccess() and mc.getTarget().getName() = ["Clear", "Remove", "RemoveAt", "RemoveAll", "Dequeue", "Pop"]) and
  count(AssignExpr a | a.getLeftOperand() = f.getAnAccess()) <= 1
select f, "Static field '" + f.getName() + "' (" + f.getType().toString() + ") is never cleared"
