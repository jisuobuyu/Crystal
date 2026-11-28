# Localization values live only in locale files

The client's English strings existed three times: the `ClientTextKeys` enum, a 1,092-entry dictionary literal in `Shared/Language.cs`, and `Localization/English.json` — with all 1,092 values byte-identical between the last two. We deleted the C# dictionary and the code path that wrote locale files, leaving the enum as the key list and the locale files as the only values. Loading is now a pure read in `Shared/Localization/StringCatalog.cs` that reports missing values, unused values and placeholder drift rather than silently repairing them.

Keeping a compiled-in English default was the tempting alternative, and it is exactly what let drift go unnoticed: the same 1,092 strings lived in three stores, one key ended up with no value anywhere, and eight Chinese labels carried a `{0}` their call sites never fill. A default is also what forces a loader to write: the old code regenerated the file it had just read whenever the counts disagreed. Reporting instead of defaulting makes both classes of defect visible and keeps the loader read-only.

## Considered Options

- **Keep the C# dictionary as the English default, locale files as overrides.** Rejected: it is the third copy, and the two real defects it hides are precisely the ones a translator needs to see.
- **Inject a `StringCatalog` instance into all 2,225 call sites.** Rejected: the lookup interface is already shared and deep; changing the call sites spreads a change without deepening anything. The static facade plus a pure loader gets the testability that motivated the idea.
