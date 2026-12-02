# ADR-0013 — A view is pushed, not returned

**Status:** accepted, first instance implemented (`MarketView`, `MarketPageView`)
**Context:** ADR-0002 moved every *outcome* out of `PlayerObject`; this is the other half of the packets, the ones that carry no outcome at all.

## The problem

`PlayerObject` still names about ninety packet types. A large share of them are not answers to "may I?" but drawings of state:

- the trust merchant's window (`S.NPCMarket`, `S.NPCMarketPage`)
- the game shop (`S.GameShopInfo`, `S.GameShopStock`)
- fishing (`S.FishingUpdate`, sent to everybody in range)
- the quest list and a quest's progress (`S.CompleteQuest`, `S.ChangeQuest`)
- the mailbox (`S.ReceiveMail`), storage (`S.UserStorage`), the NPC's own panels (`S.NPCRefine`, `S.NPCUpdate`)
- a mentor's or a lover's status line (`S.MentorUpdate`, `S.LoverUpdate`)

They share three properties that make `OperationResult` the wrong carrier:

1. **No verdict.** There is no success flag, no refusal, and no reason. `OperationResult.Success` would always be true and always be ignored.
2. **A payload, not a fact.** What is drawn is a *projection* of several fields or a list built at that instant — one page of a search, an equipment grid, four fields of somebody else's status. `ItemEffect` holds `Item`, `Grid`, `Amount`, `Minutes`, a text key and two players. It fits none of these without growing a field per feature, and a type that holds every feature's payload is a type that says nothing.
3. **The client may not have asked.** Half of them are pushed after a change the client did not request (a trade changed the search results; a player started fishing). There is no request to echo, so the "the adapter echoes the request" rule does not apply either.

## The decision

**A view is emitted, not returned.** The object model builds a plain data object, says when it changed, and hands it to the seam; the seam names the packet. Concretely:

1. A view is a small class in `Server.MirObjects` (`ServerViews.cs`) with `init` properties and no behaviour — `MarketView`, `MarketPageView`, and whatever else earns one.
2. `PlayerObject.EmitView(view)` is the only way out, and it exists in two overloads, one per view type. It is the sibling of `EmitEffects` (ADR-0011) and is used even when the operation *does* have a caller, because a view is not the operation's answer.
3. `ViewPresenter` (`Server.MirNetwork/ViewPresenter.cs`) is the second packet seam. `ItemEffectPresenter` answers "what happened"; `ViewPresenter` answers "what does the window show". The two are separate classes so that neither grows the other's vocabulary, and both are the only places a packet type is named.
4. A view is emitted **at the point in the code where the state is final**, not returned to the caller. That keeps the ordering the old code had and keeps `OperationResult` about permission.

## Consequences

- `OperationResult` never grows a view field, and `ItemEffect` stays a description of what happened to items and money. This is the whole point: the failure mode being avoided is `ItemEffect` becoming a union of every feature's payload.
- An operation that refreshes a view on its way through does not have to return it. `MarketSearch` is called by six market operations to rebuild the listing; each of them keeps returning its own outcome, and the refreshed window goes out where it always did.
- The seam is testable and is: `ViewPresenterTests` asserts that a view becomes the packet that carries it. The projection was the other half, and this ADR recorded it as untested for a reason that turned out to be wrong; see "The projections, tested" at the end.
- Multi-recipient views get no new machinery. The object model already decides who is in range (`Broadcast`), and a view send is one call per recipient: the domain owns *who hears it*, the seam owns *what bytes*. ADR-0010's recipient rule is unchanged and unnecessary here, because nothing is queued or returned.
- The migration order is by payload risk, not by packet count: views whose payload is a list (market, mail, storage) first, then the four-field status lines (mentor, lover), then fishing, which is the only one that also needs the broadcast split.

## What the first implementation found

