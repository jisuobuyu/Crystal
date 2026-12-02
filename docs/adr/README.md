# Architecture decisions

One decision per file, numbered in the order they happened. Each records the problem, the decision,
the alternatives that were rejected and the consequences; the code and the tests are the other half of
each record. Start with the row that touches the area you are about to work in.

Two conventions matter when reading them:

- **An ADR is amended in place when a fact it recorded changes.** The amendment says what changed
  rather than rewriting the story, so the record still shows what was true when the decision was made.
  ADR-0002 (the request echoes), ADR-0003 (the last two clamps), ADR-0008 (the trade window
  staleness), ADR-0013 (the projections), ADR-0014 (the `HumanAssassin` flag) and ADR-0015 (the sites
  it left alone) have all been amended this way.
- **A recorded limitation is not a settled debt.** Several ADRs end with what they left out; the
  open ends section below tracks the ones that are still true.

| # | Decision | State |
| --- | --- | --- |
| [0001](0001-localization-single-source.md) | Localization values live only in the locale files; the loader reports drift instead of defaulting. | Done. |
| [0002](0002-item-operations-return-outcomes.md) | Item operations return an outcome; the connection builds the request echoes. | Done; every echo the migration moved has a test (`ConnectionEchoTests`). |
| [0003](0003-damage-arithmetic-as-a-pure-module.md) | Damage arithmetic is a pure module, and its float precision is deliberate. | Done; weight accumulation is the one non-damage clamp left on the object. |
| [0004](0004-dialogue-grammar-in-one-parser.md) | The dialogue line grammar lives in one shared parser. | Done. |
| [0005](0005-map-object-context.md) | A map object takes the slice of the world it needs (`IWorldContext`). | Done; the interface widened as lookups moved. |
| [0006](0006-server-gui-localization.md) | The server GUI is translated at construction, keyed by its English literals. | Done. |
| [0007](0007-attack-packet-shape.md) | The attack packet's shape lives on the object, not in 143 subclasses. | Done; the animation indices are the enum `ActionPackets` writes. |
| [0008](0008-item-moves-return-outcomes.md) | A move between grids returns an outcome, and the request is the echo. | Done; the four moves and `MoveItem` are tested at the dispatch. |
| [0009](0009-packets-as-values.md) | A packet the object produces is a value, not a statement buried in a callee. | Pilot; the naming half was superseded by ADR-0015, the value helpers remain. |
| [0010](0010-effect-recipient.md) | An effect may name who it is for, and the adapter still owns the packet. | Done. |
| [0011](0011-effects-without-a-caller.md) | Effects from a lifecycle path are applied straight away, not parked. | Done. |
| [0012](0012-market-reasons.md) | A market refusal is a named reason; the wire keeps its numbers. | Done. |
| [0013](0013-views-are-pushed.md) | A view is pushed, not returned; the presenter names the window packet. | Done; projections are tested, two boundaries remain (below). |
| [0014](0014-getinfo-stays-a-value.md) | `GetInfo()` stays a value: objects publish records and one factory writes the packet. | Done; the one oddity was investigated and cannot be observed. |
| [0015](0015-announcements-are-named-by-the-network-layer.md) | Announcements are named by the network layer; the object model names no packet. | Done, and the ratchet keeps it at zero. |
| [0016](0016-a-bag-has-one-client.md) | A bag has one client, and the network layer names the echoes it hears. | Done. |
| [0017](0017-the-spell-list-says-whose-book.md) | The spell list says whose book it is, so a hero's removals reach its owner. | Done. |

## Open ends

These are the recorded limitations that are still true. Everything else an ADR lists as left out has
since been closed, and the ADR says so where it happened.

- **ADR-0013 — projection under concurrent change, and the client-side drawing.** The projection tests
  drive one change at a time, and the repo has no harness that draws a view on a client. Both are
  capacity limits rather than undone work.
- **ADR-0003 — weight accumulation.** `HumanObject` still sums `CurrentHandWeight` and
  `CurrentWearWeight` with an `int` clamp that cannot catch an overflow. It is not damage arithmetic,
  and the item data needed to reach the overflow does not exist, so it stays noted rather than moved.
- **ADR-0015 — the hero's inventory resize.** `HeroObject.UseItem` used to enqueue an
  `S.ResizeInventory` that would have resized the player's bag, so the line was deleted rather than
  routed to the owner. The hero's bag still grows on the server (`Info.ResizeInventory()` runs); the
  client simply is not told, because the packet names the player's grid.
