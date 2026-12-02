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

These echoes, and `MoveItem`'s, are pinned by `ConnectionEchoTests`: it drives the connection's dispatch with no socket, and asserts that each reply carries the request's slots and the outcome flag, answering a refused move as well as an allowed one.

The storage pair also had a duplication worth naming. `ResolveStorageAccess()` already answers "is the stash window open, is the player standing at the right merchant, is the password satisfied" and its comment claimed it was "used by every item operation" — but `StoreItem` and `TakeBackItem` still repeated those three checks inline. They now call it, so the comment is true.

`TradeGold` followed, and it is the last member of the cluster that fits this shape. It offers gold to the other player and had three silent refusals — no partner, an amount below one or above the player's balance, and a running total that would overflow a `uint`. It now returns `OperationResult`, its rule is `ItemTradeRules.CheckGoldDeposit`, and the adapter sends the two packets:

```csharp
if (!result.Success) return;
Player.Enqueue(new S.LoseGold { Gold = p.Amount });
Player.TradePartner?.Enqueue(new S.TradeGold { Amount = Player.TradeGoldAmount });
```

The partner reference is already on the player, so the second packet needed no new machinery. The silent refusal is preserved: a rejected offer still sends nothing, because changing that would tell the client something it was never told.

## Constraints that shaped the rules

- The check order inside each module is the order the original code used, so a request that breaks two rules is still refused for the same one as before.
- Two asymmetries are deliberate and tested: a `DontTrade` item cannot be deposited but can be retrieved, and a `DontStore` item cannot be stored but can be taken back. The binding blocks the movement *out of the player's hands*, not the return.
- The stash array is longer than the part a player has unlocked, so the storage rules take the account's own "is this slot usable" check rather than testing the array length. Testing the length would have made the upper grid slots silently usable.
- The gold rules take plain numbers, not the player: `amount`, `alreadyOffered`, `owned`, `hasPartner`. The overflow check sums in `ulong` before assigning to `uint`, which is what the original did so the total could not wrap to a small number.
- `owned < amount` is the check, not `owned <= amount`: offering one's entire balance is allowed, and a test pins it.
- Four reasons are new for the moves — `InvalidInventorySlot`, `InvalidTradeSlot`, `TradeSlotOccupied`, `StorageSlotOccupied` — and three for gold: `NoTradePartner`, `NotEnoughGold`, `TradeGoldOverflow`. `InvalidGrid` was not reused for a bad slot index because it means "that grid type does not exist"; conflating the two would make a test unable to say which rule refused. `InvalidStorageSlot` already existed and already had producers, so the storage module reuses it rather than adding a synonym.

`MoveItem` is the same echo shape one level down: it swaps two slots inside a single grid and its packet is `S.MoveItem { Grid, From, To, Success }`, nothing the caller did not send. It had the fourth copy of the storage-access trio, which `ResolveStorageAccess()` now answers, and its slot rules are `ItemMoveRules`. Two things there are worth naming: a slot past the purchased grid is not a slot even though it is inside the array, so the storage variant takes the account's own "is this usable" check; and moving a slot onto itself is a legal no-op rather than a refusal, because the swap is the operation.

`MoveItem` on the trade grid prepares the window update *before* the swap, exactly where the original called `TradeItem()`. This ADR recorded that as a cosmetic staleness — the partner shown the pre-move arrangement — and got the outcome wrong for the right reason. The update is an `ItemEffect` that carries `Info.Trade` **by reference** (ADR-0010), and the adapter applies it after `MoveItem` has returned, so the packet is built from the already-swapped grid. The partner sees the arrangement after the move, which is what `RearrangingTheWindowSwapsWhatTheOtherSideSees` has pinned since the effect existed. What remains true is the smaller shape the test above it records: a *refused* rearrangement still re-sends the window, with the contents it already had, because the update is prepared before the move is checked.

