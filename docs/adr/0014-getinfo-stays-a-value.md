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

- `PlayerObject` constructs no packet at all now. The last five were the GM dispatcher's, and they went to `SpeechView`, two effects and two size views (ADR-0013); `PacketConstructionTests` is the ratchet that keeps the list empty.
- The `GetInfo()` **contract** is unchanged: still `virtual Packet GetInfo()`, with the same overrides, still consumed by `BroadcastInfo`, the object list and the observer path. That is the point — this slice moves who names the bytes, not who sends them.
- The twelve player-shaped monsters (`SepWarrior`, `HumanAssassin` …) were the next slice, and they are done: they publish the same record and call the same factory. See "The second caller" below.
- The hero was the same record with one more field, and it is done too: `S.ObjectHero` derives from `S.ObjectPlayer`, so one fill serves both. See "The hero" below.
- The monster family is done: `MonsterObject` publishes a `MonsterInfoView` and the fifteen subclasses that used to mutate the packet copy the record with `with`. See "The monster family" below.
- The four small families — NPC, item, spell and scenery — are done too. Each is one file, one record and one factory. See "The four that were one file each".
- With those, the `GetInfo()` half of the migration is finished: every object that describes itself publishes a record, and `ObjectInfoPackets` is the only place those description packets are written.

## The second caller: twelve humanoids that are drawn as players

The list above ended with the twelve and an open question — the factory might need a signature that does not take a `PlayerInfoView` by name, because a monster is not a player. With the second caller in hand the answer is that it does not. What the twelve share is not "player" but "borrowed body": each is drawn with the looks of the player who owns it, and falls back to a fixed appearance when nobody does. That is a rule about `Master`, so it belongs on `MonsterObject` (`BuildHumanoidInfoView`), and what it produces is the same `PlayerInfoView` a player publishes.

Three decisions the slice made, and one oddity it preserved rather than fixed:

- **`Summoned` is the wire's `Extra`.** The client plays a summoning effect for the body, and a real player never sets it. Naming the field after the flag would have put a wire word in the view; naming it after the effect would have hidden that the same property means something else on `S.ObjectMonster` ("stoned", "sitting", "stage"). `Summoned` is the one reading true of every object that publishes it.
- **`TransformType` is written as `-1`, not left at its default `0`.** Zero is a transform, so an unset record would have quietly drawn one on every Sep warrior — exactly the kind of default this seam exists to make visible.
- **No separate humanoid factory.** A second factory over the same fields would have been the copy this ADR is removing; the twelve call `ObjectInfoPackets.Player` like every other publisher of the record.
- **The one oddity preserved, then investigated.** `HumanAssassin` hardcodes `Extra = false` even when it is summoned. Whether that was a bug is a question about that monster, not about the seam, so the slice made it an explicit argument with a comment instead of an invisible literal. The question has been answered since, and the answer is that it cannot be observed: `MonsterObject.Spawn()` calls `Spawned()` on every entrance, and both `HumanAssassin.Spawned()` and its sibling `HumanWizard.Spawned()` clear their `Summoned` field there, so the field is already false when anything calls `GetInfo()`. Reading it (as `HumanWizard` does) and writing `false` produce the same packet; the difference exists only in the hand-built state the packet tests create, where the field is set and `GetInfo()` is read before a spawn. The field is therefore write-only in production for both classes, and the explicit argument stays so a future change to the spawn rule has somewhere to look.

`PacketConstructionTests` gained a ratchet here: no file under `Server/MirObjects/Monsters` may build `S.ObjectPlayer`, so a thirteenth copy fails a test rather than being found by grep after it has shipped.

## The hero: same record, one more field

`S.ObjectHero` derives from `S.ObjectPlayer`, and `HeroObject.GetInfo()` was a copy of the player's appearance body with the guild line removed and `OwnerName` added. That copy is what made the hero the natural second carrier for this record: the body moved to `HumanObject.BuildAppearanceView()`, which is where the state actually lives, and both packets are now filled by one mapping (`ObjectInfoPackets.Fill`), so a field added to the record cannot reach one carrier and miss the other.

