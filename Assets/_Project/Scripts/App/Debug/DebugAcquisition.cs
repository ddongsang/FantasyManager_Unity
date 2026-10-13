#if UNITY_EDITOR
using System;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using UnityEngine;

namespace FantasyManager.App
{
    /// <summary>
    /// Dev-only acquisition harness (acquisition spec §11), DebugBreed pattern.
    /// Attach to any Lobby-scene GameObject and use the context menu. Editor-only.
    /// Pity menus added in A2 (gacha service).
    /// </summary>
    public sealed class DebugAcquisition : MonoBehaviour
    {
        [ContextMenu("Grant Currencies")]
        private void GrantCurrencies()
        {
            if (!GameServices.IsReady || GameServices.Wallet == null)
            {
                Log.Warn("DebugAcquisition: GameServices/Wallet not ready.");
                return;
            }

            IPlayerWallet wallet = GameServices.Wallet;
            wallet.Add(CurrencyId.Gold, 10000);
            wallet.Add(CurrencyId.Gem, 1000);
            wallet.Add(CurrencyId.Ticket, 10);
            foreach (string key in wallet.EssenceKeys)
            {
                wallet.Add(CurrencyId.Essence(key), 30);
            }
            GameServices.Save.Save(); // the wallet never saves itself (spec §4.2)

            Log.Info($"DebugAcquisition: granted. Gold={wallet.Get(CurrencyId.Gold)} Gem={wallet.Get(CurrencyId.Gem)} " +
                     $"Ticket={wallet.Get(CurrencyId.Ticket)}.");
        }

        [ContextMenu("Zero Gem")]
        private void ZeroGem() => ZeroCurrencies(gemOnly: true);

        [ContextMenu("Zero All Currencies")]
        private void ZeroAllCurrencies() => ZeroCurrencies(gemOnly: false);

        // No Set API on the wallet by design — spend the whole balance instead, so the
        // normal Changed path updates the currency bars/buttons like any real spend.
        private static void ZeroCurrencies(bool gemOnly)
        {
            if (!GameServices.IsReady || GameServices.Wallet == null)
            {
                Log.Warn("DebugAcquisition: GameServices/Wallet not ready.");
                return;
            }

            IPlayerWallet wallet = GameServices.Wallet;
            SpendAll(wallet, CurrencyId.Gem);
            if (!gemOnly)
            {
                SpendAll(wallet, CurrencyId.Gold);
                SpendAll(wallet, CurrencyId.Ticket);
                foreach (string key in wallet.EssenceKeys)
                {
                    SpendAll(wallet, CurrencyId.Essence(key));
                }
            }
            GameServices.Save.Save();

            Log.Info($"DebugAcquisition: zeroed {(gemOnly ? "Gem" : "all currencies")}. Gold={wallet.Get(CurrencyId.Gold)} " +
                     $"Gem={wallet.Get(CurrencyId.Gem)} Ticket={wallet.Get(CurrencyId.Ticket)}.");
        }

        private static void SpendAll(IPlayerWallet wallet, CurrencyId id)
        {
            long balance = wallet.Get(id);
            if (balance > 0) wallet.TrySpend(id, balance);
        }

        [ContextMenu("Advance Clock +1h")]
        private void AdvanceOneHour() => AdvanceClock(TimeSpan.FromHours(1));

        [ContextMenu("Advance Clock +24h")]
        private void AdvanceOneDay() => AdvanceClock(TimeSpan.FromHours(24));

        private static void AdvanceClock(TimeSpan delta)
        {
            if (!GameServices.IsReady)
            {
                Log.Warn("DebugAcquisition: GameServices not ready.");
                return;
            }
            if (GameServices.Clock is not OffsetClock offsetClock)
            {
                Log.Warn("DebugAcquisition: registered clock is not an OffsetClock.");
                return;
            }

            offsetClock.Advance(delta);
            Log.Info($"DebugAcquisition: clock advanced by {delta}. Total offset={offsetClock.Offset}.");
        }

        [ContextMenu("Dump Gacha Pity")]
        private void DumpGachaPity()
        {
            if (!GameServices.IsReady || GameServices.Gacha == null)
            {
                Log.Warn("DebugAcquisition: GameServices/Gacha not ready.");
                return;
            }

            GachaStatus s = GameServices.Gacha.GetStatus();
            Log.Info($"DebugAcquisition: gacha pity={s.PityCount}/{s.PityThreshold} rateUp={s.RateUpCount}/{s.RateUpThreshold}.");
        }

        // Write path = GachaService.ResetPity (internal, InternalsVisibleTo App) — the
        // public IGachaService stays read/pull only.
        [ContextMenu("Reset Gacha Pity")]
        private void ResetGachaPity()
        {
            if (!GameServices.IsReady || GameServices.Gacha is not GachaService gacha)
            {
                Log.Warn("DebugAcquisition: GameServices not ready or Gacha is not a GachaService.");
                return;
            }

            gacha.ResetPity(); // 0/0 + Save
            Log.Info("DebugAcquisition: gacha pity reset to 0/0.");
        }
    }
}
#endif
