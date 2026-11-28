# Item operations return an outcome; the connection builds packets

`MergeItem`, `SplitItem` and `CombineItem` used to build `S.*` packets inline — 60 `Enqueue` calls and 15 `ReceiveChat` calls across the three — so a caller who only wanted "merge these two items" had to stand where the socket was, and a test had to fabricate an uninitialized `PlayerObject` and override `Enqueue` to observe anything. They now return `OperationResult`: a success flag, an `ItemActionReason` naming the rule that refused the request, and a list of `ItemEffect` describing what visibly happened. `MirConnection` is the only place that turns that into packets, in `ApplyItemEffects`.

The failure reasons are deliberately server-side. The wire protocol still carries only a success flag, so this change is invisible to the client and can be verified by the existing behaviour. A reason exists so a test can assert *which* rule rejected an action — not so the client can display it.

Two shapes were rejected. Returning a payload of affected `Item` references seemed natural until the evidence showed `MergeItem` needs only the request fields echoed back; carrying unused payload would have been design for an imagined future. And per-operation result types would have multiplied into 85 types across the item domain where one result plus one reason enum keeps the returned vocabulary small.

## Consequences

- `ItemEffectKind.Destroyed` exists because `S.CombineItem` has a `Destroy` flag that carries no other trace; without an explicit effect the adapter would have had to infer it from a hint's text.
- Chats and stat refreshes now happen inside the domain call, so they reach the client before the echo packet rather than after. Contents are unchanged; only the relative order of unrelated UI packets moved.
