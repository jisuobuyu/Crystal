# The attack packet's shape lives on the object, not in 143 subclasses

Every monster subclass announced its own attack by constructing the packet inline. `S.ObjectAttack` was built 243 times and `S.ObjectRangeAttack` 124 times across 167 files, and almost all of those copies set the same fields from the same values: the object's id, its direction and its location, plus an animation index.

The transport was never the problem. `HumanObject.Enqueue(Packet)` is already `virtual` and already tolerates a null connection, and `MapObject.Broadcast` already decides who is in range. What was copied was the *packet shape*, which meant a change to `ObjectAttack` had to be found by grep across the whole monster directory.

`MapObject` now owns two helpers — `BroadcastAttack(byte type = 0)` and `BroadcastRangeAttack(uint targetId = 0, byte type = 0)` — and 355 call sites use them. The optional parameters are exactly the two fields that varied: the animation `Type` and, for ranged attacks, the target id. Both default to 0, which is what an unset field already meant, so the packets on the wire are byte-identical.

## Consequences

- 14 constructions remain, and they are the ones that genuinely differ: six set `Spell`, four set both `Type` and `Level` (alternate melee loops on `HornedCommander`, `HornedSorceror`, `ChieftainArcher`), two are `HumanObject`'s spell attacks, and `Guard` sends a different direction and location than its own. They keep building their packet on purpose; the helper does not expose parameters nobody else needs.
- This narrows where the packet is built, not who builds it. Objects still choose which packets to send, so the deeper version of this seam — objects emitting intents that a presenter turns into packets — is untouched. 160 packet sends still live inside `Server/MirObjects`.
- The attack animation index is still a bare `byte` with magic numbers (`Type = 2`, `3`, `4` in the remaining sites). Naming those is a separate change.
- The bulk rewrite that created these helpers left them calling **themselves**, which is a stack overflow on the first melee or ranged swing. The sibling rewrite that collapsed `ObjectRemove`/`ObjectDied`/`ObjectTurn` did the same to three more helpers, so the damage covered attacking, leaving a map, dying and turning. Nothing caught it: the compiler cannot tell a self-call from a delegation, and no test built an object and swung it. `AttackPacketShapeTests` now builds one, captures the packet and asserts the fields; `SelfRecursionTests` is the static guard for the whole class — it rejects any method whose entire body is a call to itself passing its own parameters straight through, which a legitimate delegation never does because it forwards something it computed.
