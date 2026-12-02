# The object announces its step, run and swing; the network layer names them

ADR-0009 left the object model naming packets on purpose: the pilot proved a factory is cheap, and "continuing means repeating this per packet". ADR-0014 finished the description half and ended by naming what was left — "the hostile/self packets (`S.ObjectAttack`, `S.ObjectWalk`) are still chosen inside the object model". This is that slice, and it settles ADR-0014's shape rather than inventing one: the object model keeps the decision to announce and the range walk that decides who hears it; the network layer owns the packet name and the field mapping.

## The decision

`Server/MirNetwork/ActionPackets` names the four packets an object uses to announce its own position and attacks: `S.ObjectWalk`, `S.ObjectRun`, `S.ObjectAttack`, `S.ObjectRangeAttack`. It is the only place they are written.

- `MapObject` keeps the four announcement helpers — `BroadcastWalk`, `BroadcastRun`, `BroadcastAttack`, `BroadcastRangeAttack` — and each one is a single call into the presenter followed by the existing `Broadcast`. When to announce, and who hears it, did not move.
- The special cases ADR-0007 left building their packets by hand are gone. The spell a swing is cast through, its level, the direction and location a rare attacker draws at, and the target a ranged attack was aimed at are optional parameters on the helpers now. ADR-0007 withheld those parameters because nobody needed them; the direct constructions did, and with them the last 15 `new S.ObjectAttack`/`new S.ObjectRangeAttack` sites in the object model disappear.
- **Recipients did not move.** `Broadcast` is untouched, including the `player == this` skip and the range walk, so ADR-0010's rule stands. `BroadcastRun` takes a destination because a player's run is announced before `Direction`/`CurrentLocation` are assigned, and because a charging rhino moves one cell at a time.
- **The test seam is the helper, and it needed no new abstraction.** `AttackPacketShapeTests` captures what `Broadcast` receives from a bare object, so the wire shape is still pinned there; `ActionPacketsTests` pins the presenter's fields directly, overrides included; `PacketConstructionTests` gained the ratchet that no file under `Server` names these four packet types outside `ActionPackets.cs`.

## The alternative that was not taken: an intent value

ADR-0009 sketched "objects emit intents, a presenter turns them into packets" as the full version, and this slice could have introduced an `ObjectIntent` class for each announcement. It was rejected for this family:

- every announcement maps one-to-one to one packet, so the intent would duplicate the packet with different property names;
- the object model would allocate the intent and then the presenter the packet, on paths that run for every step and every swing — paying an allocation for no decision;
- the semantic test seam an intent would buy is already had by capturing the packet at `Broadcast`, which is exactly what the shape tests do.

The intent layer earns its keep when one announcement has to become *different or several* packets for different recipients. That is a real question here — a walker already gets `S.UserLocation` from a separate `Enqueue` beside the walk broadcast — but it is a delivery question, not a naming one. It waits for an ADR with a case to prove it.

## The presence family, next door

The same move was applied to the four packets an object uses to say where it is and whether it is there: `S.UserLocation`, `S.ObjectRemove`, `S.ObjectShow` and `S.ObjectHide` — 40 call sites in all. `PresencePackets` names them, and every recipient choice stayed where it was. It is a real choice here, because the same removal travels as an `Enqueue` to the removed player, as `player.Enqueue` to one connection, and as `CurrentMap.Broadcast` to a range with or without an excluded player. None of those call sites changed shape; only the packet name left.

Two helpers came with it: `HumanObject.EnqueueLocation` for the player's own position (19 sites, one of them overriding the direction and cell because the move is announced before the fields are set) and `MapObject.BroadcastShow`/`BroadcastHide`. `BroadcastRemove` already existed and now asks the presenter too.

One view went away. `UserLocationView` and `ViewPresenter.UserLocation` were the ADR-0013 spelling of the same packet, used in three places; with `PresencePackets` naming it, a view record carrying `(direction, location)` was a second way to say one thing, so those three sites call `EnqueueLocation()` and the view is deleted.

## The rest of the movement family

One more batch followed the same rule: turns, shoves, hops, dashes, the failed dash, the dash attack and the two teleport effects — 12 packet types, 23 sites — joined `ActionPackets` (all but the teleports) and `PresencePackets` (the teleports).

