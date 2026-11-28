# The dialogue line grammar lives in one parser

A dialogue line carries markup — `<text/@action>`, `{text/colour}`, `(text/url)`, `[ITEM:1|Name]`, `<$ITEM:1>`, `<<text/@action>>` — that used to be recognised by seven static regexes on `NPCDialog` plus a second colour regex and a second matching loop in `QuestDialogs`. The same construct therefore had several owners, the two spellings of an entity link were matched separately, and the big-button directive was stripped by regex before the inline grammar ever saw the line.

`Shared/Dialogue/DialogueLineParser` now owns it. `Parse` returns the complete segment list (plain gaps filled, overlaps dropped, big buttons separated), `Inline` returns what is drawn after big buttons are cut out, and `StripBigButtons` returns the remaining text. `NPCDialog` renders from segments and builds its buttons from the `BigButton` segments; both entity-link spellings become one `EntityLink` segment.

The parser stays in `Shared` and carries colours as names rather than `System.Drawing.Color`, which keeps it free of WinForms and testable from the existing `net8.0` test project. Resolving an entity link's display name stays in the client: `GetDisplayNameForLink` reads the item list and can fire a network request, so it is not grammar.

## Consequences

- `QuestDialogs` still renders links with its own loop and its own `{...}` variant; it now imports the shared link patterns instead of keeping copies, but it does not yet use the parser. Until it does, the "one grammar" claim is only true for `NPCDialog`.
- The server's `LinkFormatter` continues to rewrite `<$ITEM:n>` into `[ITEM:n|Name]` before sending. The client accepts both, so that rewrite is now redundant rather than load-bearing — removing it is a separate change.
