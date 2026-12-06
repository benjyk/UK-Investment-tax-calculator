using InvestmentTaxCalculator.Model.TaxEvents;

namespace InvestmentTaxCalculator.Model.UkTaxModel;

public class MatchAdjustment
{
    /// <summary>
    /// Indicate how the quantity of the shares matched should be adjusted after corporate action(s).
    /// trade 1 + trade 2: N shares of the earlier trade should be matched with N * MatchAdjustmentFactor of the latter trade
    /// </summary>
    public decimal MatchAdjustmentFactor
    {
        get => UnitsAfter / UnitsBefore;
        set { UnitsAfter = value; UnitsBefore = 1; }
    }
    public decimal UnitsBefore { get; private set; } = 1;
    public decimal UnitsAfter { get; private set; } = 1;
    public void ApplySplit(int before, int after)
    {
        if (before <= 0 || after <= 0) throw new ArgumentException("Split quantities must be positive.");
        UnitsBefore *= before;
        UnitsAfter *= after;
    }
    public List<CorporateAction> CorporateActions { get; init; } = [];
}
