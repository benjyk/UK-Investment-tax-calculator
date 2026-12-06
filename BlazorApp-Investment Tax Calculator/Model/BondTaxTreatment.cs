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
        BondTaxTreatment first = trades.First().BondTaxTreatment;
        return trades.All(t => t.BondTaxTreatment == first) ? first : BondTaxTreatment.Unreviewed;
    }
}
