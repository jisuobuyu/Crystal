# Damage arithmetic lives in one pure module, and its float precision is deliberate

The scaling, the miss test and the life-drain formula were written inline in both `HumanObject.Attacked` and `MonsterObject.Attacked` — two 130/116-line methods whose middle sections differ and whose surrounding order differs too. They now call `Server.MirObjects.Combat.DamageMath`: `Scale`, `IsMiss`, `AppliedDamage`, `HpDrainGain`. The rest of each method stays put, because the shared parts are a skeleton with divergent middles, not a contiguous block.

The temptation is to "fix" two things on sight, so they are recorded here. `ArmourRate` and `DamageRate` are `float` multipliers defaulting to `1F`, not percentages. And `Scale` multiplies in single precision, widens to `decimal` afterwards, then clamps to the `int` range — which is exactly what the original inline expression did, including the precision it loses on very large values. Doing the multiply in decimal would produce different numbers, and it would look like a harmless cleanup. A test pins the current behaviour so that change has to be deliberate.

## Consequences

- Eight of the original twelve clamp expressions remain in `HumanObject` and `MonsterObject` (the `Attacked(MonsterObject)` and `Struck` paths, among others). Converting them is a follow-up, not part of this decision.
- The two `Attacked` overloads and the eighty-nine `NotSupportedException` stubs are untouched: the interface still dispatches on attacker type, which is the larger and riskier problem.
- The death sequence is now shared in the two places it was byte-identical, not as a template. `HumanObject` owns `TryRingRevival` (the revival ring only differs in which line the player reads), `MarkDead` and `ClearOnDeathEffects`; `PlayerObject.Die` and `HeroObject.Die` call them in the order they already had, because the two announce the death differently and the announcement sits between the two calls. `MonsterObject.Die` shares only `MarkDead`'s idea and keeps its own body: respawn, exp and drops have nothing in common with a human death.
- Teleport is still copied per subclass and is not part of this decision.
