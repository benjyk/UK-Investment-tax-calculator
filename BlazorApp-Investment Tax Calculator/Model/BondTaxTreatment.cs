using InvestmentTaxCalculator.Enumerations;
using InvestmentTaxCalculator.Model.TaxEvents;

namespace InvestmentTaxCalculator.Model;

public enum BondTaxTreatment { Unreviewed, ListedCapitalGain, Exempt, Income, ReportSeparately }

public static class BondTax
{
    public static string SecurityReference(Trade trade) => string.IsNullOrWhiteSpace(trade.Isin) ? trade.AssetName : trade.Isin;

    public static IEnumerable<IGrouping<string, Trade>> GroupBySecurity(IEnumerable<Trade> trades) =>
        trades.Where(trade => trade.AssetType == AssetCategoryType.BOND).GroupBy(SecurityReference);

    public static BondTaxTreatment Treatment(IEnumerable<Trade> trades)
    {
        var choices = trades.Select(t => t.BondTaxTreatment).Where(t => t != BondTaxTreatment.Unreviewed).Distinct().Take(2).ToList();
        return choices.Count == 1 ? choices[0] : BondTaxTreatment.Unreviewed;
    }
}
