using Server.MirDatabase;
using Server.MirObjects;
using Server.MirObjects.Items;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// The packet seam for item operations: the domain reports what happened and this is the only
    /// place that turns it into packets and hint text. Extracted from <c>MirConnection</c> so a test
    /// can hand it two players and assert who received what — which is the behaviour a two-sided
    /// flow can get wrong. See docs/adr/0002-item-operations-return-outcomes.md and
    /// docs/adr/0010-effect-recipient.md.
    /// </summary>
    public static class ItemEffectPresenter
    {
        /// <summary>
        /// Sends every effect in <paramref name="result"/> to its recipient, which defaults to
        /// <paramref name="actor"/> — the player who asked for the operation.
        /// </summary>
        public static void Apply(PlayerObject actor, OperationResult result)
        {
            if (actor == null || result == null) return;

            foreach (var effect in result.Effects)
            {
                var told = effect.Recipient ?? actor;

                switch (effect.Kind)
                {
                    case ItemEffectKind.Split:
                        told.Enqueue(new S.SplitItem { Item = effect.Item, Grid = effect.Grid });
                        break;
                    case ItemEffectKind.Repaired:
                        told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemRepaired), ChatType.Hint);
                        told.Enqueue(new S.ItemRepaired
                        {
                            UniqueID = effect.Item.UniqueID,
                            MaxDura = effect.Item.MaxDura,
                            CurrentDura = effect.Item.CurrentDura
                        });
                        break;
                    case ItemEffectKind.Upgraded:
                        told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemUpgraded), ChatType.Hint);
                        told.Enqueue(new S.ItemUpgraded { Item = effect.Item });
                        break;
                    case ItemEffectKind.SlotIncreased:
                        told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemSocketsIncreased), ChatType.Hint);
                        told.Enqueue(new S.ItemSlotSizeChanged
                        {
                            UniqueID = effect.Item.UniqueID,
                            SlotSize = effect.Item.Slots.Length
                        });
                        break;
                    case ItemEffectKind.TradeAccepted:
                        // The packet names the other side, which is why the effect carries a counterpart.
                        if (effect.Counterpart != null)
                            told.Enqueue(new S.TradeAccept { Name = effect.Counterpart.Info.Name });

                        break;
                    case ItemEffectKind.TradeConfirmed:
                        told.Enqueue(new S.TradeConfirm());
                        break;
                    case ItemEffectKind.TradeUnlocked:
                        told.Enqueue(new S.TradeCancel { Unlock = true });
                        break;
                    case ItemEffectKind.TradeWindowChanged:
                        told.Enqueue(new S.TradeItem { TradeItems = effect.Items });
                        break;
                    case ItemEffectKind.TradeRequested:
                        // The player being asked is told the name of the one asking.
                        if (effect.Counterpart != null)
                            told.Enqueue(new S.TradeRequest { Name = effect.Counterpart.Info.Name });

                        break;
                    case ItemEffectKind.Refreshed:
                        told.Enqueue(new S.RefreshItem { Item = effect.Item });
                        break;
                    case ItemEffectKind.Sealed:
                        told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemSealedFor, Functions.PrintTimeSpanFromSeconds(effect.Minutes * 60)), ChatType.Hint);
                        told.Enqueue(new S.ItemSealChanged
                        {
                            UniqueID = effect.Item.UniqueID,
                            ExpiryDate = effect.Item.SealedInfo.ExpiryDate
                        });
                        break;
                    case ItemEffectKind.Destroyed:
                        told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemHasBeenDestroyed), ChatType.Hint);
                        break;
                    case ItemEffectKind.Hint:
                        told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(effect.TextKey, effect.FormatArgs), ChatType.Hint);
                        break;
                }
            }
        }
    }
}