- **The player's own echo is a separate method, not a flag.** `UserDash`, `UserBackStep`, `UserDashFail` and `UserDashAttack` travel without an object id because the client already knows which body it is drawing; `ActionPackets` expresses that by taking `(direction, location)` and no object, rather than by an `objectId: 0` convention.
- **The move found two turns that had always carried a zero id.** One is the direct broadcast a pet sends when it cannot follow its master into a map; the other is the `PetTurnView` path, whose comment had recorded the gap since ADR-0013. At the time the zero was preserved rather than fixed, because making the pet actually turn is a wire change and there was no test to hold it. **It is fixed now**: `PetTurnView` carries the body, the recall broadcast names itself, and both go through the same `ActionPackets.Turn`. The client needed no change — `ObjectTurn` has always looked the id up in the object map, which is exactly why the zero drew nothing.
- `MapChanged` and `PlayerUpdate` were left behind on purpose: the first is a whole map description, the second is appearance state. Neither is a movement announcement, and both will need their own shape rather than an argument on this presenter.

## Being hit, dying and casting

The next naming batch took the seven packets that report combat and life state: `S.ObjectDied`, `S.ObjectRevived`, `S.Struck`, `S.ObjectStruck`, `S.ObjectMagic`, `S.Magic` and `S.MagicCast`.

- **Two struck shapes, one story.** `S.ObjectStruck` is what everyone in range draws (body, attacker, facing, cell); `S.Struck` is the victim's own copy and carries only the attacker. `ActionPackets` keeps them as two methods rather than one flag, and both spell out the zero attacker a trap sends.
- **The widest field set so far is `S.ObjectMagic`.** `ActionPackets.Magic` takes target id, target cell, cast flag, level, self-broadcast flag and secondary-target list as options; the caster's own copy is `MagicSelf`, the same pairing as the two struck shapes. `ObjectMagicPacket` stays as the object-model convenience for the common aim-at-that-object shape and forwards to it, because 32 call sites want that shape.
- **Two lifecycle views went away.** `ObjectDiedView` and `ObjectRevivedView` were the ADR-0013 spelling of two packets `PresencePackets` now names; `PlayerObject` calls `BroadcastDied()`/`BroadcastRevived(true)` like every other body, and the views, their `BroadcastView` overloads and the presenter methods are deleted. The range walk is the one `Broadcast` already did, so the wire is unchanged — including the pet marker: the player path still sends type 0, and `HumanAssassin` keeps its explicit type 2.

## Consequences

- Nothing under `Server/MirObjects` names any of the twenty-seven packet types an object uses to announce its movement, action, presence or life state; `ActionPackets` and `PresencePackets` are the only files that do, and the ratchet in `PacketConstructionTests` maps every type to the one file allowed to name it.
- The wire is byte-identical: same fields, same defaults, same recipients. The only object-model change is that the 15 direct constructions are helper calls with the same values.
- The helpers grew optional parameters ADR-0007 deliberately withheld. That is not a contradiction: its reason was "the helper does not expose parameters nobody else needs", and the direct constructions were the somebody.
- `ObjectWalkPacket()` and `ObjectRunPacket()` are gone; `BroadcastWalk()` and `BroadcastRun()` replace them, so the object model never holds a walk packet it could send somewhere else by mistake.
- 151 `new S.*` constructions remain in the object model — 86 fewer than before the announcement, presence, movement and life-state families. ADR-0009's plan still applies: one packet at a time, recipient rule untouched.

## The state family, and the end of the hero's forwarding list

The last family the object model still named itself was a body's own state: a buff arriving, leaving
or pausing, channeling, the elemental orbs, a transform, the binding-shot marker, a delayed explosion
that was defused, and a magic's cooldown. Nine types became `StatePackets`; the tenth, the magic
level-up, already had a `MagicLeveledView` and a presenter arm, so it went there.

- **The presenter returns a value, not a send.** These announcements travel twice from one site — the
  body's own copy, then a range broadcast — and the two copies are not always identical: the
  elemental orb's broadcast copy says `Casted` and the caster's own does not. So `StatePackets`
  builds the packet the way `ActionPackets` does and the object model sends it, which also means
  `Buff.ToClientBuff()` is called once per announce rather than once per recipient set.
- **The body's own copy needed a recipient, not a packet type.** This is where the family met
  ADR-0016: `HumanObject.Enqueue` reaches a player's connection, but a hero has none, and
  `HeroObject.Enqueue` forwarded only a hand-picked list of types to the owner. Every type on that
  list is in this batch — the four buff packets, `MagicDelay` and `MagicLeveled` — so the
  self-copies now go through `EnqueueClient`, which names `ClientPlayer` (a player itself, a hero's
  owner). With nothing left to forward, `HeroObject.Enqueue` is deleted.
