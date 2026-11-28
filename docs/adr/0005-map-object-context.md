# A map object takes the slice of the world it needs

`MapObject` could not be constructed without the running server: its `ObjectID` came from `Envir.ObjectID`, a static counter, and its time and randomness came through a `protected static Envir Envir => Envir.Main` shim. That single field initializer is why the object model is untestable — every test double would still have to be born inside a live world.

`MapObject` now takes an `IWorldContext` — the clock it reads, the `RandomProvider` it rolls against, and `uint NextObjectId()` — and allocates its id from that. `Envir` implements the interface, so the parameterless constructor still resolves to `Envir.Main` and not one of the sixty subclasses changed. The thirty-one static reads inside `MapObject` became `Context` reads.

This is deliberately one step, not the destination. `Envir` itself is unchanged: it still owns the world, the database, the clock and the login path, and roughly 2,870 `Envir.*` reads remain in the subclasses through the retained static shim. Narrowing those is a separate, much larger change.

## Consequences

- `ObjectID` is now assigned in the constructor rather than a field initializer, so constructing with a fake context yields a different id sequence — which is exactly what the test asserts.
- `RandomProvider` comes from the context, but the provider itself still funnels to a static thread-local `Random`. Routing randomness per instance is a further step.
- Subclasses keep reading the static shim until they are migrated one by one; the shim must stay until the last of them is.