Two things fell out of putting two packets on one record:

- **The record became a `record`.** A player has a guild line and a fishing flag that a hero does not, and `with` is the shortest way to add those without copying the other twenty-eight fields. It also made the split honest: the shared half is the appearance, and the half each carrier adds is the part only it knows.
- **A field the hero leaves unset nearly wrote a null.** `Fill` copied `view.GuildName` into `S.ObjectHero`, and a hero's view leaves it null; `BinaryWriter.Write(string)` throws on null, so the first hero to appear would have thrown `ArgumentNullException` at the socket. The seam now defaults the guild line to an empty string, and the hero test *writes* the packet rather than only reading its fields — every field looked right, which is why the check has to be the write.

## The monster family: fifteen subclasses and one `with`

`MonsterObject.GetInfo()` built `S.ObjectMonster` once, and every subclass that had something to add cast it straight back out:

```csharp
var packet = (S.ObjectMonster)base.GetInfo();
packet.Extra = Summoned;
return packet;
```

That is exactly the shape the consequences above predicted would need a decision: a record with `init` properties cannot be mutated after it is handed back. The answer is the one this migration had already used once: the view is a `record`, and a subclass copies it —

```csharp
protected override MonsterInfoView BuildInfoView()
{
    return base.BuildInfoView() with { Extra = Summoned };
}
```

— so no subclass overrides `GetInfo()` merely to change a field. The overrides that remain are the ones with a different answer: a buried zombie publishes nothing and returns `null`, and those still call `base.GetInfo()`.

Three things came out of measuring the family rather than trusting the estimate:

- **Fifteen, not thirty.** The earlier note said the packet was "mutated by thirty subclasses"; the casts number fifteen, and the rest of the subclasses never touched it. `IntelligentCreatureObject` was one of the fifteen, drawn as a summoned monster.
- **`Extra` and `ExtraByte` are two different flags.** `Extra` is the boolean the client reads as summoned, sitting, stoned or trapped; `ExtraByte` is the stage two bosses carry. They stay two fields because the record mirrors the wire, and merging them would have made a stage look like a boolean.
- **The ratchet is per family.** `PacketConstructionTests` now reads the same way for two of them: `PlayerObject` may not build its own packets, and neither may `MonsterObject` or anything under `Server/MirObjects/Monsters` build `S.ObjectMonster`.

## The four that were one file each

NPC, item, spell and scenery had no subclass mutation and no shared helper to find; each is one record, one factory method and one `GetInfo()` body. Three things in them were worth the pass:

- **An item on the ground is two packets.** `ItemObject.GetInfo()` returned `S.ObjectItem` when it held something and `S.ObjectGold` when it did not. They became two records — `GroundItemInfoView` and `GroundGoldInfoView` — rather than one with an optional amount, the same call ADR-0013 made for the market's page count, for the same reason: an optional field invites a caller to fill it in where it is ignored.
- **The stack count stayed on the object.** The client draws "Potion (3)" from the name, and `ItemObject` already formatted the count into it. Moving that into the seam would have put text formatting in the class whose whole job is naming bytes, so the record carries the finished name.
- **A spell's location is a decision, not a copy.** A ground-targeted spell is drawn at `CastLocation`; a trap is drawn at `CurrentLocation` and carries one boolean. The record arrives already positioned, because which location matters is the object's knowledge, not the seam's.

`PacketConstructionTests` gained the matching check: nothing under `Server/MirObjects` may build `S.ObjectNPC`, `S.ObjectItem`, `S.ObjectGold`, `S.ObjectSpell` or `S.ObjectDeco`.

That closes the `GetInfo()` half of the migration. Every object that describes itself publishes a record, and `ObjectInfoPackets` is the only place those description packets are written. The hostile/self packet names that were the other half of that sentence are out of the object model now too — `ActionPackets` in the network layer names them (docs/adr/0015), and ADR-0007's animation indices are the enum that reaches them. What remains of the older line is the roughly 240 other `new S.*` sites, still migrated one packet at a time as ADR-0009 set out.