- **Two sites relied on the list's absence, and are left alone.** `HeroObject.UseItem` sends
  `S.ResizeInventory` through `Enqueue` and the NPC script sends `S.RemoveMagic` to
  `player.Hero`; both were silently dropped before this batch and are silently dropped now — the
  deletion of the override changes neither, because neither type was ever on the list. Fixing the
  second one is not a move: the client's `RemoveMagic` handler removes from the *player's* spell
  list (it has no field to say whose list it means), so forwarding it would delete the wrong entry.
  That is a new packet or a new field, which is a behaviour change and a separate decision. **It got
  that field later**: ADR-0017 added the flag and restored the hero's send. The bag line is the only
  one of the two still gone.

## Consequences

- The object model names none of these ten types any more; `StatePackets` is the only file that names
  the nine, and `ViewPresenter` the tenth. `PacketConstructionTests` gained the fifth entry in its
  naming table, so the list cannot rot.
- 20 `new S.*` sites in the object model became presenter calls (19 state packets plus the
  `MagicLeveled` in `HumanObject`), and one more in `GmCommands` went through the existing view.
  The object model is down to 96 constructions.
- `HeroObject.Enqueue` is gone. A hero has no connection of its own, and everything it says now names
  who hears it: the item echoes through `ClientPlayer` (ADR-0016), the state family through
  `EnqueueClient`, and the rest is broadcast to the players in range.
- The wire is unchanged: same packets, same fields, same recipients. The two silently-dropped sites
  above are the only places a packet still goes nowhere, and they are recorded rather than altered.

## The leftovers where the seam already existed

After four batches the list of types the object model still built had a shape worth naming: seven of
them had a presenter arm already. Those were never design questions — just sites that were missed —
so they converted without a decision, and the value of the batch is that it closes them:

- **`S.Chat` (4).** Three NPC script `GlobalMessage` actions use the world context's
  `BroadcastToAll(SpeechView)`, which ADR-0013 added for the GM announcement. The mass-revive shout in
  `HumanObject` builds one `SpeechView` and hands it to each player inside double range — the range is
  still the object model's. Four more chat broadcasts *outside* the object model — the web panel's
  `/broadcast`, the world's online-count and line-message timers, and the GM panel's broadcast — went
  the same way, which is why `S.Chat` now has exactly one namer.
- **`S.ObjectChat` (1).** An NPC's random speech over its head is `BroadcastView(ObjectSpeechView)`;
  the overload already existed beside the fishing one.
- **`S.SpellToggle` (3).** FlamingSword expiring, Slaying triggering, FlamingSword starting. These are
  self-copies, so they name `ClientPlayer` — and that makes this a fix, not only a move: the client's
  handler has an `p.ObjectID == Hero?.ObjectID` branch, so it has always been ready to draw a hero's
  toggle, but the hero's forwarding list never carried the packet. A hero's Slaying and FlamingSword
  state never reached its owner's screen. ADR-0016 recorded that the list was a trap; this is one place
  it was also simply wrong.
- **`S.SendMemberLocation` (3).** One per group member plus one for the body that asked. The asker is a
  player by construction — `GetPlayerLocation` returns early without a group, and only players join
  groups — so `ClientPlayer` is correct here rather than convenient.
- **`S.LoseGold` (3) and `S.LoseCredit` (1).** NPC script gold and credit takes, as
  `ItemEffect.GoldSpent`/`CreditSpent`, which have existed since the trade and game-shop work.
  `MirConnection` still builds the echo of a gold *offer*, which is the adapter's job (ADR-0008).
- **`S.UpdateHeroSpawnState` (1).** A hero dying, through `ItemEffect.HeroSpawnState`, which already
  existed for the player's own spawn states.

### What was deliberately left, and why it is not the same

Four types still look like leftovers and are not, because the drawing means something different in an
owner's window:

- `S.MapChanged` (2, in `HumanObject.Revive` and `Teleport`): the client switches *the player's* map
  on it. A hero's copy would move the owner's view.
- `S.Revived` (1, same places): the client clears `User`'s death state and has no hero branch.
- `S.ResizeInventory` (1, `HeroObject.UseItem`): the client resizes the player's bag.
- `S.RemoveMagic` (3): the client removes from `User.Magics`, and the packet had no field saying whose
  list it means. The hero's copy was dropped and forwarding it would delete the wrong entry — a new
  field is a behaviour change, not a move. **It has that field now**: ADR-0017 added a `Hero` flag and
  every removal goes through `HumanObject.RemoveMagicAt`, so a hero's spell leaves its owner's window
  too. This is the one of the four that has since left the list.