`S.NPCMarket` and `S.NPCMarketPage` turned out to be a projection of state the player already keeps: `Search`, `UserMatch` and `PageSent` are fields on `PlayerObject`, so the view is assembled at the end of the method that had been assembling the packet, with no new plumbing. Two things were worth naming:

- **The page count is not symmetric.** The full window carries `Pages`, the single page does not, because the client already knows. Two view types rather than one optional field: a packet that sometimes carries a count invites callers to fill it in where it is ignored.
- **The view travels through an internal caller.** `MarketSearch` calls the builder, and so do six operations. Under the old shape that was invisible; under this one it is the reason the view cannot be a return value. This is the third time ADR-0011's "an operation may not send, but it may hand over" has had to be restated — here for data rather than for effects.

## The second batch: storage and the mailbox

Three more views followed with no new decision needed: `StorageView`, `StorageSizeView`, `MailView`. What they added was evidence that the split is the right shape.

`S.UserStorage` carried a comment — *"Should be no alter before being sent"* — which is the whole reason it was inline: the packet held the account's array by reference, and the client draws every cell from it. A view that holds the same reference keeps that property and makes it visible instead of commented.

`S.ResizeStorage` goes out from two places that are not purchases at all: the purchase (`@` command block, still inline) and the per-tick expiry sweep in `Process`, where a paid expansion simply runs out. That is the clearest argument for a view having no verdict: the same drawing is produced by a purchase and by the passage of time.

`S.ReceiveMail` is the case ADR-0010 predicted would be awkward — the mailbox list is assembled by `MailInfo.Send` for the recipient and by `GetMail` for the owner — and it turned out unremarkable: `GetMail` already built a `List<ClientMail>` before naming the packet, so the view is that list under a name.

The overload count did not justify a dispatch switch. Five `EmitView` overloads and five presenter methods are more lines than one `switch (view)`, but a view with no arm is a compile error rather than a silently dropped packet, and that is worth the lines.
## The batch that was supposed to be the awkward one

The lover and mentor lines are the reason I put this family off for three turns. `S.MentorUpdate` carries a name, a level, an online flag and an experience total; `S.LoverUpdate` carries a name, a date, a map name and a day count. Neither fits a field on `ItemEffect`, and I had argued that adding one per feature is how that type stops meaning anything.

With views as their own carrier, both are two lines each: the record is the packet's fields under a name, and `EmitView` is the same call the market uses. What made them look hard was the missing carrier, not the payload. Worth writing down, because "this does not fit the current seam" and "this is hard" are different claims and I had been treating them as the same.

Two things the code had to be careful about:

- **Three shapes, one record.** The lover line says "nobody" (empty name, zero days), "somebody offline" (name, empty map) or "somebody online" (name, map title) — the empty strings *are* the discriminator. Collapsing that into an enum would have been tidier and would have moved a wire detail into the domain. The record keeps the strings and the seam copies them.
- **The recipient is sometimes the other player.** `LogoutRelationship` and `LogoutMentor` tell *the other side* that somebody went offline. Those stay `player.EmitView(...)` — the same shape the `player.Enqueue(...)` had — because a view has no `Recipient` field to set. Who hears it was already decided by the domain; this only moves who builds the bytes.
## The last one with a design question in it: fishing

Fishing was the only view that also went to bystanders, and it is where `Broadcast` had to learn about views. `MapObject.Broadcast(Packet)` walks the players in range; `BroadcastView(FishingView)` walks the same list and calls the presenter per recipient. That split is the point: the object model still owns *who hears it* — the range walk, the `this` skip, the data range — and the seam owns *what bytes*. Nothing about the recipient rule in ADR-0010 had to change, because a view is not queued and not returned; it is sent.

Two details worth keeping:

- The builder mutates. `GetFishInfo` advanced `FishingProgress` before returning the packet, so the view builder had to keep doing that (`BuildFishingView`). A view is data, not a pure function of state, and pretending otherwise would have quietly changed when the progress figure rolls.
- Two of the seven sites were `Enqueue(x); Broadcast(x)` with two separate calls to the old builder. They now build once and send twice, which is identical on the wire and makes the fact that both sides see the same drawing explicit rather than incidental.
## The request whose answer was split across two files

`NewHero` had been written off as blocked: three of its answers were built in `PlayerObject` (4, 6, 10) and the other five in `Envir.CanCreateHero` (0, 1, 2, 3, 5), so one outcome could not be named until both halves were visible. The reason for deferring it was that `Envir.cs` is being edited on another work line — but *that file is being edited* is not the same as *those lines are being edited*. The other line's hunks sit at lines 184, 2463, 2504 and 3879; `CanCreateHero` is at 4492, and neither side touches the other's lines.

So the vocabulary moved in one piece, and the split mattered less than what came out of it:

- **One name per answer.** `HeroCreationOutcome` replaced eight bare numbers at seven call sites. The numbers are the client's, and they have a gap — 7 to 9 unused, 10 meaning success — that no reader of `Result = 10` could have guessed. The table is in `ViewPresenter.HeroCreationCode`, and its `default:` arm throws, so an outcome added later cannot reach the wire as an unearned zero.
- **The check stopped sending.** `CanCreateHero` answers `out HeroCreationOutcome reason` and no longer takes a `MirConnection`. It is a question about the world — is this name free, is this class allowed — and the player is what the answer is told to. The connection parameter existed only because there was a socket to write to, which is the same confusion between *deciding* and *sending* that this ADR is about.
- **The two halves stayed two halves.** The name and class checks are the server's, because only it has the character list; the hero limit and the bag check are the player's, because only it has a roster and an inventory. Both now answer in the same vocabulary and one call site decides what to draw.

## Where the migration stops

It doesn't. `PlayerObject` builds no packet at all now, and `PacketConstructionTests` is the ratchet that keeps it that way: the allow-list it reads is empty, and an entry added to it is a debt that the staleness check will not let rot.

The last five were the GM dispatcher's, and this ADR wrote them off twice over, both times wrongly.

First it said the sites were blocked because that whole `@`-command block was being lifted into `Server/MirEnvir/GmCommands.cs`. In the end the GM work built a *separate* management surface — a loopback socket with its own actions — and deliberately kept the `@` commands, because the panel's fallback path injects them as chat. The block stayed exactly where it was, and converted in place:

- **The announcement** became a `SpeechView`, which taught the world context a second `BroadcastToAll`. That is the one view in the game whose recipient set is everybody online, and only the world knows who that is, so the loop belongs there — the map-level `BroadcastView` had no equivalent at world scope until this.
- **The two awakening refreshes** became `ItemEffect.RefreshedTo(this, item)`. `Refreshed(item)` would have gone nowhere: ADR-0011's rule is that `EmitEffects` sends to the effect's recipient and never to the call target, which is exactly the bug this ADR's own migration hit once already in `ReplaceWeddingRing`.
- **The gold and the two sizes** needed nothing new but one name: `GoldSpent` and `StorageSizeView` already existed, and only `InventorySizeView` had to be added beside its storage sibling.

Two lessons, because both cost a wrong guess that sat in this document for several batches:

1. "That file is being edited" is not "those lines are being edited" — see the `NewHero` section above. The edit regions have to be checked, not assumed.
2. "That block is moving" is not "that block will move". A plan on another work line is not a fact about this one. Four of the five sites were already covered by seams this ADR had built for other reasons; only the announcement needed a new one, and it needed one because of what it is, not because of where it lives.

## The other class with packets in it: the guild

`PlayerObject` was not the only object that built packets. `GuildObject` built seventeen of its own — the roster entry, the status line, the notice refresh, the experience bar, the buff window, the storage gold — behind a helper called `SendServerPacket(Packet)`, which is the same hole this ADR removed from `PlayerObject`: a method that takes bytes and forwards them to every member. Any caller could hand the guild a packet, and the guild would deliver it without knowing what it was.

