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
- The twelve player-shaped monsters (`SepWarrior`, `HumanAssassin` …) were the next slice, and they are done: they publish the same record and call the same factory. See "The second caller" below.
- The hero was the same record with one more field, and it is done too: `S.ObjectHero` derives from `S.ObjectPlayer`, so one fill serves both. See "The hero" below.
- The other families repeat the same way, family by family: `S.ObjectMonster` (built once in `MonsterObject` and mutated by thirty subclasses, which is also how the intelligent creature draws itself), then NPC, item, spell and deco. Each is one record, one factory method and one `GetInfo()` body; none of them needs the others to land first. The monster family is the only one that needs a decision of its own: its subclasses mutate the packet after the base builds it, so a view there must either be mutable for one round or copied with `with`.

## The second caller: twelve humanoids that are drawn as players

The list above ended with the twelve and an open question — the factory might need a signature that does not take a `PlayerInfoView` by name, because a monster is not a player. With the second caller in hand the answer is that it does not. What the twelve share is not "player" but "borrowed body": each is drawn with the looks of the player who owns it, and falls back to a fixed appearance when nobody does. That is a rule about `Master`, so it belongs on `MonsterObject` (`BuildHumanoidInfoView`), and what it produces is the same `PlayerInfoView` a player publishes.

Three decisions the slice made, and one oddity it preserved rather than fixed:

- **`Summoned` is the wire's `Extra`.** The client plays a summoning effect for the body, and a real player never sets it. Naming the field after the flag would have put a wire word in the view; naming it after the effect would have hidden that the same property means something else on `S.ObjectMonster` ("stoned", "sitting", "stage"). `Summoned` is the one reading true of every object that publishes it.
- **`TransformType` is written as `-1`, not left at its default `0`.** Zero is a transform, so an unset record would have quietly drawn one on every Sep warrior — exactly the kind of default this seam exists to make visible.
- **No separate monster factory.** A second factory over the same fields would have been the copy this ADR is removing; the twelve call `ObjectInfoPackets.Player` like every other publisher of the record.
- **The one oddity preserved, not fixed.** `HumanAssassin` hardcodes `Extra = false` even when it is summoned. Whether that is a bug is a question about that monster, not about the seam, so it is now an explicit argument with a comment instead of an invisible literal.

`PacketConstructionTests` gained a second ratchet here: no file under `Server/MirObjects/Monsters` may build `S.ObjectPlayer`, so a thirteenth copy fails a test rather than being found by grep after it has shipped.

## The hero: same record, one more field

`S.ObjectHero` derives from `S.ObjectPlayer`, and `HeroObject.GetInfo()` was a copy of the player's appearance body with the guild line removed and `OwnerName` added. That copy is what made the hero the natural second carrier for this record: the body moved to `HumanObject.BuildAppearanceView()`, which is where the state actually lives, and both packets are now filled by one mapping (`ObjectInfoPackets.Fill`), so a field added to the record cannot reach one carrier and miss the other.

Two things fell out of putting two packets on one record:

- **The record became a `record`.** A player has a guild line and a fishing flag that a hero does not, and `with` is the shortest way to add those without copying the other twenty-eight fields. It also made the split honest: the shared half is the appearance, and the half each carrier adds is the part only it knows.
- **A field the hero leaves unset nearly wrote a null.** `Fill` copied `view.GuildName` into `S.ObjectHero`, and a hero's view leaves it null; `BinaryWriter.Write(string)` throws on null, so the first hero to appear would have thrown `ArgumentNullException` at the socket. The seam now defaults the guild line to an empty string, and the hero test *writes* the packet rather than only reading its fields — every field looked right, which is why the check has to be the write.