All of them were silently dropped before this batch and were written down here so the next pass would
not "fix" them by routing them to `ClientPlayer`. Three still are; the spell removal is not.

### Consequences

- Twenty sites converted: sixteen in the object model and four chat broadcasts outside it. Seven more
  types joined the ratchet's naming table; `S.Chat` and `S.ObjectChat` are named by `ViewPresenter`
  alone, and `S.LoseGold` by `ItemEffectPresenter` plus the connection's echo.
- The wire is unchanged except for one: a hero's spell toggle now arrives, which is the fix above.
- The object model is down to 80 `new S.*` constructions.
- Tests went from 554 to 562: four presenter arms, two effects, the hero toggle and the new ratchet.

## How a body is labelled

One family was left that is about a body without being about what it does: the colour its name is
drawn in, the name itself, and the guild line beside it. Four types, nine sites, and a new small
`AppearancePackets`.

- **Two colours, one figure, two packets.** `S.ColourChanged` is the body's own copy and carries no
  object id, because the client already knows which body it is; `S.ObjectColourChanged` is an
  observer's copy and does carry one. They are not the same packet sent twice: the colour is computed
  by the *observer* — `player.GetNameColour(object)` draws a war enemy differently from a guildmate —
  so the presenter has two methods while the per-observer loop stays in `BroadcastColourChange`.
- **The rename packets are broadcast where they always were.** A pet released by its master or whose
  tame ran out, Snow Wolf King releasing its slaves, and a guild name refreshed during a conquest:
  `S.ObjectName` and `S.ObjectGuildNameChanged`, built by the presenter and sent by the code that owns
  the range walk.
- **Both names default to empty rather than null in the presenter.** They are written length-prefixed,
  so a null would travel as the null-string encoding instead of the empty one — the same detail the
  guild gold view ran into (ADR-0013). A test pins it, because this is the kind of byte nobody looks at
  until a client parses it.

### Consequences

- `AppearancePackets` is the only namer of the four types; the ratchet's seventh list says so.
- The object model is down to 71 `new S.*` constructions.
- The wire is unchanged: same packets, same recipients, and the observer still computes its own colour.
- Tests went from 562 to 568: four field mappings, the empty-name encoding, and the new ratchet list.

## The NPC's side of the conversation

The script interpreter spoke to the client in twenty-four different packet types, each constructed
inline in `ProcessSpecial` — plus three more in the segment interpreter and the NPC object. They are
now `NpcPackets`, and the batch needed one new *view* rather than a one-to-one mapping for one of them.

- **Twenty-four types, one per thing a script can say.** Most panels carry nothing but themselves
  (`Sell`, `Storage`, `Consign`, `Awakening`, …) and are one-line methods. Four carry a figure
  (`Repair`, `SRepair` and `ReplaceWeddingRing` a rate, `Refine` a rate and whether a job is already
  on the table). One carries a stock list (`PearlGoods`). Two carry the dialogue itself
  (`NPCRequestInput`'s page name, `NPCResponse`'s lines). Two are commands rather than panels
  (`OpenBrowser`, `PlaySound`). Five are answers to something the client asked or is about to ask
  (`CraftItem`, `ParcelCollected`, `GuildNameRequest`, `GuildRequestWar`, `HeroCreateRequest`).
- **The bag-and-equipment redraw is a view, not an NPC packet.** The `UnequipItem` action moves items
  between the grids and then sends the whole of both; the script used to build the packet and copy the
  arrays into it. That is a drawing of state (ADR-0013), so it became `UserSlotsView` and
  `ViewPresenter.UserSlots`, which does the copying the script did. A test pins that the packet gets
  copies rather than the live grids.
- **The NPC's own portrait update went with them.** `NPCObject.GetUpdateInfo` built
  `S.NPCImageUpdate`; it is one call now. It is not dialogue, but it is the only packet that object
  names, and a presenter with one method of its own would have been a worse home.
- **`ParcelCollected` has two namers on purpose.** The script answering "there is nothing to collect"
  and the connection echoing the collect request (ADR-0008) build the same packet from the same two
  fields.

### Consequences

- 28 object-model sites converted, twenty-four types added to the ratchet's naming table — its largest
  single list.
