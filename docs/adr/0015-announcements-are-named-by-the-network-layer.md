# The object announces its step, run and swing; the network layer names them

ADR-0009 left the object model naming packets on purpose: the pilot proved a factory is cheap, and "continuing means repeating this per packet". ADR-0014 finished the description half and ended by naming what was left — "the hostile/self packets (`S.ObjectAttack`, `S.ObjectWalk`) are still chosen inside the object model". This is that slice, and it settles ADR-0014's shape rather than inventing one: the object model keeps the decision to announce and the range walk that decides who hears it; the network layer owns the packet name and the field mapping.

## The decision

`Server/MirNetwork/ActionPackets` names the four packets an object uses to announce its own position and attacks: `S.ObjectWalk`, `S.ObjectRun`, `S.ObjectAttack`, `S.ObjectRangeAttack`. It is the only place they are written.

- `MapObject` keeps the four announcement helpers — `BroadcastWalk`, `BroadcastRun`, `BroadcastAttack`, `BroadcastRangeAttack` — and each one is a single call into the presenter followed by the existing `Broadcast`. When to announce, and who hears it, did not move.
- The special cases ADR-0007 left building their packets by hand are gone. The spell a swing is cast through, its level, the direction and location a rare attacker draws at, and the target a ranged attack was aimed at are optional parameters on the helpers now. ADR-0007 withheld those parameters because nobody needed them; the direct constructions did, and with them the last 15 `new S.ObjectAttack`/`new S.ObjectRangeAttack` sites in the object model disappear.
- **Recipients did not move.** `Broadcast` is untouched, including the `player == this` skip and the range walk, so ADR-0010's rule stands. `BroadcastRun` takes a destination because a player's run is announced before `Direction`/`CurrentLocation` are assigned, and because a charging rhino moves one cell at a time.
- **The test seam is the helper, and it needed no new abstraction.** `AttackPacketShapeTests` captures what `Broadcast` receives from a bare object, so the wire shape is still pinned there; `ActionPacketsTests` pins the presenter's fields directly, overrides included; `PacketConstructionTests` gained the ratchet that no file under `Server` names these four packet types outside `ActionPackets.cs`.

## The alternative that was not taken: an intent value

ADR-0009 sketched "objects emit intents, a presenter turns them into packets" as the full version, and this slice could have introduced an `ObjectIntent` class for each announcement. It was rejected for this family:

- every announcement maps one-to-one to one packet, so the intent would duplicate the packet with different property names;
- the object model would allocate the intent and then the presenter the packet, on paths that run for every step and every swing — paying an allocation for no decision;
- the semantic test seam an intent would buy is already had by capturing the packet at `Broadcast`, which is exactly what the shape tests do.

The intent layer earns its keep when one announcement has to become *different or several* packets for different recipients. That is a real question here — a walker already gets `S.UserLocation` from a separate `Enqueue` beside the walk broadcast — but it is a delivery question, not a naming one. It waits for an ADR with a case to prove it.

## Consequences

- Nothing under `Server/MirObjects` names `S.ObjectWalk`, `S.ObjectRun`, `S.ObjectAttack` or `S.ObjectRangeAttack`; `ActionPackets` is the only file that does, and the ratchet in `PacketConstructionTests` keeps it that way.
- The wire is byte-identical: same fields, same defaults, same recipients. The only object-model change is that the 15 direct constructions are helper calls with the same values.
- The helpers grew optional parameters ADR-0007 deliberately withheld. That is not a contradiction: its reason was "the helper does not expose parameters nobody else needs", and the direct constructions were the somebody.
- `ObjectWalkPacket()` and `ObjectRunPacket()` are gone; `BroadcastWalk()` and `BroadcastRun()` replace them, so the object model never holds a walk packet it could send somewhere else by mistake.
- About 240 `new S.*` constructions remain in the object model. ADR-0009's plan still applies: one packet at a time, recipient rule untouched.
