using InvestmentTaxCalculator.Enumerations;
using InvestmentTaxCalculator.Model;
using InvestmentTaxCalculator.Model.TaxEvents;

namespace InvestmentTaxCalculator.Parser;

public static class OptionHelper
{
    public static void CheckOptions(TaxEventLists taxEventLists)
    {
        // 0. Validate multiplier consistency across all trades for the same option
        var multiplierGroups = taxEventLists.OptionTrades
            .GroupBy(o => o.CanonicalAssetName)
            .Where(g => g.Select(o => o.Multiplier).Distinct().Count() > 1);

        if (multiplierGroups.Any())
        {
            string failedTickers = string.Join(", ", multiplierGroups.Select(g => g.Key));
            throw new InvalidOperationException($"Inconsistent multipliers found for the same option asset {failedTickers}");
        }

        List<OptionTrade> tradesToCheck = [.. taxEventLists.OptionTrades.Where(trade => trade is OptionTrade
        { TradeReason: TradeReason.OwnerExerciseOption or TradeReason.OptionAssigned, SettlementMethod: SettlementMethods.UNKNOWN  })];

        // Create candidates pools
        var availableTrades = new List<Trade>(taxEventLists.Trades);
        var availableCashSettlements = new List<CashSettlement>(taxEventLists.CashSettlements);

        List<(OptionTrade Option, Trade? Delivery, DescribedMoney? Cash)> settlements = [];
        foreach (var optionTrade in tradesToCheck)
        {
            var delivery = availableTrades.Find(trade => trade.IsSameAsset(optionTrade.Underlying) &&
                trade.TradeReason == optionTrade.TradeReason && trade.Date.Date == optionTrade.Date.Date &&
                Math.Abs(trade.Quantity) == Math.Abs(optionTrade.Quantity * optionTrade.Multiplier));
            if (delivery is not null)
            {
                availableTrades.Remove(delivery);
                settlements.Add((optionTrade, delivery, null));
                continue;
            }
            var cash = availableCashSettlements.Find(trade => trade.IsSameAsset(optionTrade.AssetName) &&
                trade.Date.Date == optionTrade.Date.Date && trade.TradeReason == optionTrade.TradeReason);
            if (cash is null)
                throw new InvalidOperationException($"No corresponding {optionTrade.TradeReason} trade found for option (Underlying: {optionTrade.Underlying}, " +
                    $"Quantity: {optionTrade.Quantity * optionTrade.Multiplier}, date: {optionTrade.Date.Date}, there is likely an omission of trade(s) in the input)");
            availableCashSettlements.Remove(cash);
            var amount = cash.TradeReason == TradeReason.OptionAssigned ? cash.Amount with { Amount = -cash.Amount.Amount } : cash.Amount;
            if (amount.Amount.Amount < 0) throw new InvalidOperationException($"Unexpected cash settlement sign for {optionTrade.AssetName}.");
            settlements.Add((optionTrade, null, amount));
        }
        // A later file can supply a missing leg. Apply the matches together once all legs are present.
        foreach (var (option, delivery, cash) in settlements)
        {
            if (delivery is not null) option.ExerciseOrExercisedTrade = delivery;
            if (cash is not null) option.GrossProceed = cash;
            foreach (var trade in taxEventLists.OptionTrades.Where(t => t.IsSameAsset(option.AssetName)))
                trade.SettlementMethod = delivery is not null ? SettlementMethods.DELIVERY : SettlementMethods.CASH;
        }
    }
}