- The object model is down to 43 `new S.*` constructions, from 167 counted the way ADR-0016 describes.
- The wire is unchanged: same packets, same fields, the same single recipient; the dialogue page is
  still the list the script collected.
- Tests went from 568 to 577: seven on the NPC presenter, one on the slot copies, the new ratchet list.
- What is left in the object model is no longer in families: the body's stat lines
  (`HealthChanged` and its siblings), the dialogue-free effect broadcasts (`ObjectPoisoned`, `Roll`,
  `DamageIndicator`, `MapEffect`), and the handful of one-off sites that the previous batch recorded
  as deliberately left (`MapChanged`, `Revived`, `RemoveMagic`, `ResizeInventory`).

## The body's numbers

Ten types, ten sites: the health and mana bars, the level-up effect, the experience a hero just earned,
the class stat tables and — the odd one out — the whole spawned hero.

- **Own copy and observer copy are different packets again.** `S.HealthChanged` is the body's own
  bar, with no object id; `S.ObjectHealth` is what an observer draws, with the object, its percentage
  and the resurrection countdown. `S.ObjectMana` is the observer's mana percent; the hero's bars are
  `S.HeroHealthChanged` and `S.ObjectMana` again, drawn in its owner's window. `StatPackets` names
  them; which client hears which is still decided by `Enqueue`, `Owner.Enqueue` and
  `Broadcast` where it always was.
- **`ObjectHealthPacket` stays a value.** ADR-0009 made it one so six call sites could choose their own
  recipient; the helper is one line over `StatPackets.ObjectHealth` now, and the pattern is intact.
- **The whole spawned hero is a view.** `S.HeroInformation` carries identity, both item grids, the
  spell list and the auto-potion settings; the hero used to assemble it and copy the grids into it.
  That is a drawing of state (ADR-0013), so it became `HeroInformationView` and
  `ViewPresenter.HeroInformation`, which copies the grids and the spell list into the packet. It is
  the same split the NPC batch made for the bag-and-equipment redraw.
- **The class stat tables travel by reference.** `Settings.ClassBaseStats` and `HeroBaseStats` are the
  settings' own tables and the client keeps the one it is handed; the presenter passes the reference
  through rather than copying, and a test says so.

### Consequences

- Ten object-model sites converted. Nine types joined the ratchet's naming table as `StatPackets`, the
  tenth as `ViewPresenter`.
- The object model is down to 33 `new S.*` constructions.
- The wire is unchanged: same packets, same fields, same recipients, and the hero's grids are still
  copies in the packet.
- Tests went from 577 to 584: five on the stat presenter, one on the hero view's copies, the new
  ratchet list.
- What is left is 33 sites, none of them a family in the ADR-0015 sense: combat-effect broadcasts
  (`ObjectPoisoned`, `Roll`, `DamageIndicator`, `MapEffect`, `ObjectEffect`), a few hero-panel
  refreshes, and the sites the earlier batches recorded as deliberately left (`MapChanged`,
  `Revived`, `RemoveMagic`, `ResizeInventory`).

## The last broadcasts, sorted by what they are

The seventeen sites that were left after the bodies' numbers belong together, but not in one family:
sorting them by what they are put them into six places, five of which already existed.

- **Poison is a body state.** `S.Poisoned` is the body's own copy, `S.ObjectPoisoned` the observers'
  copy carrying the object; they went to `StatePackets` with the buffs. Trap rock, which is a flag the
  player's own client draws around them, went the same way.
- **Hiding is presence.** `S.ObjectHidden` says whether an observer draws the body at all — the body is
  still there — so it joined `PresencePackets`.
- **The level effect is appearance.** `S.ObjectLevelEffects` is the aura or wings drawn around a body;
  it joined `AppearancePackets`.
- **A push, a ranged attack and sitting down are actions.** `S.Pushed` and `S.RangeAttack` are the
  player's own copies and carry no object id, exactly like `S.UserDash`; `S.ObjectSitDown` names the
  body. They went to `ActionPackets`.
- **The die roll is NPC dialogue.** `S.Roll` carries the page a script continues to; it joined
  `NpcPackets`.
- **The drawings got a presenter of their own.** `S.ObjectEffect`, `S.MapEffect`, `S.DamageIndicator`
  and `S.ObjectProjectile` are not about a body's state or its action: they are effects drawn in the
  world. Nothing owned them, so `EffectPackets` does. `ObjectEffectPacket` stays a value (ADR-0009) and
  is now one line over `EffectPackets.ObjectEffect`.
