# A map object takes the slice of the world it needs

`MapObject` could not be constructed without the running server: its `ObjectID` came from `Envir.ObjectID`, a static counter, and its time and randomness came through a `protected static Envir Envir => Envir.Main` shim. That single field initializer is why the object model is untestable — every test double would still have to be born inside a live world.

`MapObject` now takes an `IWorldContext` — the clock it reads, the `RandomProvider` it rolls against, and `uint NextObjectId()` — and allocates its id from that. `Envir` implements the interface, so the parameterless constructor still resolves to `Envir.Main` and not one of the sixty subclasses changed. The thirty-one static reads inside `MapObject` became `Context` reads.

This is deliberately one step, not the destination. `Envir` itself is unchanged: it still owns the world, the database, the clock and the login path. The subclasses were then migrated by the clock and the random source, which are the two reads that actually belong to the interface: they went from 2,347 static reads to zero, and `Envir.*` inside `Server/MirObjects` from 2,949 to 645 on that pass alone. `Now` followed into the interface and took its eleven reads with it.

`GetMonsterInfo` was the first lookup to move: sixty-three call sites now ask the context, and the interface carries both the index and the name overloads. Thirteen calls that use the other overloads — the `(ai, effect)` pair and the strict-id form — stayed on `Envir`, because adding every overload to a narrow interface defeats the point.

`GetPlayer` and `GetItemInfo` followed: 59 of their 68 call sites now ask the context. The nine that did not are exactly the ones the compiler rejected — static context, field initializer, or a call shape the interface does not carry.

`GetCharacterInfo`, `GetMap` and `GetMapByNameAndInstance` came next and behaved differently: 46 of 73 moved. The 21 that stayed are almost all in `NPCSegment`, which is a script surface built out of static methods — there is no instance to hold a context, so those calls keep reading the server until the script evaluator is given one. `Envir.*` inside `Server/MirObjects` went from 2,949 to 466 across these steps, and to zero by the end.

The collections were then attacked by purpose rather than by type: the object model is not given `MonsterCount` or `Conquests`, it is given `MonsterSpawned()`, `MonsterDespawned()` and `ConquestByIndex(index)`. The first two removed all eighteen raw `++`/`--` on a global counter; the third moved only two of twenty-eight call sites, because the rest live in the same static script surface. The tally and the lookup are now named operations the object model can be held to, which is the point — an object can no longer read the world's monster count or walk the conquest list.

`NPCSegment` was the reason so much of that lookup migration stalled. It is an instance class, but it reached the world through the same `protected static Envir Envir => Envir.Main` shim `MapObject` used to have, so nothing inside it could be given a context. It now holds a `readonly IWorldContext _context`, exposed as `Context`, with a constructor overload that accepts one; the extraction of the script grammar became testable for the first time. All 125 of its static reads moved to `Context`; the shim itself was later deleted outright.

Finishing that required the last purpose-named members: `Lights`, `OnlinePlayerCount`, `OnlinePlayers`, `HasTimer`/`TimerAt`/`SetTimer`/`RemoveTimer`, `BroadcastToAll`, `CountMapObjects`, `GuildByIndex`, `GetGuild`, `GuildTerritories`, `CreateFreshItem`, `CreateDropItem`. Note what they are not: no property hands out `Timers` or `Objects` or `Players`, so the object model can raise a timer, count matching objects and read the online roster without being able to mutate any of them. `Envir.Lights` had to become a property rather than a field to satisfy the interface, which is the only place the interface forced a change on `Envir` itself.

The last 205 went, and the way they went is the useful part. They were not per-object reads at all — they were `PlayerObject`, `GuildObject`, `ConquestObject` and `NPCScript` doing the world's own administration: archived characters, accounts, mail ids, ranking tables, drop reloads, the game shop, the script table. Handing out those lists would indeed have made the interface a mirror of `Envir`. So each became an **operation named for what the caller is doing**, and the world kept the list:

- `CharacterList.Add/Remove` became `AddCharacter`/`RemoveCharacter`; `++Envir.NextMailID` became `NextMailId()`; `Guilds.Any(...)` + `Guilds.Add(...)` became `GuildExists(...)` + `RegisterGuild(...)`.
- `GuildsAtWar.Any(a && b) || GuildsAtWar.Any(b && a)` became `HasGuildWar(guild, enemy)`.
- `Auctions` was walked by one caller, so it got `MatchAuctions(predicate, into)` rather than an enumerable. `FirstAuction`, `AddAuction`, `RemoveAuction` and `HasAuction` were already enough for the rest.
- `OnlineRankingCount[0]++` / `[(int)Class + 1]++` became `PlayerCameOnline(player)` and `PlayerWentOffline(player)`; `Envir.CheckRankUpdate` and `Envir.RemoveRank` became `UpdateRanking` and `RemoveFromRanking`.
- `GameshopLog.TryGetValue` / `[k] = v` / `[k] += v` became `GameshopPurchases` / `SetGameshopPurchases` / `AddGameshopPurchases`.
- Lifecycle went the same way: `Objects.AddLast` + `MobThreads[...].ObjectsList.AddLast` became `RegisterSpawned(obj)`, which also took over the decision of *which* thread a monster runs on — that was never the object's business.

`GuildObject`, `ConquestObject` and `NPCScript` therefore got the same injected-context constructor `MapObject` and `NPCSegment` already had, and `NPCScript`'s three static factories now take the context as their first argument.

**The result: zero.** Not one file under `Server/MirObjects` names `Envir` as a static member any more. What remains is five places that use the running server as a *default*, and they are listed with their reasons in `WorldContextMigrationTests.RunningServerAllowed`: the parameterless constructors of `MapObject`, `GuildObject` and `ConquestObject`, `NPCSegment`'s field initializer (which runs before a constructor can inject anything), and `PlayerObject.CanCreateHero`, which validates a client packet against live connection state and has no context-shaped alternative.

The ratchet is a test, in two layers: no file may read the static clock or random source, and no file may name a static member of the server at all. The allow-list is checked for staleness too, so it can only shrink.

## Consequences

- `ObjectID` is now assigned in the constructor rather than a field initializer, so constructing with a fake context yields a different id sequence — which is exactly what the test asserts.
- `RandomProvider` comes from the context, but the provider itself still funnels to a static thread-local `Random`. Routing randomness per instance is a further step.
- The `protected static Envir Envir => Envir.Main` shim is **gone**. It was the thing that let a class reach the world without holding it, and deleting it forced the last four classes to take a context.
- `IWorldContext` grew to about ninety members doing this, which is the interface's real cost. The payoff is that a map object, a guild, a conquest, a script and a script segment can all be constructed in a test, and the compiler now rejects any new static reach into the world.
- The migration was done by generated bulk rewrites with the compiler as the only oracle, and that approach produced two defects worth naming. One rewrite turned `BroadcastAttack`/`BroadcastRangeAttack` into calls to themselves — a stack overflow on the first swing, silent for several commits because nothing exercised it — and another double-encoded line endings on an already-CRLF file. The attack helpers are now pinned by `AttackPacketShapeTests`, and the diff is checked for line-ending churn before every commit.
