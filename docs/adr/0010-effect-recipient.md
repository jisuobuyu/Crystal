# An effect may name who it is for, and the adapter still owns the packet

## The question, as ADR-0008 left it

> The dimension that would unlock them is a recipient on the effect — something like `ItemEffect.Recipient`, set to the partner for the other side, with `ApplyItemEffects` enqueuing to `effect.Recipient ?? Player`. That is a design change with its own questions (does the recipient carry a live `PlayerObject`? who computes the counterpart's name?), and `TradeConfirm` additionally moves items and gold between two players, which needs a two-player harness before anything around it is worth restructuring. Both are a separate decision rather than a continuation of this one.

So: one decision (does an effect carry a recipient at all) and two sub-questions (what the recipient is; who computes the counterpart's name), plus a named prerequisite (a two-player harness).

## What the 442 actually are

The framing that started this — "the remaining 442 `Enqueue` calls are all two-object flows stuck on this decision" — is not what the code says. Measured on `Server/MirObjects/PlayerObject.cs`:

| | count |
|---|---|
| `Enqueue(...)` on the actor | **365** |
| `X.Enqueue(...)` on someone else | 77 |
| … of which `MessageQueue` (a log, not a socket) | 22 |
| … genuinely sent to another player object | **55** |

The 55 divide like this:

| receiver | count | what it is |
|---|---|---|
| `ItemRentalPartner`, `rentalPair[i]` | 13 | **item rental** — a two-player item settlement |
| `TradePair[p]`, `TradePair[o]`, `TradePartner` | 10 | **trade** — settlement and cancel |
| `player`, `hitter`, `DivorceProposal` (one each, `S.RefreshItem`) | 3 | item refresh for the other party |
| `member`, `GroupInvitation`, `GroupMembers[…]`, `CurrentMap.Players[…]`, `playersInRange[…]`, `Context.PlayerAt(i)` | 13 | **group / broadcast** — not item operations |
| `mentor`, `c` | 2 | social request plumbing |

So:

- **365 of the 442 need nothing new.** They send to the actor and the existing `OperationResult` already carries everything they say. They are not blocked on this decision at all, and converting them does not have to wait for it.
- **About 25 are item-shaped two-sided flows** (rental 13, trade 10, ring/durability refresh 3) — that is what the recipient dimension unlocks.
- **The other 30 are social flows** (group, invitations, mentor, chat items). They are two-player, but they are not outcomes of an item operation, and forcing them through `OperationResult` would be the mirror-image mistake of widening `IWorldContext`.

## Sub-question 1: does the recipient carry a live `PlayerObject`?

**Option A — `ItemEffect.Recipient` is a `PlayerObject` (the ADR-0008 sketch).**
The mutator captures the other player before it mutates anything; the adapter sends to `effect.Recipient ?? Player`.
Cost: one field with a null default, plus six `Player.Enqueue` arms in `ApplyItemEffects` (50 lines, eight kinds) becoming `(effect.Recipient ?? Player).Enqueue`. Impact on the 442: none beyond the ~25 above. Reversibility: delete the field and the six defaults, nothing else changes.

**Option B — `ItemEffect.Audience { Actor, Counterpart }`; the adapter resolves the counterpart per kind.**
The adapter holds a table: `TradeAccepted` → `Player.TradePartner`, the rental kinds → `Player.ItemRentalPartner`, the ring refresh → `Player.DivorceProposal`.
Cost: one enum plus a per-kind lookup. Impact on the 442: the same ~25. Reversibility: same.

**Option C — no recipient; two-sided flows keep building their own packets.**
Cost: zero. Impact: the ~25 stay as they are. Reversibility: not applicable.

Two pieces of evidence decide between A and B.

First, **the adapter would be resolving the counterpart *after* the mutator has already cleared it.** `CancelItemRental` is the clearest case: it captures both sides into a local array at the top (`var rentalPair = new[] { ItemRentalPartner, this };`), then works from that array — because by the end of the call the session is torn down and `ItemRentalPartner` is null on both sides, which the existing harness asserts. A lookup table in the adapter would read those fields in their *torn-down* state. The domain is the only place that knows who the other player was, and it knows it before it mutates.

Second, **effects already carry a live domain object.** `ItemEffect.Item` is a `UserItem` — mutable, owned by a player — and the adapter reads it to build packets. A `PlayerObject` on the effect is the same kind of coupling, not a new one. `ApplyItemEffects` runs synchronously in the caller's frame, so there is no lifetime window in which the recipient could be collected or log out mid-effect.

**Recommendation: Option A.** Capture the recipient in the mutator, before the mutation; `ApplyItemEffects` sends to `effect.Recipient ?? Player`. It is the smallest change, it cannot misroute after a teardown, and it points the dependency the same way the existing `UserItem` payload already does.

## Sub-question 2: who computes the counterpart's name?

Every cross-player packet that carries a name carries the **actor's** identity, not the counterpart's:

| packet | payload from |
|---|---|
| `S.TradeRequest`, `S.TradeAccept` | `Info.Name` |
| `S.GuildInvite` | `MyGuild.Name` |
| `S.MarriageRequest`, `S.DivorceRequest` | `Info.Name` |
| `S.MentorRequest`, `S.MentorUpdate` | `Info.Name`, `Info.Level` |
| `S.ShareQuest` | `Name` |
| `S.LoverUpdate` | `Info.Name`, `Info.MarriedDate` |

`ApplyItemEffects` is an instance method on `MirConnection`, and the player whose operation it is is `Player`. So "my name" is always `Player.Info.Name` (or `Player.MyGuild.Name`) inside the adapter.

**Recommendation: the adapter computes it; no effect carries a string.** That keeps the effect vocabulary from growing a `string Name` that would only ever be filled from the actor anyway — the same argument ADR-0002 used to keep an item payload out of the merge result.
### Correction, found while implementing: one packet carries the other player's name

`S.TradeAccept` is sent twice, and the two payloads differ. The partner is told `Name = Info.Name` — mine, as the table above says. The **actor** is told `Name = TradePartner.Info.Name` — the partner's name, which the actor's own fields cannot supply once `TradeInvitation` has been cleared. So the answer above is right for every other name-carrying packet and wrong for this one.

That leaves one open question rather than a settled answer: how does the effect say **whose name** the packet should carry? The candidates, in the same order of preference as above:

1. **`ItemEffect.Counterpart`** — the other player in the flow, as a `PlayerObject`, alongside `Recipient`. The presenter writes `effect.Counterpart.Info.Name` where a name is needed. Still no strings, still captured before the mutation, one more reference on the effect.
2. **Read it off the actor** — `actor.TradePartner.Info.Name` for the actor-side packet. No new field, but it reads state *after* the mutator ran, which is precisely what sub-question 1 rejects a lookup table for.
3. **Put the string on the effect** — smallest diff, contradicts the answer above, and every other kind would then be one change away from carrying strings too.

Recommended: **1**. It is the only one that keeps both properties the rest of this ADR argues for: no strings, and nothing resolved after the mutation.

**Adopted: 1.** `ItemEffect.Counterpart` exists, `ItemEffect.TradeAccepted(told, about)` fills both references, and the presenter writes `Counterpart.Info.Name`. `TradeReply` was the first consumer and its tests assert both directions: the actor is told the name of the invited player and the invited player is told the name of the actor.

`TradeConfirm` followed and needed nothing new: `TradeConfirmed(told)` and `TradeUnlocked(told)` carry only a recipient, because the two packets they stand for — `S.TradeConfirm` and `S.TradeCancel { Unlock = true }` — carry no payload. The settlement was converted with eight tests that were first written against the old `void` signature and passed before the change; only the invocation moved, from a bare call to a call through the presenter, which is what a behaviour-preserving conversion should look like.

One thing the conversion found: cancelling a trade stopped telling the owner where its items went. The echo of a retrieve is built by the adapter from the request, and `TradeCancel` is not a request, so `RetrieveTradeItem` returning an outcome meant the packet was simply never sent — live on master since the trade-window moves landed. `TradeCancel` now sends that one echo itself, because it knows the two slots and there is no request to echo. It is the one exception to "the adapter owns the packet", and it exists because the cancel path has no request. *(Retired by ADR-0011: the presenter owns that echo again, applied by the object model rather than returned.)*

### The window broadcast, and where the seam stops

`TradeItem` was the next consumer, and the first effect to carry a grid rather than one item: one side changes its half of the table, the other side is shown the whole grid again. It became `ItemEffect.TradeWindowChanged(told, items)`, so `OperationResult` grew a `UserItem[] Items` beside the existing `UserItem Item`.

Six cases pin it, written against the old `void` shape and green before the change: depositing, taking back, rearranging, the refusal path, the unlock both sides get whenever the table changes, and the quiet case where nobody is watching. Removing the presenter arm fails four of them, which is the check that they guard the seam rather than the call site.

The refusal path is worth naming, because the conversion preserved it instead of fixing it: `MoveItem` sends the window *before* it checks the move, so rearranging an empty slot still re-sends the grid with contents that did not change. One of the six asserts that, so the resend is now a decision rather than an accident.

`TradeCancel` did **not** follow, and the reason is structural rather than an oversight. It is reached from `Logout`, `Moved`, `Teleport` and `Turn` — `void` overrides and lifecycle calls inside the object model, none of which has a return path to the connection. Returning an outcome from it would work for the one caller that is a request (`C.TradeCancel`) and leave the other four holding effects nobody applies. Converting it means giving the domain somewhere to park effects until the network layer drains them, which is a decision about the seam, not a continuation of this one. Its packets stay where they are, for now.

`TradeRequest` closed the request-shaped half of the cluster. It reports one packet (`S.TradeRequest`, the player being asked is told the name of the one asking — `Counterpart` again) and nine reasons that used to be a bare chat and a return. Two of the nine are silent, because the original said nothing there: the delay between requests, and a target point that is off the map or on a wall. Calling those `SilentFail` keeps the old silence visible instead of turning it into a chat nobody used to receive.

## The prerequisite: a two-player harness exists, and it is broken

ADR-0008 assumed one would have to be written. It existed: `Tests/ItemSecurity`, a tracked console app that built two `PlayerObject`s with `RuntimeHelpers.GetUninitializedObject`, overrode `Enqueue` to capture packets per side, and already asserted two-player outcomes — trade consent locks, rental cancellation escrow, per-side mail. Those twenty cases now live in `Tests/Crystal.Tests/ItemSecurityTests.cs`; the console app is gone, because two test entry points where only one runs is how this rotted in the first place.

Two problems, both found while checking the premise:

1. **It was red.** `dotnet run --project Tests/ItemSecurity` threw at `Program.cs:54`: `Sequence contains no elements`. The check expected `PlayerObject.MergeItem` to emit `S.MergeItem { Success: false }`, which was true *before* ADR-0002 — that ADR moved the echo into `MirConnection`. The harness still encoded the old contract. It had also been dead since ADR-0005: `GetUninitializedObject` skips the constructor that assigns `MapObject.Context`, so every flow that needed the world threw. The migration supplies the context by reflection and reads the returned `OperationResult` instead of the packet.
2. **Nothing runs it.** It is in no solution, and `./build.ps1` does not touch it, so it rots silently. The 256 tests in `Crystal.Tests` never see it.

The prerequisite was therefore not "write a harness" but "**fix it and wire it**" — done: the cases moved into `Crystal.Tests`, so `./build.ps1` now fails when they fail. Two facts had to be supplied to make them run headlessly: `MapObject.Context`, which the skipped constructor would have set, and `RefreshStats`, which is now virtual because it walks equipment, item sets, skills and class base stats that an uninitialised object does not have.

## The decision

1. `ItemEffect` gains `PlayerObject Recipient { get; init; }`, default null meaning the actor.
2. `ApplyItemEffects` sends to `effect.Recipient ?? Player`. No other adapter change; no per-kind mapping table.
3. **No strings on effects.** Counterpart-facing names are composed in the adapter from a player reference — the actor's own for every packet but one; see the correction below.
4. **Sequencing:** the 365 self-sends are unblocked today and proceed independently. The ~25 two-sided sites land only after the migrated security cases are green under `./build.ps1` — which they are, at 276 passing.
5. Scope: **item-shaped flows only** — rental, trade settlement, ring/durability refresh. Group, guild, marriage, mentor and chat-item plumbing stay as they are; they are not item operations, and pulling them in would be the same over-reach ADR-0005 rejected for `IWorldContext`.

## Consequences

- Six arms of `ApplyItemEffects` change. The 22 `MessageQueue` calls and the 30 social sends are untouched.
- Effects now hold a live `PlayerObject`. This is the same coupling as the existing `UserItem` payload, and it is safe only because `ApplyItemEffects` runs synchronously; a future change that queues effects would have to revisit it, and that sentence is here so the future change sees it.
- Reversibility is high: one property, six call sites, no data migration, no wire change. Nothing the client can observe changes unless a packet was previously going to the wrong player.
- **Behaviour changes are exactly the interesting part.** Every flow this touches must keep sending what it sent before, to whom it sent it. Any test added here asserts *routing*: which player's `Enqueue` saw which packet, and how many. A flow that changes who hears a chat, or drops a packet from the partner's side, is a breaking change and has to be called out separately rather than folded into a refactor.
- This decision does not by itself make `TradeConfirm` safe to restructure — the settlement still moves items and gold between two players. It makes the *packets* expressible in the outcome; the harness is what makes the settlement testable.
