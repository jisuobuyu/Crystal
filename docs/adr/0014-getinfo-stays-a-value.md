# `GetInfo()` stays a value; the bytes still leave the object model

ADR-0013 ended by naming `MapObject.GetInfo()` as the one site that is "out of scope on purpose", because every other migration there turned a send into a push and this one cannot be a push. That reading was too strong. What `GetInfo()` returns is a description of one object, and its callers do three different things with it:

```csharp
Broadcast(GetInfo());                        // everybody in range
Enqueue(ob.GetInfo(), c);                    // one connection, which may have no player
Enqueue(decoOb.GetInfo());                   // the caller's own queue
```

A push cannot serve the second and third: `ViewPresenter` decides bytes *and* sends them, so it would have to know whether this caller wanted a broadcast, a single connection, or its own queue. That knowledge is not the presenter's — it is the caller's.

## The decision

`GetInfo()` keeps returning a `Packet`, and the object stops naming *which* packet. The shape splits the same way it does everywhere else in this migration, one layer over:

- **The object publishes a record.** `PlayerObject.BuildInfoView()` returns a `PlayerInfoView` — the appearance state, with the two rules that are more than a copy kept where the state is: the guild line carries the conquest tag, and a map that hides names hides the guild line and the rank too.
- **The network layer names the packet.** `Server/MirNetwork/ObjectInfoPackets.Player(view)` builds `S.ObjectPlayer`. It is the only place that names it, and it decides nothing about recipients.

This is ADR-0009's shape (a packet the object produces is a value) with the construction moved across the same boundary ADR-0013 moved the pushes across. `ObjectInfoPackets` is deliberately *not* a presenter: `ViewPresenter` sends, this returns. Keeping the two in one class would have made "does this method send?" a question you answer by reading it.

## Consequences

- `PlayerObject` no longer constructs any packet except the five in the GM command block, which is being moved out on another work line. `PacketConstructionTests` is the ratchet for that, and `ObjectPlayer` has been struck from its list.
- The `GetInfo()` **contract** is unchanged: still `virtual Packet GetInfo()`, with the same overrides, still consumed by `BroadcastInfo`, the object list and the observer path. That is the point — this slice moves who names the bytes, not who sends them.
- Twelve player-shaped monsters (`SepWarrior`, `HumanAssassin` …) still build `S.ObjectPlayer` inline, and they are now a mechanical repetition of this slice: publish the fields, call `ObjectInfoPackets.Player`. They were left alone because the goal was one file, and because converting them means the factory may need a signature that does not take a `PlayerInfoView` by name — that is worth deciding with the second caller in hand, not the first.
- The other families repeat the same way, family by family: `S.ObjectMonster` (built once in `MonsterObject` and mutated by thirty subclasses), then NPC, item, spell, deco, intelligent creature and hero. Each is one record, one factory method and one `GetInfo()` body; none of them needs the others to land first.
