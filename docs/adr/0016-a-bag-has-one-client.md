# A bag has one client, and the network layer names the echoes it hears

ADR-0002, 0008 and 0011 moved the item operations out of the object model: the domain returns an `OperationResult`, the adapter applies it, and a flow with no caller applies its own effects through `ItemEffectPresenter`. ADR-0013 finished `PlayerObject`. ADR-0015 then took the movement, action, presence and life-state announcements. Between them they left one family behind, not because anybody argued for it, but because it lives in the wrong file: `HumanObject` — the base class both `PlayerObject` and `HeroObject` derive from — and the classes that share it still built twenty-five item echoes.

## Why the shared base class was the hard part

`HumanObject` is shared by two bodies that are drawn in different clients. `PlayerObject.Enqueue` writes to its own connection. `HeroObject` never assigns one, so its `Enqueue` forwards a hand-picked list of packet types to `Owner.Enqueue` instead. That list is the whole reason the shared code could not just be converted: an echo added to `HumanObject` is silently dropped for a hero unless somebody remembers to add the type to the switch in `HeroObject`.

The code already records what that costs, twice:

- `S.RefreshItem` was not on the list, so `TryLuckWeapon` sent it a second time by hand — `hero.Owner.Enqueue(new S.RefreshItem …)` — behind an `if (this is HeroObject hero)`. One fact, two sentences, and the second exists only because the first was dropped.
- `S.GainedItem` was never on the list at all. Nothing in the shared bag code that says "an item arrived" was ever going to reach a hero owner's window.

Both are the same shape as the problem this migration has hit before: the object model is trying to say who hears something by choosing a packet type, and the type is what decides, silently.

## The decision

1. **`HumanObject.ClientPlayer` is the player whose client draws this body's bag and equipment.** A player is itself; `HeroObject` overrides it to `Owner`. It is public, because a test can then say what it means without reflection, and because the remaining shared-base sites — buffs, elements, durability, the hero panels — have the same question and now have one answer to reach for.
2. **The item echoes name that client in the effect.** `ItemEffect.ItemDeleted`, `RefreshedTo`, `DurabilityRestored` and the new `Gained` all take the recipient; `HumanObject` grows four one-line helpers (`EmitItemDeleted`, `EmitItemRefreshed`, `EmitDurabilityRestored`, `EmitItemGained`) so a call site reads as what happened rather than as plumbing. The helpers matter for a second reason: an effect that names nobody is dropped by the presenter, which ADR-0011 records being hit twice — spelling the client out is the fix, not a flourish.
3. **`EmitEffects` moves down to `HumanObject`.** The body of the method is unchanged, so `PlayerObject` inherits it; what changed is that the hero has it too, and the four helpers live beside it.
4. **`ItemEffectKind.Gained` is added.** `S.GainedItem` is the arrival counterpart of `S.DeleteItem` and is the same kind of thing: a per-item event the client applies from its payload. It is not a view (ADR-0013) — nothing about it is a drawing of state the client could already rebuild — and it carries the copy taken before the real item is merged into a stack, because the cell has to keep the figure it arrived with.
5. **The three callers outside the object model route through the presenter too.** The two NPC script "take these items" loops and the world's rental-expiry sweep have a `PlayerObject` in hand, so they apply `ItemEffect.ItemDeleted(player, item)`. The rule they demonstrate: the emitter need not be the bag's body, because the effect names the client. Six sites leave the two body classes that way, and they are the reason the ratchet below can say "these four types are named here and nowhere else" apart from the connection's own echo.
6. **`HeroObject.Enqueue` loses `DeleteItem` from its forwarding switch.** The presenter now writes that packet to the owner directly, so the entry was a trap waiting for the next person: the switch would have silently forwarded a type that no longer arrives that way. The other entries stayed until their own batches; ADR-0015's state family took them last, and the method is deleted now — a hero can no longer be handed a packet at all.

## What was rejected

**Passing the effects to `Enqueue` and letting the hero's switch decide.** It preserves exactly the failure this ADR is about — a route that drops what it does not recognise, with no compile error and no test failure. A forwarding list is a second, silent copy of the recipient rule.

**An `ItemEffectPresenter` overload that takes a `HumanObject` and sends through its `Enqueue`.** It reads tidier at the call site and depends on the same list. It would also give the presenter two recipient types for no rule it could not already express: every effect in this family names a `PlayerObject`.

**A hero-specific branch at each site.** That is what `TryLuckWeapon` did, and the second write of the same packet is what it cost. Two sites were enough to show the shape was wrong.

## What the wire does

Unchanged for a player and unchanged for a hero: `HeroObject.Enqueue(S.DeleteItem)` forwarded to `Owner.Enqueue(S.DeleteItem)`, and the presenter now calls `Owner.Enqueue(S.DeleteItem)` — same bytes, same client. The weapon refresh stops being sent twice to the same place and is sent once, in the same order relative to the chat line.

One thing is a fix rather than a move, and it is recorded instead of hidden: an item gained by a hero now tells its owner. Nothing used to tell them, because the type was not on the forwarding list. Whether any production path gains an item on a hero is not established here; what is established is that if one does, the owner's window now hears about it.

## The ratchet, and the comment stripper it needed

`PacketConstructionTests` already held one list: packet type → the file allowed to name it, for the announcements and presence families. It now holds a second list for the item echoes, and the checker takes a set of files per type rather than one. `DeleteItem` has two: `ItemEffectPresenter` for the effects, and `MirConnection` for the echo of the request, which ADR-0008 deliberately left in the adapter because the packet carries nothing the request did not.

The stripper that reads the sources only understood `//` comments. The one dead recipe the object model keeps — the commented-out way to break a mining pick when its durability runs out — is written as a block comment, so adding `DeleteItem` to the list would have failed on a site that is not code. A ratchet a block comment can fool is not a ratchet, so the helper now scans the file and skips line comments, block comments and the comment markers inside string and character literals. That is more code than the four-line version it replaced, and it is the difference between a check that means "no file names this type" and one that means "no file names this type outside a comment".

## Consequences

- Twenty-six `new S.*` sites became effect calls, and one was deleted: thirteen in `HumanObject` (the torch burning out, three expiry sweeps, `ConsumeItem`, seven death drops), two weapon-luck refreshes, one mount feed, one `GainItem`, three hero repairs, two NPC consumes, and two in the world's rental sweep — plus the hero's hand-written duplicate of the weapon refresh, which existed only because the first one was dropped.
- `HumanObject` no longer names `S.DeleteItem`, `S.RefreshItem`, `S.ItemRepaired` or `S.GainedItem`; `HeroObject` names no item echo at all.
- The object model is down to 142 `new S.*` constructions, measured the way this ADR measures them: every construction under `Server/MirObjects`, comments stripped. ADR-0015's closing figure was 151; counted this way the tree had 167 before this batch. The difference is in the counting, not in the migration, and it is written down here so the next count can be compared with something.
- Tests went from 535 to 541: the two new presenter shapes (an item leaving and one arriving are two packets; a restored durability is the repair packet with no sentence), the new ratchet, and three tests for the client a hero's bag belongs to.
- What is left in this corner: `S.DuraChanged` (three sites in `HumanObject`) is the same bag and the same client, but it is a figure rather than an item event and has no effect kind yet; `S.UseItem`, `S.ResizeInventory` and the hero panels are `HeroObject`'s own; buffs, elements and spell toggles are the next families that share the base class. The largest remaining item-adjacent family is guild storage gold (eleven sites), but that is a window rather than an echo, which makes it ADR-0013's territory and a different argument.
