# The dialogue line grammar lives in one parser

A dialogue line carries markup — `<text/@action>`, `{text/colour}`, `(text/url)`, `[ITEM:1|Name]`, `<$ITEM:1>`, `<<text/@action>>` — that used to be recognised by seven static regexes on `NPCDialog` plus a second colour regex and a second matching loop in `QuestDialogs`. The same construct therefore had several owners, the two spellings of an entity link were matched separately, and the big-button directive was stripped by regex before the inline grammar ever saw the line.

`Shared/Dialogue/DialogueLineParser` now owns it. `Parse` returns the complete segment list (plain gaps filled, overlaps dropped, big buttons separated), `Inline` returns what is drawn after big buttons are cut out, and `StripBigButtons` returns the remaining text. `NPCDialog` renders from segments and builds its buttons from the `BigButton` segments; `QuestDialogs` renders links and coloured runs from the same segments. Both entity-link spellings become one `EntityLink` segment.

The parser stays in `Shared` and carries colours as names rather than `System.Drawing.Color`, which keeps it free of WinForms and testable from the existing `net8.0` test project. Resolving an entity link's display name stays in the client: `GetDisplayNameForLink` reads the item list and can fire a network request, so it is not grammar.

## Consequences

- `QuestDialogs` uses the same parser now. It draws the two kinds a quest line actually has — an `EntityLink` (resolved through `GetDisplayNameForLink`) and a coloured `Text` run — and writes every other kind back from the segment's source. That last part is the decision, not a shortcut: a quest line has no big buttons, and its parentheses are often prose — `(10/20)` matches the url grammar, and the quest window has no url handler. Re-emitting the source for `Action`, `Url` and `BigButton` keeps the line exactly as the author wrote it instead of dropping the brackets and colouring a progress figure.
- The parser gained `DialogueSegment.RawText` for that: the exact source span of every segment. `Inline` merges it along with the text. It is the only addition the second renderer needed; the grammar itself did not change.
- With `QuestDialogs` on the parser, the link patterns stopped being public. They were exported only so that dialog could match them itself, which is the second copy this ADR exists to remove.
- The server's `LinkFormatter` rewrite (`<$ITEM:n>` into `[ITEM:n|Name]`) is gone. The client accepted both spellings, `GetDisplayNameForLink` resolves either by index and prefers the item's `FriendlyName`, and the server already pushed the entity info the client needs. One encoding now travels: the one the author wrote. `EntityLinkScanner` replaced the formatter; it reports the resolvable links in a line and returns the line untouched.

## The owners the first migration did not count

Moving `QuestDialogs` closed the copy this ADR knew about, but "the grammar lives in one parser" was still not true. Four more owners were standing, and they were found by grepping for the shapes rather than by trusting the ADR's own inventory.

- **`NoticeDialog`** matched `{text/colour}` and `(text/url)` itself and placed the overlay labels with the old `size.Width - 11` heuristic — the same measurement that drifts on CJK as the quest window's old loop. It now takes segments from the parser and draws the two kinds a notice has a handler for. `Url` is one of them, unlike the quest window: a notice *does* open links, so `(10/20)` stays a yellow link exactly as it did before. `Action`, `BigButton` and `EntityLink` go back to the label as `RawText`, because a notice has no dialogue buttons and does not resolve links.
- **`MirScrollingLabel`** was a third renderer with the same two loops and no callers at all. It is deleted. An unused owner is still an owner: it is where the next window would have copied the grammar from.
- **`NPCScript`** collected a page's button targets with its own `<.*?/(\@.*?)>` regex. It now asks the parser for the line's `Action` segments — and, crucially, its `BigButton` ones too: the old regex matched the inner `<…/@…>` of a `<<…>>` directive, so a migration that only looked at `Action` would have silently stopped listing big buttons.
- **`EntityLinkScanner`** carried a regex for the `<$ITEM:n>` spelling. It parses now, and keeps only that spelling — the bracket form carries the name the author wrote, so resolving it was never this scanner's job. The behaviour is unchanged; the old comment said what it did, the code now says why.

One rule surfaced while moving the notice window and had been wrong in the quest window: whether a run of text came from colour markup cannot be decided by comparing its colour with the default. `{text/White}` is explicit markup and its braces must still disappear. The signal is the segment's source — `RawText` still carries the braces, `Text` does not — which is now `DialogueSegment.IsMarkup`, and both overlay renderers ask it the same way.

Two things stay outside. The chat item link, `<name/uniqueId>`, is not this grammar — its payload is an item id, it has no action marker, and the chat window renders it — so `RegexFunctions.ChatItemLinks` stays. And the boundary is now a test: `DialogueGrammarOwnershipTests` scans `Client`, `Server` and `Shared` for regex literals carrying the grammar's shapes (a slash plus `{`, `\(` or `/@`; or one of the entity type names) and fails if one appears outside `Shared/Dialogue`. It was checked by planting a colour regex in the client and watching it fail.

That is the last copy. The claim in this ADR's first paragraph is now a fact rather than an intention.

