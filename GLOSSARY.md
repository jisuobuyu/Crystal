# Crystal

Server and client for Legend of Mir 2: the server runs the world, the client renders it and drives one player.

## Localization

**Key list**:
The set of names a **locale file** has to supply a value for. In code it is the `ClientTextKeys` or `ServerTextKeys` enum; a name outside the list is not a string the program can ask for.
_Avoid_: string id, message id, translation key

**Locale file**:
A JSON file of values for one language, read from `Localization\<Language>.json` beside the executable. There is one per **key list** per side — the client and the server each have their own.
_Avoid_: translation file, resource file, language pack, language file

**Diagnostic**:
A disagreement between a **key list** and a **locale file** — a value missing, a value nothing asks for, or placeholders that do not line up across languages — reported without stopping the process. A missing value falls back to showing its own name.
_Avoid_: error, warning, exception

## Item operations

**Operation outcome**:
What an item operation did: whether it succeeded, which rule refused it when it did not, and which **item effects** followed. Returned by the operation rather than sent to the client.
_Avoid_: result code, status, response

**Item effect**:
A visible consequence of an item operation — an item was split, repaired, upgraded, given a socket, sealed or destroyed. Named in domain terms; the connection turns it into packets and hint text.
_Avoid_: packet, event, message

