# The attack packet's shape lives on the object, not in 143 subclasses

Every monster subclass announced its own attack by constructing the packet inline. `S.ObjectAttack` was built 243 times and `S.ObjectRangeAttack` 124 times across 167 files, and almost all of those copies set the same fields from the same values: the object's id, its direction and its location, plus an animation index.

The transport was never the problem. `HumanObject.Enqueue(Packet)` is already `virtual` and already tolerates a null connection, and `MapObject.Broadcast` already decides who is in range. What was copied was the *packet shape*, which meant a change to `ObjectAttack` had to be found by grep across the whole monster directory.

`MapObject` now owns two helpers — `BroadcastAttack(AttackAnimation animation = AttackAnimation.Attack1)` and `BroadcastRangeAttack(uint targetId = 0, RangeAttackAnimation animation = RangeAttackAnimation.AttackRange1)` — and 355 call sites use them. The optional parameters are exactly the two fields that varied: the animation and, for ranged attacks, the target id. Both default to the first animation / 0, which is what an unset field already meant, so the packets on the wire are byte-identical.

## Consequences

- 15 constructions remain, and they are the ones that genuinely differ: six set `Spell`, four set `Level` and three of those name an alternate animation (the loops on `HornedCommander` and `HornedSorceror`), two are `HumanObject`'s spell attacks, and `Guard` sends a different direction and location than its own. They keep building their packet on purpose; the helper does not expose parameters nobody else needs.
- This narrows where the packet is built, not who builds it. Objects still choose which packets to send, so the deeper version of this seam — objects emitting intents that a presenter turns into packets — is untouched. 160 packet sends still live inside `Server/MirObjects`.
- The attack animation index is no longer a bare byte: `AttackAnimation` and `RangeAttackAnimation` name it, the packet fields carry the enum, and every call site names its animation. See "Naming the animation index" below.
- The bulk rewrite that created these helpers left both of them calling **themselves**, which is a stack overflow on the first melee or ranged swing — 355 call sites' worth. Nothing caught it, because no test builds an object and swings it. `AttackPacketShapeTests` now does exactly that: it captures the packet the helper emits and asserts the fields, so a helper that fails to send anything, or sends the wrong shape, fails immediately. The same defect turned up in three more helpers from the sibling rewrite that collapsed `ObjectRemove`/`ObjectDied`/`ObjectTurn`, so the whole class of bug now has a static guard as well: `SelfRecursionTests` rejects any method whose entire body is a call to itself passing its own parameters straight through. A legitimate delegation always forwards something it computed, so the check has no false positives.

## Naming the animation index

The last thing this ADR deferred was one byte. `S.ObjectAttack.Type` and `S.ObjectRangeAttack.Type` carried the index of the animation the client should play — 0 for the first swing, 1 for the second, up to 4 — and the client turned that number into `MirAction.Attack1` … `Attack5` / `AttackRange1` … `AttackRange3`. On the server the number was written 197 times at the helper call sites and five more times by direct constructions that set `Type` themselves, so a reader could not tell a deliberate `BroadcastAttack(1)` from a mistyped one, and nothing rejected a 7.

`AttackAnimation` and `RangeAttackAnimation` (`Shared/Enums.cs`) now name it. The packet fields carry the enum and serialize the same byte, the two helpers take it, and every helper call and direct construction names its animation. `BroadcastAttack(0)` and `BroadcastRangeAttack(target, 0)` became the argument-less form: 0 was already what "unset" meant, so the explicit zero was the default written twice.

Two things are worth recording:

- **The names are the client's own.** `AttackAnimation.Attack2` is the animation `MirAction.Attack2` plays, which is why the enum values are offsets from `MirAction.Attack1` rather than the action values themselves. A test pins that ordering: if `MirAction`'s attack run is ever reordered the names start lying, and the test says so before anyone ships it.
- **The compiler is the ratchet.** There is no source-scanning test keeping numbers out of these calls because none is needed: the helpers and the packet fields are enum-typed, so `BroadcastAttack(1)` no longer compiles. That is the same trade ADR-0013 made with its `switch` arms — make the wrong thing fail at build time instead of by convention.

The wire did not move: same field order, same byte, same defaults. What changed is that the four `Type = 2`, `3`, `4` sites read as the animations they are, the one explicit `Type = 0` went away, and the direct constructions that set only `Spell` say nothing about animation because they always meant the first one.
