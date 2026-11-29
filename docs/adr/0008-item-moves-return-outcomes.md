# Moving an item between two grids returns an outcome, and the request is the echo

ADR-0002 established the shape for item operations: the domain returns `OperationResult`, and `MirConnection` is the only place that turns it into packets. It covered `MergeItem`, `SplitItem` and `CombineItem`, which are one-player operations whose effects are worth describing.

Four moves between grids are the same shape with one difference that decided the design: `DepositTradeItem`, `RetrieveTradeItem`, `StoreItem` and `TakeBackItem`. Each used to build its own echo packet — `S.DepositTradeItem { From, To, Success }` and its three siblings — with five to nine bare `Enqueue(packet); return;` exits. The rule that refused a request existed only as the position of the `return`. All four now return `OperationResult`, and their rules moved into two pure modules: `ItemTradeRules` and `ItemStorageRules`.

The difference is what the packet *is*. `S.MergeItem` describes what happened, so ADR-0002 needed effects to carry it. These four packets are echoes of the request — `From`, `To` and a success flag, nothing the caller did not already send. `MirConnection` holds the request, so it builds the echo itself:

```csharp
var result = Player.DepositTradeItem(p.From, p.To);
Player.Enqueue(new S.DepositTradeItem { From = p.From, To = p.To, Success = result.Success });
ApplyItemEffects(result);
```

That is why this change adds no `ItemEffectKind`. Inventing a "moved" effect would have carried `From` and `To` back to a caller that already had them — the same argument ADR-0002 used to reject a payload of affected item references. These four moves produce no effect at all today; `ApplyItemEffects` is called anyway so a future hint has one home.

The storage pair also had a duplication worth naming. `ResolveStorageAccess()` already answers "is the stash window open, is the player standing at the right merchant, is the password satisfied" and its comment claimed it was "used by every item operation" — but `StoreItem` and `TakeBackItem` still repeated those three checks inline. They now call it, so the comment is true.

## Constraints that shaped the rules

- The check order inside each module is the order the original code used, so a request that breaks two rules is still refused for the same one as before.
- Two asymmetries are deliberate and tested: a `DontTrade` item cannot be deposited but can be retrieved, and a `DontStore` item cannot be stored but can be taken back. The binding blocks the movement *out of the player's hands*, not the return.
- The stash array is longer than the part a player has unlocked, so the storage rules take the account's own "is this slot usable" check rather than testing the array length. Testing the length would have made the upper grid slots silently usable.
- Four reasons are new: `InvalidInventorySlot`, `InvalidTradeSlot`, `TradeSlotOccupied` and `StorageSlotOccupied`. `InvalidGrid` was not reused for a bad slot index because it means "that grid type does not exist"; conflating the two would make a test unable to say which rule refused. `InvalidStorageSlot` already existed and already had producers, so the storage module reuses it rather than adding a synonym.

## Consequences

- `PlayerObject` no longer names `S.DepositTradeItem`, `S.RetrieveTradeItem`, `S.StoreItem` or `S.TakeBackItem`: 550 `Enqueue` calls became 519, and 138 distinct packet types became 134.
- The failure reasons are server-side. The wire carries the same `Success` flag it always did, so the client cannot tell this changed.
- `TradeCancel` calls `RetrieveTradeItem` to put an item back and already ignored failure; it now ignores a return value instead of nothing, which is the same behaviour written down.
- What is left of the trade cluster is `TradeGold`, `TradeItem` and `TradeConfirm`. They need a dimension this change does not have: their packets go to the *partner*, so an outcome would have to say who it is for. `S.LoseGold` to the actor plus `S.TradeGold` to the other player is not one effect on one object.
- The wider candidate — `PlayerObject` naming 134 packet types and 519 `Enqueue` calls — is untouched. This closes the grid-to-grid moves, not the packet seam.
