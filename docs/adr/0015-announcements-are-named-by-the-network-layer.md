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

## The presence family, next door

The same move was applied to the four packets an object uses to say where it is and whether it is there: `S.UserLocation`, `S.ObjectRemove`, `S.ObjectShow` and `S.ObjectHide` — 40 call sites in all. `PresencePackets` names them, and every recipient choice stayed where it was. It is a real choice here, because the same removal travels as an `Enqueue` to the removed player, as `player.Enqueue` to one connection, and as `CurrentMap.Broadcast` to a range with or without an excluded player. None of those call sites changed shape; only the packet name left.

Two helpers came with it: `HumanObject.EnqueueLocation` for the player's own position (19 sites, one of them overriding the direction and cell because the move is announced before the fields are set) and `MapObject.BroadcastShow`/`BroadcastHide`. `BroadcastRemove` already existed and now asks the presenter too.

One view went away. `UserLocationView` and `ViewPresenter.UserLocation` were the ADR-0013 spelling of the same packet, used in three places; with `PresencePackets` naming it, a view record carrying `(direction, location)` was a second way to say one thing, so those three sites call `EnqueueLocation()` and the view is deleted.

## The rest of the movement family

One more batch followed the same rule: turns, shoves, hops, dashes, the failed dash, the dash attack and the two teleport effects — 12 packet types, 23 sites — joined `ActionPackets` (all but the teleports) and `PresencePackets` (the teleports).

- **The player's own echo is a separate method, not a flag.** `UserDash`, `UserBackStep`, `UserDashFail` and `UserDashAttack` travel without an object id because the client already knows which body it is drawing; `ActionPackets` expresses that by taking `(direction, location)` and no object, rather than by an `objectId: 0` convention.
- **The move found two turns that had always carried a zero id.** One is the direct broadcast a pet sends when it cannot follow its master into a map; the other is the `PetTurnView` path, whose comment has recorded the gap since ADR-0013. The presenter now names the zero at both call sites — `ActionPackets.Turn(0, …)` — instead of letting a default struct value stand in. Making the pet actually turn would be a behaviour change with no test to hold it, so it is recorded here rather than bundled, the same call ADR-0008 made for the stale trade window.
- `MapChanged` and `PlayerUpdate` were left behind on purpose: the first is a whole map description, the second is appearance state. Neither is a movement announcement, and both will need their own shape rather than an argument on this presenter.

## Being hit, dying and casting

The next naming batch took the seven packets that report combat and life state: `S.ObjectDied`, `S.ObjectRevived`, `S.Struck`, `S.ObjectStruck`, `S.ObjectMagic`, `S.Magic` and `S.MagicCast`.

- **Two struck shapes, one story.** `S.ObjectStruck` is what everyone in range draws (body, attacker, facing, cell); `S.Struck` is the victim's own copy and carries only the attacker. `ActionPackets` keeps them as two methods rather than one flag, and both spell out the zero attacker a trap sends.
- **The widest field set so far is `S.ObjectMagic`.** `ActionPackets.Magic` takes target id, target cell, cast flag, level, self-broadcast flag and secondary-target list as options; the caster's own copy is `MagicSelf`, the same pairing as the two struck shapes. `ObjectMagicPacket` stays as the object-model convenience for the common aim-at-that-object shape and forwards to it, because 32 call sites want that shape.
- **Two lifecycle views went away.** `ObjectDiedView` and `ObjectRevivedView` were the ADR-0013 spelling of two packets `PresencePackets` now names; `PlayerObject` calls `BroadcastDied()`/`BroadcastRevived(true)` like every other body, and the views, their `BroadcastView` overloads and the presenter methods are deleted. The range walk is the one `Broadcast` already did, so the wire is unchanged — including the pet marker: the player path still sends type 0, and `HumanAssassin` keeps its explicit type 2.

## Consequences

- Nothing under `Server/MirObjects` names any of the twenty-seven packet types an object uses to announce its movement, action, presence or life state; `ActionPackets` and `PresencePackets` are the only files that do, and the ratchet in `PacketConstructionTests` maps every type to the one file allowed to name it.
- The wire is byte-identical: same fields, same defaults, same recipients. The only object-model change is that the 15 direct constructions are helper calls with the same values.
- The helpers grew optional parameters ADR-0007 deliberately withheld. That is not a contradiction: its reason was "the helper does not expose parameters nobody else needs", and the direct constructions were the somebody.
- `ObjectWalkPacket()` and `ObjectRunPacket()` are gone; `BroadcastWalk()` and `BroadcastRun()` replace them, so the object model never holds a walk packet it could send somewhere else by mistake.
- 151 `new S.*` constructions remain in the object model — 86 fewer than before the announcement, presence, movement and life-state families. ADR-0009's plan still applies: one packet at a time, recipient rule untouched.