- **The finished harvest is a sibling view.** The pick swing was already an `ObjectHarvestView`; the end
  of it draws the body becoming a skeleton, which is a different packet with the same three fields. That
  is a second view type rather than a flag on the first, the same call ADR-0013 made for the storage
  size and the fishing line.

### Consequences

- 17 object-model sites converted; the naming table grew by twelve types across five presenters and the
  views list, with one new presenter.
- The object model is down to 16 `new S.*` constructions. What is left is no longer a family: eleven
  types, of which four are the sites the earlier batches recorded as deliberately not routed to
  `ClientPlayer` (`MapChanged`, `Revived`, `RemoveMagic`, `ResizeInventory`).
- The wire is unchanged: same packets, same fields, same recipients — including the effect packet that
  stays a value and the harvest view that carries the same three fields as its sibling.
- Tests went from 584 to 597: four on `EffectPackets`, and one field mapping each for the poison, trap
  rock, hiding, the two self-copies, sitting down, the level effect, the die roll and the harvest view.

## The end: the object model names no packet

The last sixteen sites fell into four kinds, and one of them was not a migration at all.

- **The durability figure.** `S.DuraChanged` (three sites) became `ItemEffectKind.DurabilityChanged` — an
  item figure like the repairs beside it, but only the current value. Unlike the repairs it goes to the
  player itself and never to a hero's owner: the client looks the figure up in the player's own grids, so
  a hero's change has nowhere to be drawn. That is what `HumanObject.PlayerSelf` is for, and it is
  deliberately *not* `ClientPlayer`: the latter is the client that draws the body, and for a hero that is
  its owner's — the right recipient for a repair (the client finds those in the hero's grids too) and the
  wrong one for a map change (it would move the owner's screen).
- **The player-only drawings.** `S.MapChanged` (two sites), `S.Revived` and `S.RemoveMagic` went through
  `ViewPresenter` with `PlayerSelf`, which is null for a hero. The two map-change sites use the view
  builder that moved down from `PlayerObject` (it only reads the map), so all four map-change sites in
  the tree send one record — the same reason `EmitEffects` moved in ADR-0016. ADR-0017 later moved the
  spell removal off this list: it names whose book it means now, so both bodies use the same path.
- **Two sends were already dead and were deleted.** `HeroObject.UseItem` enqueued `S.ResizeInventory`
  for a hero, and the guild-spell-removal script enqueued `S.RemoveMagic` on the hero. Both were dropped
  by the hero's (now gone) forwarding list. The removal could not be drawn because the packet did not
  say whose list it meant; ADR-0017 gave it that field and restored the send. The bag line stays gone:
  routing it to `ClientPlayer` would resize the wrong grid.
- **The use receipt stays a value.** `S.UseItem` is asked for from the object model because the hero's use
  has an internal caller — the auto-potion path — that no adapter can echo for (ADR-0002's internal-caller
  trap, again). `ItemEffectPresenter.ItemUsed` names it, and the connection still builds the player's own
  echo (ADR-0008). Two namers, two callers, one packet.
- **The one-offs** went where they belong: the reincarnation request and cancellation and the pet pickup
  to `ActionPackets`, the mount and worn-gear updates to `AppearancePackets`.

### The ratchet

`PacketConstructionTests`'s first check is no longer per file. It scans every file under
`Server/MirObjects` and fails on any `new S.*` at all — the check the earlier allow-list made for
`PlayerObject`, applied to the whole object model. The per-family lists remain, so a packet family still
has exactly one presenter, plus the connection's request echoes where ADR-0008 put them.

### Result

- **The object model builds no outgoing packet.** `new S.*` under `Server/MirObjects` is zero, from 167
  when this ADR's first batch started, and the ratchet keeps it there.
- The wire is unchanged throughout, except the two recorded fixes — a hero's spell toggle now arrives and
  a hero's item echo reaches its owner — and one byte in the guild gold view.
- Since then, ADR-0017 gave `S.RemoveMagic` the book flag this ADR asked for: the wire grew one byte
  there, and a hero's spell leaving a book now reaches its owner's window.
- Tests ended at 603.
- What this ADR set out to do — name the bytes outside the object model — is done. What it did not do:
  give the object model an intent layer (considered and rejected for this family in the first batch), or
  make the domain independent of the network. It still calls `Enqueue`/`Broadcast` to say who hears
  something, which is ADR-0010's rule and not this one's to change.
