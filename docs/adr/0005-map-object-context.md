# A map object takes the slice of the world it needs

`MapObject` could not be constructed without the running server: its `ObjectID` came from `Envir.ObjectID`, a static counter, and its time and randomness came through a `protected static Envir Envir => Envir.Main` shim. That single field initializer is why the object model is untestable — every test double would still have to be born inside a live world.

`MapObject` now takes an `IWorldContext` — the clock it reads, the `RandomProvider` it rolls against, and `uint NextObjectId()` — and allocates its id from that. `Envir` implements the interface, so the parameterless constructor still resolves to `Envir.Main` and not one of the sixty subclasses changed. The thirty-one static reads inside `MapObject` became `Context` reads.

This is deliberately one step, not the destination. `Envir` itself is unchanged: it still owns the world, the database, the clock and the login path. The subclasses were then migrated by the clock and the random source, which are the two reads that actually belong to the interface: they went from 2,347 static reads to 30 in seven files, and `Envir.*` inside `Server/MirObjects` from 2,949 to 645. `Now` followed into the interface and took its eleven reads with it.

`GetMonsterInfo` was the first lookup to move: sixty-three call sites now ask the context, and the interface carries both the index and the name overloads. Thirteen calls that use the other overloads — the `(ai, effect)` pair and the strict-id form — stayed on `Envir`, because adding every overload to a narrow interface defeats the point.

`GetPlayer` and `GetItemInfo` followed: 59 of their 68 call sites now ask the context. The nine that did not are exactly the ones the compiler rejected — static context, field initializer, or a call shape the interface does not carry.

`GetCharacterInfo`, `GetMap` and `GetMapByNameAndInstance` came next and behaved differently: 46 of 73 moved. The 21 that stayed are almost all in `NPCSegment`, which is a script surface built out of static methods — there is no instance to hold a context, so those calls keep reading the server until the script evaluator is given one. `Envir.*` inside `Server/MirObjects` went from 2,949 to 466 across these steps.

The collections were then attacked by purpose rather than by type: the object model is not given `MonsterCount` or `Conquests`, it is given `MonsterSpawned()`, `MonsterDespawned()` and `ConquestByIndex(index)`. The first two removed all eighteen raw `++`/`--` on a global counter; the third moved only two of twenty-eight call sites, because the rest live in the same static script surface. The tally and the lookup are now named operations the object model can be held to, which is the point — an object can no longer read the world's monster count or walk the conquest list.

`NPCSegment` was the reason so much of that lookup migration stalled. It is an instance class, but it reached the world through the same `protected static Envir Envir => Envir.Main` shim `MapObject` used to have, so nothing inside it could be given a context. It now holds a `readonly IWorldContext _context`, exposed as `Context`, with a constructor overload that accepts one; the extraction of the script grammar became testable for the first time. All of its 125 static reads moved to `Context` except two — the shim itself and a genuinely static helper.

Finishing that required the last purpose-named members: `Lights`, `OnlinePlayerCount`, `OnlinePlayers`, `HasTimer`/`TimerAt`/`SetTimer`/`RemoveTimer`, `BroadcastToAll`, `CountMapObjects`, `GuildByIndex`, `GetGuild`, `GuildTerritories`, `CreateFreshItem`, `CreateDropItem`. Note what they are not: no property hands out `Timers` or `Objects` or `Players`, so the object model can raise a timer, count matching objects and read the online roster without being able to mutate any of them. `Envir.Lights` had to become a property rather than a field to satisfy the interface, which is the only place the interface forced a change on `Envir` itself.

`Envir.*` inside `Server/MirObjects` went from 2,949 to 205. What is left is not a per-object concern and does not belong in this interface: 101 of the 205 are `PlayerObject` reaching for account loading, mail ids, ranking, drops and reloads; the rest are `GuildObject`, `ConquestObject` and `NPCScript` administering the world they implement. Widening `IWorldContext` to carry those would make it a mirror of `Envir`, which is the thing this ADR exists to avoid. The boundary is: the object model reads the world through the context, and the world's own administration stays on the world. Splitting that administration into modules of its own — persistence, ranking, mail, guild store — is a separate decision.

A test builds a segment against a fake context. It is a weak assertion — construction does not throw — but it is the assertion that could not be written before, and it is the one that keeps the constructor honest.

The 30 holdouts are not laziness: a static method has no instance to hold a context, and a field initializer runs before the constructor assigns one. They are listed by name in a test, so the migration cannot regress and the list can only shrink.

## Consequences

- `ObjectID` is now assigned in the constructor rather than a field initializer, so constructing with a fake context yields a different id sequence — which is exactly what the test asserts.
- `RandomProvider` comes from the context, but the provider itself still funnels to a static thread-local `Random`. Routing randomness per instance is a further step.
- Subclasses kept reading the static shim until they were migrated; the shim must stay until the last of them is, and the remaining lookups are what keeps it alive.
- `Envir.Now` is a separate property from `Envir.Time` and is still read statically 77 times inside the object model; adding it to the interface is the obvious next line, not part of this one.