The guild is also the second multi-recipient view set, after fishing's bystanders. A drawing that every online member of one guild sees has one recipient rule: walk the roster, one member at a time, skipping the members with no player behind the record. `GuildObject.SendView(view)` owns that walk in one place — a private `SendToMembers(Action<PlayerObject>)` — and the seven overloads are one line each. The walk had already been copy-pasted three times (gold, items, speech) before this batch and would have become seven; the packets were the symptom, and the duplication is what the change is really about.

Two views were missing and were added: `GuildStatusView` (thirteen fields of the status line) and `GuildExpGainView` (one number). Everything else reused what was already there: `GuildMemberChangeView` (seven sites: a member coming online or going offline, a member moved to another rank and the notice the other members get for it, a rank added, its options changed, its name changed, and a member removed), `GuildNoticeView` (the `update = -1` "ask for it again"), `GuildBuffListView` (three: a buff bought, a buff activated, all buffs removed), `GuildStorageGoldView` (the guild itself paying the activation fee), and that same gold view from nine places in the NPC scripts — buying, extending and repairing conquest property spends guild gold, and the script has the guild in hand, so those became `player.MyGuild.SendView(...)`.

The status line is the exception that proves the rule. It carries the member's rank name, the options it grants and its rank id, so two members of one guild are sent different drawings. `SendGuildStatus` therefore builds one view per member and sends it to that member through the presenter; it does not go through `SendView`, because there is no single drawing to broadcast.

`SendServerPacket` is deleted. That is the point of the batch: the class can no longer be handed bytes, so the next change cannot reintroduce the old shape by passing a packet.

One byte changed, and it is a correction rather than a move. `GuildStorageGoldView.Name` had no default while the packet's field defaults to `string.Empty`, so a gold drawing from the guild itself travelled as the null-string encoding (`0xFF`) instead of the empty string the code wrote before views existed. The client reads the name only for the two member-initiated types, so nothing broke; the field defaults to empty now, and a test pins it.

What is left in the class: `S.ColourChanged` in `RefreshStats` is an announcement, not a window. That is the colour family's turn — `S.ColourChanged` is built in one other file and `S.ObjectColourChanged` in three — and the NPC scripts' `GuildNameRequest` and `GuildRequestWar` are "ask the player something" pushes, not state.

The ratchet grew a third list: ten guild window types, whose only namer is `ViewPresenter`, except `GuildStorageItemChange`, whose request echo the connection still builds because the packet carries nothing the request did not (ADR-0008). Tests went from 541 to 546: four on the guild's walk and its status line, one on the gold view's empty name.

## The projections, tested

This ADR left the projection untested because its state looked hard to build headlessly — "a search with listings, a mailbox with letters". The state is ordinary server state, and these tests already run against the server's own world context: auctions go into `Envir.Main`, letters into `CharacterInfo.Mail`, a spouse or mentor into the character list and the player list. `ViewProjectionTests` now builds each state and asserts what the builder makes of it:

- **The market window** is the first page of the search, and its page count is the whole search's, not the page's; the next page starts where the first ended; the filter is applied before pagination, so a filtered search can fit on one page.
- **The mailbox** is the tail of the box — the newest `Settings.MailCapacity` letters — and each letter carries the mail's item list by reference and the flags the client draws, with the "new mail" prompt cleared once the screen has the box.
- **The lover line's three situations** are one record whose empty strings do the discriminating: nobody has an empty name and map, an offline lover has a name and an empty map, an online one adds the map title.
- **The mentor line** reports the mentor's level and whether they are online, plus the mentee experience.
- What is still untested is projection under concurrent change — every case drives one change at a time — and the client-side drawing of any view, which this repo has no harness for.

Tests went from 608 to 615: three on the market window, one on the mailbox, two on the lover line, one on the mentor line.