`TakeBackHeroItem` and `TransferHeroItem` are the same echo shape across the player/hero bag boundary, and they are symmetric enough to read together: `ItemHeroRules.CheckTakeBack` and `CheckTransfer`. Whether the hero exists and is alive stays on the player, because it needs the player; everything else — slots, `NoHero` binding, any rental binding at all, the hero's weight limit — is arrays and numbers in, one reason out.

Two asymmetries there are deliberate and tested. An item bound `NoHero` cannot be transferred *to* the hero but comes back fine, because it is already the player's. And any rental binding at all blocks the transfer, not just one named flag: a rented item does not leave the player for a hero under any flag.

The hero's weight limit is read from its stats by the caller and passed in, so the rule never needs the hero object.

## Where the trade cluster stops, and why

Three trade methods still build their own packets, and they are not a mechanical repeat of the four above:

- `TradeItem()` broadcasts the trade window to the partner — `S.TradeItem` carrying the live `Info.Trade` array, plus `CheckItem` calls that send `S.NewItemInfo`. It is a state broadcast, not the outcome of an operation, and its payload is an array the adapter would only read back off the same object.
- `TradeReply` and `TradeConfirm` are **two-sided**. `TradeReply` sends the same `S.TradeAccept` to each player with the *other's* name; `TradeConfirm` runs the settlement, and on failure sends symmetric chat and `S.TradeCancel { Unlock = true }` to both. One `OperationResult` cannot say "this packet goes to the other player, with my name in it".

The dimension that would unlock them is a recipient on the effect — something like `ItemEffect.Recipient`, set to the partner for the other side, with `ApplyItemEffects` enqueuing to `effect.Recipient ?? Player`. That is a design change with its own questions (does the recipient carry a live `PlayerObject`? who computes the counterpart's name?), and `TradeConfirm` additionally moves items and gold between two players, which needs a two-player harness before anything around it is worth restructuring. Both are a separate decision rather than a continuation of this one.

That decision is written up in [ADR-0010](0010-effect-recipient.md). It answers the three questions above and measures what is actually left: 365 of the remaining `Enqueue` calls send to the actor and need nothing new, so the recipient only unlocks about 25 item-shaped sites — and the two-player harness it asks for already existed as `Tests/ItemSecurity` — red, unwired, and since migrated into `Crystal.Tests`.

## Consequences

- `PlayerObject` no longer names `S.DepositTradeItem`, `S.RetrieveTradeItem`, `S.StoreItem`, `S.TakeBackItem`, `S.TradeGold`, `S.MoveItem`, `S.TakeBackHeroItem` or `S.TransferHeroItem`: 550 `Enqueue` calls became 456, and 138 distinct packet types became 128. `S.LoseGold` stayed named in `PlayerObject` — the trade offer stopped sending it, but nineteen other places still do, so the type did not leave the file.
- The failure reasons are server-side. The wire carries the same `Success` flag it always did, so the client cannot tell this changed.
- `TradeCancel` calls `RetrieveTradeItem` to put an item back and already ignored failure; it now ignores a return value instead of nothing, which is the same behaviour written down.
- **Except that the client was no longer told.** The echo of a retrieve is built by the adapter from the request; the cancel path is not a request, so `S.RetrieveTradeItem` stopped being sent and a cancelled trade left the item nowhere on screen — live on master until it was found while pinning the trade settlement. `TradeCancel` now sends that one echo itself. It is the only packet `PlayerObject` builds for an item move, and it exists because there is no request for the adapter to echo.
- Related hazard, found the same way: `HumanObject.CheckItem`/`CheckItemInfo` forwarded straight to `Connection`, and `HeroObject` never assigns one — so any hero gaining an item would have thrown. Both are null-tolerant now.
- The wider candidate — `PlayerObject` naming 128 packet types and 456 `Enqueue` calls — is untouched. This closes the grid-to-grid moves and the gold offer, not the packet seam.
