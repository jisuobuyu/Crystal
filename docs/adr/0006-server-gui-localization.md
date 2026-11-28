# The server GUI is translated at construction, keyed by its English literals

The server GUI had no localization at all. `Server.MirForms` contains 1,164 hardcoded English strings across 32 designer files — every menu, label, tab, grid header and dialog title — and not one call to `GetLocalization`. The server's *content* was already translated (`Setup.ini` `Language=Chinese` loads `Localization\Chinese.json`, 768 keys, and only one hardcoded English log line survives in `Server`), so the console could print Chinese notices into an entirely English window.

Two designs were available and one was rejected. Editing the designer files to Chinese would make the GUI Chinese-only, and any later trip through the WinForms designer would silently revert the text; there is no way to express two languages that way.

The GUI is instead translated at construction by `GuiText.Apply(this)`, driven by `Localization\Gui.<Language>.json`. That file is a flat `{"English literal": "translation"}` map, so the designer files stay canonical English and remain the single source of truth. Only controls that paint text are rewritten — labels, buttons, check boxes, radio buttons, group boxes, tab pages, list-view column headers and tool-strip items. Text boxes, grids and combo boxes are left alone because their text is data, and rewriting it would corrupt a value.

The lookup is generous by construction. A missing entry returns the English literal, a missing file returns an empty dictionary, and malformed JSON returns an empty dictionary: the GUI degrades to English rather than to key names or a start-up crash. `TextDictionary` (in `Shared`) is the pure part and is unit-tested; `GuiText` is the WinForms part.

Every form and the two map gizmos are hooked in their constructors, so all 35 construction sites are covered. Text boxes, combo boxes, grids and list items are deliberately left alone: their text is data, not a caption. That asymmetry is not cosmetic — a combo's items stay English, so its `.Text` has to stay English too, or selection and filtering silently stop matching. Where code used a caption as its own state (`switch (button.Text)`, `if (tab.Text == "Mining")`) the comparison now goes through `GuiText.T`, and the visualizer's tool switch compares the button's `Name` instead, because a name cannot be translated away.

## Consequences

- Strings that code composes at runtime go through `GuiText.T("template {0}", value)`. The template and its translation must keep the same `{n}` placeholders; a test asserts the translation never invents an index the English side lacks.
- A test walks every designer and code file under `Server.MirForms` and fails when a painted literal has no entry, naming the file and the string; another asserts every constructor calls `GuiText.Apply`, and a third asserts no `MessageBox.Show` still takes a raw literal. Adding a form therefore cannot leave it silently English.
- Combo-box items and grid cell values are data and stay English. If a combo ever needs translating, its items and every comparison against its `.Text` must move together.
- `Settings.Language` existed in `Setup.ini` but had no UI control, so switching language still means editing that file. Adding the control is a separate change.
