# Effects from a lifecycle path are applied straight away, not parked

## The question, as ADR-0010 left it

ADR-0010 stopped the trade cluster at `TradeCancel`:

> It is reached from `Logout`, `Moved`, `Teleport` and `Turn` — `void` overrides and lifecycle calls inside the object model, none of which has a return path to the connection. Returning an outcome from it would work for the one caller that is a request (`C.TradeCancel`) and leave the other four holding effects nobody applies. Converting it means giving the domain somewhere to park effects until the network layer drains them, which is a decision about the seam, not a continuation of this one.

So the question is narrow: **when an operation has no caller to hand its outcome back to, how do its effects reach the client?**

## Options

**A — a pending list on the player, drained by the network layer.**
`PlayerObject.Emit(effects)` appends to a `List<ItemEffect>`; `MirConnection.Process()` drains it after the receive loop and before the send loop. The object model gains a field and a method; the network layer gains one drain call. It is the textbook answer: the domain produces, the adapter delivers, and the two never know each other's names.

**B — the object model applies the effects itself.**
`PlayerObject.EmitEffects(effects)` calls `ItemEffectPresenter.Apply(effect)` for each. No queue, no drain point, no new state. The presenter is still the only place that names a packet; it simply has two callers now — the adapter, for a result it was given, and the object model, for an effect it cannot return.

**C — leave those flows enqueuing packets directly.**
Status quo. Five flows (`TradeCancel`, `CancelItemRental`, the death curse refresh, the two divorce ring refreshes) stay unreachable, and the last packet-shaped sites in the object model stay there.

## Why A is not the answer

A is what this was expected to be. Two facts about the code decide against it.

**First, the drain point that A needs is the one place that is already gone when `Logout` needs it.** The logging-out player is the actor who emits the cancel, and `Logout` ends with `CleanUp()`, which sets `Connection = null` — deliberately, because the session is over. A drain at the end of `MirConnection.Process()` runs *after* `Logout` returned, so by then the actor's own effects have nowhere to go. Those are not incidental packets: they are the `S.RetrieveTradeItem` the owner needs to see its item back in the bag, and the `S.TradeCancel` that closes the window. Today they are enqueued inside `Logout`, before `CleanUp`, and they reach the client. A would silently drop them.

The routing would still be right — the presenter sends through `effect.Recipient`, not through the actor — so the *partner* would hear. Only the player who is leaving would be told nothing. That is the wrong half to lose.

**Second, the other drain point is a tick late.** `Logout` is not only a request: `Envir` times a player out and logs them out from the world loop, after the connections have been processed. An effect emitted there waits for the next main-loop iteration, and by then the connection is usually gone from `Connections` entirely, so the next iteration never drains it.

A could be repaired — drain inside `Logout` before `CleanUp`, add a second drain in the world loop, keep a global list of orphans. Every one of those repairs moves A closer to B, and each one adds a way for an effect to be delayed or lost. The property A is supposed to have (nothing is delivered late) is exactly the property it cannot guarantee here.

## Why B is acceptable

The objection to B is layering: the object model naming something under `Server/MirNetwork`. That layer is already crossed. `HumanObject` holds `public MirConnection Connection`, `Enqueue` calls straight into it, and 434 sites in `PlayerObject` still name `S.*` types. B does not add a direction; it removes packet names from the five remaining legacy sites and keeps the one rule that has been enforced throughout this migration: **`ItemEffectPresenter` is the only place an outgoing packet type is written.**

What B does not do is make the domain independent of the network. Nothing in this codebase is, and pretending otherwise would be a bigger change than this ADR is worth.

## The decision

1. An operation with a caller that can carry a result **returns** `OperationResult`, and the adapter applies it. Unchanged.
2. An operation with no such caller **applies its own effects** through `ItemEffectPresenter`. `HumanObject.EmitEffects(params ItemEffect[])` is the single entry point, so the five legacy sites read as one kind of thing — it moved down from `PlayerObject` in [ADR-0016](0016-a-bag-has-one-client.md), which also had to answer who hears an effect emitted by a body whose client belongs to somebody else.
3. `ItemEffectPresenter` stops taking an actor for these: `Apply(ItemEffect)` requires `effect.Recipient` and does nothing without one. Emitted effects name who they are for, because there is no actor to fall back on.
4. No queue, no drain point, no new state on the player. Delivery is synchronous, as it is today.
5. Reversibility: `EmitEffects` is one method. If a queue is ever wanted for another reason, the five call sites change and nothing else does.

## Consequences

- `TradeCancel` is converted. Its three packets become `ItemDeleted`, `TradeItemReturned` and `TradeCancelled`, and the exception ADR-0010 recorded — "`TradeCancel` sends that echo itself, because there is no request to echo" — is retired: the presenter owns that echo again, and it is applied by the object model rather than returned.
- The behaviour is unchanged, and the existing trade tests prove it: they call `TradeCancel` directly and assert the packets, and not one assertion moved. The only new test is the mailbox branch, which could not be driven — `MailInfo.Send()` needs a live mail store, and the harness has none.
- `ItemEffect` gains `From` and `To`, the two slots a move crosses, because `S.RetrieveTradeItem` carries them and there is no request to read them from.
- The five flows are unblocked: `TradeCancel` now, the rental cluster and the three refresh sites next, without another decision in between.

## The one rule that keeps biting

`EmitEffects(effect)` sends to `effect.Recipient`, never to the object it was called on. `player.EmitEffects(ItemEffect.ItemDeleted(this, item))` therefore tells *the caller* about an item that left *somebody else's* bag, and it compiles and it is wrong. The factories that serve returned results (`Refreshed(item)`, and every other one without a `told` parameter) leave `Recipient` null, which `Apply(actor, result)` fills from the actor and `Apply(effect)` — the one this ADR is about — does not, so a null recipient means the effect is dropped without a word.

Both halves have now been hit for real: `ReplaceWeddingRing` dropped three ring refreshes that way, caught by the two divorce tests, and `@CLEARBAG` sent a bag-clear to the wrong player, caught by nobody because that command has no test. The rule is short enough to state and easy enough to forget, which is why it is here rather than only at the two sites.