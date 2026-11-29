# Trade slot moves return an outcome, and the request is the echo

ADR-0002 established the shape for item operations: the domain returns `OperationResult`, and `MirConnection` is the only place that turns it into packets. It covered `MergeItem`, `SplitItem` and `CombineItem`, which are one-player operations with effects worth describing.

`DepositTradeItem` and `RetrieveTradeItem` are the same shape with one difference that decided the design. Both used to build their own `S.DepositTradeItem`/`S.RetrieveTradeItem` with a single `Success` flag, and both had five or six bare `Enqueue(packet); return;` exits — the rule that refused the request existed only as the position of the `return`. They now return `OperationResult`, and the rules moved into `ItemTradeRules`: two arrays and two slot indexes in, one `ItemActionReason` out.

The difference is what the packet *is*. `S.MergeItem` describes what happened, so ADR-0002 needed effects to carry it. `S.DepositTradeItem` is an echo of the request — `From`, `To` and a success flag, nothing the caller did not already send. `MirConnection` holds the request, so it builds the echo itself:

```csharp
var result = Player.DepositTradeItem(p.From, p.To);
Player.Enqueue(new S.DepositTradeItem { From = p.From, To = p.To, Success = result.Success });
ApplyItemEffects(result);
```

That is why this slice adds no `ItemEffectKind`. Inventing a "traded" effect would have carried `From` and `To` back to a caller that already had them — the same argument ADR-0002 used to reject a payload of affected item references. Trade moves produce no effect at all today; `ApplyItemEffects` is called anyway so a future hint has one home.

## Consequences

- `PlayerObject` no longer names `S.DepositTradeItem` or `S.RetrieveTradeItem`: 550 `Enqueue` calls became 539, and 138 distinct packet types became 136.
- The failure reasons are server-side. The wire carries the same `Success` flag it always did, so the client cannot tell this changed.
- Three reasons are new: `InvalidInventorySlot`, `InvalidTradeSlot` and `TradeSlotOccupied`. The first two exist because `InvalidGrid` means "that grid type does not exist", not "that slot index is outside the grid" — conflating them would make a test unable to say which rule refused.
- The check order inside `ItemTradeRules` is the order the original code used, so a request that breaks two rules is still refused for the same one as before. A test asserts that a `DontTrade` item is refused when deposited and allowed when retrieved — the binding blocks the trade, not the return.
- `TradeCancel` calls `RetrieveTradeItem` to put an item back and already ignored failure; it now ignores a return value instead of nothing, which is the same behaviour written down.
- What is left of this cluster is `TradeGold`, `TradeItem` and `TradeConfirm`. They need a dimension this slice does not have: their packets go to the *partner*, so an outcome would have to say who it is for. `S.LoseGold` to the actor plus `S.TradeGold` to the other player is not one effect on one object.
- The wider candidate — `PlayerObject` naming 136 packet types and 539 `Enqueue` calls — is untouched. This closes the trade *window* moves, not the packet seam.
