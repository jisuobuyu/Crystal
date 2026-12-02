# The spell list says whose book it is

ADR-0015 left four drawings on `PlayerSelf` — the sites that mean the player's own screen — and wrote
down why each could not simply be sent to `ClientPlayer`. One of them was `S.RemoveMagic`: a removal
carried the place the spell held, and nothing else. The player's client could take that place to its
own list; a hero's owner could not. So the NPC script's `HeroRemoveSkill` action emptied the server's
hero book and told nobody, a hero that lost a temporary spell (taking off a ring that grants one) kept
it on the client until the hero was next drawn whole, and the GM panel's `reset_skills` had to ask the
player to relog.

## Why the place was not enough

One connection owns up to two books: the player's and the hero's, each a list the client mirrors in
the server's order. A place index means something only inside one of them, and `S.RemoveMagic` did not
say which. The packet that fills a book, `S.NewMagic`, has always carried a `bool Hero` for exactly
this reason; the one that empties it never grew the field, because for most of its life only the
player's book had a reason to shrink — the `RemoveSkill` NPC action, `@DELETESKILL`, and the
temporary-skill sweep that runs when equipment changes.

Adding the field was not the whole job. Each site had grown its own `RemoveAt` followed by a send, and
the hero's site had grown no send at all. A flag each caller has to remember to set is the same trap
ADR-0016 recorded for the hero's forwarding list: a second, silent copy of the recipient rule.

## The decision

1. **`S.RemoveMagic` gains a `bool Hero` after the place.** It mirrors `S.NewMagic`'s flag, so a spell
   enters and leaves a book the same way. No new packet: the drawing is one drawing — a place
   disappearing from a list — and what was missing was a noun, not a verb.
2. **`HumanObject.RemoveMagicAt(index)` is the one place a spell leaves a book.** It removes the entry
   and tells `ClientPlayer` — the player itself, or a hero's owner — with `Hero = this is HeroObject`.
   Every removal goes through it: the temporary-skill sweep, the NPC script's `RemoveSkill` and
   `HeroRemoveSkill`, and the `@DELETESKILL` command. No caller sets the flag.
3. **`HumanObject.ClearMagics()` empties a book and returns how many entries left.** It removes from
   the end, because the packet names places: ascending places would delete the wrong entries on the
   client and then run off its list. The GM panel's `reset_skills` calls it and no longer mentions a
   relog.
4. **The client picks the book, not the object.** `RemoveMagic` reads `p.Hero` and applies the removal
   to `Hero.Magics` or `User.Magics`, then refreshes that body's stats — the same branch `NewMagic`
   has always had.

## What was rejected

**An object id instead of the flag (`S.MagicLeveled`'s convention).** `MagicLeveled` names its body by
`ObjectID`, so the neighbour would have copied it. But a connection owns exactly two books, and the
packet that fills a book names it with a flag; reusing the id convention would make two neighbouring
handlers read differently for a distinction that is exactly one bit, and it depends on the hero's
object id being current on the client. The flag depends on nothing.

**A new `S.RemoveHeroMagic` packet.** Same drawing, same fields. The pair that adds and removes a spell
would stop being a pair, and every future site would have to choose between two removals.

**Sending the spell instead of the place.** It would survive a desynced list, but the place is what the
client already removes by, both books reach the client whole (`S.UserInformation`, `S.HeroInformation`)
in the server's order, and a full clear is a burst of places either way. Changing the field would touch
every site for a case the book's own order already rules out. If a desync ever shows up, this is the
line to revisit.

**Clearing by sending one full list.** The login drawing is a list; a removal is a place. Reusing
`S.HeroInformation` to say "one spell left" would copy both item grids to say it.

## What the wire does

`S.RemoveMagic` grows one trailing byte. A player's removals are otherwise the same bytes as before,
with `0` where the flag now is; a hero's removals are new traffic. The NPC script's `HeroRemoveSkill`
and the temporary-skill sweep now reach the owner's window, and the GM panel's clear arrives as one
removal per spell instead of nothing. The place index is unchanged, so the player's existing removals
still line up: both lists are built in the server's order and shrink in the same order.

## Consequences

- The object model still names no packet (ADR-0015's ratchet is unchanged); `ViewPresenter` remains the
  only namer of `S.RemoveMagic`, and it now forwards the view's new field.
- `PlayerSelf` loses its spell-list example: a removal names the book, so both bodies use the same path.
  `MapChanged` and `ResizeInventory` stay player-only, for the reasons ADR-0015 recorded.
- `GmCommands.ResetSkills` drops the "client list needs a relog" wording, and the GM panel's command
  table in `GMHelper/CRYSTAL.md` loses it too.
- Tests went from 604 to 608: the presenter mapping, the player's book, the hero's book, and the
  clear's descending places. The client-side branch is covered by the build only, as with every other
  client handler in this repo.
