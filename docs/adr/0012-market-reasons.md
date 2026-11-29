# A market refusal is a named reason; the wire keeps its numbers

## What is there now

Thirty `S.MarketFail { Reason = N }` calls across `MarketBuy`, `MarketSellNow` and `MarketGetBack`, with `N` a bare literal from 0 to 10. The meaning lives on the client, in one switch: `GameScene.MarketFail` shows a message box per number.

| code | client shows | sent by the server when |
|---|---|---|
| 0 | you cannot use the trust merchant when dead | actor is dead |
| 1 | you are not using the trust merchant | not on the market NPC page |
| 2 | the item has been sold | the listing is already sold |
| 3 | the item expired | the listing expired **or** is no longer in the world |
| 4 | not enough gold | the price is above your gold **or** above your credit |
| 5 | not enough weight or space | the item cannot be gained |
| 6 | cannot buy your own items | the listing is in your own account |
| 7 | too far from the trust merchant | fell through: no NPC matched, or nothing matched |
| 8 | cannot hold gold for sale | collecting the sale would overflow gold |
| 9 | the item did not meet the minimum bid | bid too low **or** nothing to take now |
| 10 | the auction already ended | auction expired or sold or past its consignment window |

Three things fall out of that table.

**The codes are a vocabulary, not a protocol wart.** Each one names a situation, and the client has a sentence for it. Keeping them as literals is the only problem.

**Some codes cover two different rules.** 3 is "expired" or "gone"; 4 is "no gold" or "no credit"; 9 is "bid too low" or "nothing to take". The domain knows which, the client cannot say it. So the mapping is many-to-one: several reasons, one number.

**Success is worse than failure.** `S.MarketSuccess` carries a *localized sentence* that the domain composed (`GameLanguage.ServerTextMap.GetLocalization(...)`) — UI text built inside the object model, with numbers formatted into it. That is a stronger version of the same problem.

One path in `MarketSellNow` sends nothing at all: a listing that is not an auction returns bare, and the client is told nothing. Preserved as `SilentFail`.

## Options

**A — leave the numbers in the object model.** Zero work. The domain keeps a wire detail and a client contract that no test can name.

**B — the domain returns a named reason; the adapter maps it to the number.** One member per rule the server actually distinguishes, so a test can say *which* rule refused; the adapter owns the table above, because it is a wire contract and the client's switch is its other half.

**C — named constants in the domain, numbers passed through unchanged.** Better than A, but it leaves the numbers in the object model, which is the thing being removed everywhere else.

**Decision: B.** `ItemActionReason` gains the market members — `MarketDead`, `MarketNotAtMerchant`, `MarketItemSold`, `MarketItemExpired`, `MarketItemGone`, `MarketNotEnoughGold`, `MarketNotEnoughCredit`, `MarketNoRoom`, `MarketOwnListing`, `MarketOutOfRange`, `MarketGoldOverflow`, `MarketBidTooLow`, `MarketNothingToTake`, `MarketAuctionEnded` — and `ItemEffectPresenter` writes the number. Two reasons can share a number; the direction that must not be shared is the other one.

## Success, and who localizes

The success messages become effects, the way hints already are: `ItemEffect.MarketMessage(TextKey, args)` is applied as `S.MarketSuccess { Message = localized }`. The domain says *what happened and with what numbers*; the presenter composes the sentence. This follows ADR-0001 in the direction it has always pointed — the object model does not hold UI text — and it follows `ItemEffect.Hint`, which has been doing exactly this since ADR-0002.

`S.LoseGold` in the two buy paths becomes `GoldSpent`, which exists.

## Consequences

- `PlayerObject` stops naming `S.MarketFail`, `S.MarketSuccess` and `S.LoseGold` in this region; `S.MarketPage`, `S.NPCMarket` and `S.MarketPage`'s listing DTO stay, because they are query responses rather than outcomes — the same line drawn for `S.ReceiveMail`.
- The wire is unchanged: the same thirteen numbers reach the client for the same situations. What changes is that a test can now assert `MarketBidTooLow` instead of reading a 9.
- Silent refusals stay silent (`SilentFail`), including the not-an-auction path in `MarketSellNow`.
- `MarketSearch` and `MarketPage` are untouched: they fill and page a list, which is a query, not an operation.
## What implementing it found: one request, several answers

`MarketGetBack` could answer the same request more than once. In single mode it emitted the specific code — 5 for no room, 8 for a gold overflow — and then fell out of the loop into a generic 7, so the client showed two message boxes for one click. In "all" mode every failing listing emitted its own code, so collecting ten listings into a full bag showed the same box ten times.

An outcome answers once, so the conversion reports the first refusal and drops the rest. That is the one behaviour change in this cut: fewer identical message boxes for one request, and the same state changes as before. The collection tests pin a single reply.
## The same shape elsewhere: awakening

The awakening NPC answers with its own numeric codes on `S.Awakening` — -1 cannot awaken, -2 max level, -3 no gold, -4 no materials, 0 broke, 1 improved — and 0 additionally carries the item id to clear. It is the same contract with a different vocabulary, so it gets the same treatment and its own table: `ItemEffectPresenter.AwakeningCode` for the refusals, and two effects for the outcomes (`AwakeningBroke(item)` carries the id, `Awakened()` carries nothing). The generalisation is that **each numeric wire contract gets one small table in the presenter and named reasons in the domain**, not that all of them share one enum.