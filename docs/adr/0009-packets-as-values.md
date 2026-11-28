# A packet the object produces is a value, not a statement buried in a callee

Candidate 02 — "move the packet seam out of the object model" — is 651 `new S.*` expressions away from being done, and the full version (objects emit intents, a presenter turns them into packets) needs a test seam the codebase does not have. So this is a pilot on two packets, to find out whether "the object hands you a packet" is enough of an improvement to be worth continuing.

`S.ObjectHealth` and `S.ObjectEffect` were assembled by hand at seventy-two call sites. Both are now produced by `MapObject.ObjectHealthPacket(expire)` and `MapObject.ObjectEffectPacket(effect, effectType, time, delayTime)`. The frames did not change: `Broadcast`, `CurrentMap.Broadcast`, `Enqueue` and `target.Enqueue` all still decide who receives what, in the same places. Only the construction moved.

The same was then done for the movement and spell packets: `ObjectWalkPacket()`, `ObjectRunPacket()`, `ObjectStruckPacket(attackerId)` and `ObjectMagicPacket(spell, target, cast, level)` replaced 125 more constructions. The whole object model went from 715 `new S.*` to 590.

The point is not fewer lines — it is that the packet became a value with a testable shape. `ObjectHealthPacket` reads the object's own `PercentHealth`; `ObjectEffectPacket` defaults the three optional fields to zero. Both are asserted directly on a bare map object, without a world, a connection or a map. Before this, the only way to check what the client would receive was to read the call site.

`ShowEffect(effect, ...)` exists for the common frame — broadcast about yourself — but it is a convenience, not the seam. The seam is the factory.

## Consequences

- The two factory bodies are the only places left that construct these packets. Everything else asks for the value. A change to either packet's fields is now a two-line change.
- Nine of the conversions needed the anchor and the sender to stay separate: a monster broadcasting an effect that belongs to its target, or a player sending a monster's health bar to a party member. Those read `Broadcast(target.ObjectEffectPacket(...))` rather than `target.ShowEffect(...)`, because `Broadcast` picks recipients by the *sender's* location and moving the anchor would have changed who sees it.
- This is not the intent layer. 651 packet constructions remain, and objects still choose which packets to send. What this pilot establishes is that a factory is cheap, testable, and does not disturb the frames — so continuing means repeating this per packet, not redesigning the object model.
- The first version of this change was caught by its own test: the scripted replacement rewrote `ObjectHealthPacket`'s body into a call to itself, and the test overflowed the stack instead of quietly passing. Worth recording, because it is the reason the pattern gets a test before it gets a call-site sweep.
