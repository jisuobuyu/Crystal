# The dialogue line grammar lives in one parser

A dialogue line carries markup — `<text/@action>`, `{text/colour}`, `(text/url)`, `[ITEM:1|Name]`, `<$ITEM:1>`, `<<text/@action>>` — that used to be recognised by seven static regexes on `NPCDialog` plus a second colour regex and a second matching loop in `QuestDialogs`. The same construct therefore had several owners, the two spellings of an entity link were matched separately, and the big-button directive was stripped by regex before the inline grammar ever saw the line.

`Shared/Dialogue/DialogueLineParser` now owns it. `Parse` returns the complete segment list (plain gaps filled, overlaps dropped, big buttons separated), `Inline` returns what is drawn after big buttons are cut out, and `StripBigButtons` returns the remaining text. `NPCDialog` renders from segments and builds its buttons from the `BigButton` segments; `QuestDialogs` renders links and coloured runs from the same segments. Both entity-link spellings become one `EntityLink` segment.

The parser stays in `Shared` and carries colours as names rather than `System.Drawing.Color`, which keeps it free of WinForms and testable from the existing `net8.0` test project. Resolving an entity link's display name stays in the client: `GetDisplayNameForLink` reads the item list and can fire a network request, so it is not grammar.

## Consequences

- `QuestDialogs` uses the same parser now. It draws the two kinds a quest line actually has — an `EntityLink` (resolved through `GetDisplayNameForLink`) and a coloured `Text` run — and writes every other kind back from the segment's source. That last part is the decision, not a shortcut: a quest line has no big buttons, and its parentheses are often prose — `(10/20)` matches the url grammar, and the quest window has no url handler. Re-emitting the source for `Action`, `Url` and `BigButton` keeps the line exactly as the author wrote it instead of dropping the brackets and colouring a progress figure.
- The parser gained `DialogueSegment.RawText` for that: the exact source span of every segment. `Inline` merges it along with the text. It is the only addition the second renderer needed; the grammar itself did not change.
- With `QuestDialogs` on the parser, the link patterns stopped being public. They were exported only so that dialog could match them itself, which is the second copy this ADR exists to remove.
- The server's `LinkFormatter` rewrite (`<$ITEM:n>` into `[ITEM:n|Name]`) is gone. The client accepted both spellings, `GetDisplayNameForLink` resolves either by index and prefers the item's `FriendlyName`, and the server already pushed the entity info the client needs. One encoding now travels: the one the author wrote. `EntityLinkScanner` replaced the formatter; it reports the links in a line and returns the line untouched.

