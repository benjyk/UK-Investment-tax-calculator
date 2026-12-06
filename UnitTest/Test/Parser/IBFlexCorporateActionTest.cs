using InvestmentTaxCalculator.Enumerations;
using InvestmentTaxCalculator.Model;
using InvestmentTaxCalculator.Model.TaxEvents;
using InvestmentTaxCalculator.Parser;
using InvestmentTaxCalculator.Parser.InteractiveBrokersXml;
using InvestmentTaxCalculator.Services;

using System.Globalization;
using System.Xml.Linq;

using UnitTest.Helper;

namespace UnitTest.Test.Parser;

public class IBFlexCorporateActionTest
{
    [Fact]
    public void ForwardIssueSplit_HandlesPairedRowsAndMissingActionIds()
    {
        var xml = XElement.Parse("""
            <CorporateActions>
              <CorporateAction type="FI" symbol="ABC.OLD" actionID="1" dateTime="01-Jan-25" description="ABC SPLIT 2 FOR 1" />
              <CorporateAction type="FI" symbol="ABC" actionID="1" dateTime="01-Jan-25" description="ABC SPLIT 2 FOR 1" />
              <CorporateAction type="FI" symbol="ABC" actionID="1" dateTime="01-Jan-25" description="ABC SPLIT 2 FOR 1" />
              <CorporateAction type="FS" symbol="ABC" dateTime="01-Feb-25" description="ABC SPLIT 3 FOR 1" />
              <CorporateAction type="RS" symbol="XYZ" dateTime="02-Feb-25" description="XYZ SPLIT 1 FOR 2" />
            </CorporateActions>
            """);
        var splits = IBXmlStockSplitParser.ParseXml(xml);
        splits.Select(s => (s.AssetName, s.SplitTo, s.SplitFrom)).ShouldBe([("ABC", 2, 1), ("ABC", 3, 1), ("XYZ", 1, 2)]);
    }

    [Theory]
    [InlineData("", "Example 01JUN25 10.0 C", PUTCALL.CALL)]
    [InlineData("P", "Example warrant", PUTCALL.PUT)]
    public void WarrantExpiry_UsesReportedContractTerms(string putCall, string description, PUTCALL expected)
    {
        var xml = XElement.Parse($"""
            <Trades><Order levelOfDetail="ORDER" assetCategory="WAR" symbol="EX.W" putCall="{putCall}" description="{description}"
                underlyingSymbol="EX" strike="10" multiplier="2" expiry="01-Jun-25" dateTime="01-Jun-25" currency="GBP"
                buySell="SELL" quantity="-3" proceeds="0" fxRateToBase="1" taxes="0" ibCommission="0" notes="Ep" /></Trades>
            """);
        var trade = IBXmlOptionTradeParser.ParseXml(xml).Single();
        trade.PUTCALL.ShouldBe(expected);
        trade.TradeReason.ShouldBe(TradeReason.Expired);
        trade.Multiplier.ShouldBe(2m);
        trade.Underlying.ShouldBe("EX");
        xml.Element("Order")!.SetAttributeValue("putCall", "");
        xml.Element("Order")!.SetAttributeValue("description", "Example warrant");
        Should.Throw<ParseException>(() => IBXmlOptionTradeParser.ParseXml(xml));
    }

    [Fact]
    public void IssueForwardSplit_LinksBothSecuritiesAndAppliesOnlyOnceAcrossAccounts()
    {
        const string xml = """
            <FlexStatement>
              <CorporateAction type="FI" symbol="ABC.OLD" description="ABC(US0000000003) SPLIT 10 FOR 1 (ABC.OLD, SAMPLE INC, US0000000003)" dateTime="02-Oct-24" quantity="-8" actionID="1" />
              <CorporateAction type="FI" symbol="XYZ" description="ABC(US0000000003) SPLIT 10 FOR 1 (XYZ, SAMPLE INC, US0000000004)" dateTime="02-Oct-24" quantity="80" actionID="1" />
              <CorporateAction type="FI" symbol="XYZ" description="ABC(US0000000003) SPLIT 10 FOR 1 (XYZ, SAMPLE INC, US0000000004)" dateTime="02-Oct-24" quantity="10" actionID="2" />
            </FlexStatement>
            """;
        var events = new IBParseController(new()).ParseFile(xml);
        events.CorporateActions.Count.ShouldBe(1);
        events.BrokerShareLinks.Single().ShouldBe(new ShareIdentityLink("US0000000003", "US0000000004"));
        Trade buy = new()
        {
            AssetName = "ABC", Isin = "US0000000003", Date = new(2024, 7, 1), AcquisitionDisposal = TradeType.ACQUISITION,
            Quantity = 8, GrossProceed = new(80, "GBP", 1)
        };
        Trade sell = buy with { AssetName = "XYZ", Isin = "US0000000004", Date = new(2025, 1, 15),
            AcquisitionDisposal = TradeType.DISPOSAL, Quantity = 80, GrossProceed = new(104, "GBP", 1) };
        events.Trades.AddRange([buy, sell]);
        var registry = new ShareIdentityRegistry();
        registry.ImportManualLinks(events.BrokerShareLinks);
        registry.RegisterEvents(events.AllEvents);
        var disposal = TradeCalculationHelper.CalculateTrades(events.AllEvents, out var pools).Single(t => t.AcquisitionDisposal == TradeType.DISPOSAL);
        disposal.Gain.Amount.ShouldBe(24m);
        pools.GetExistingOrInitialise(sell.CanonicalAssetName).Quantity.ShouldBe(0m);
    }

    [Fact]
    public void Split_WithIdentifiersOnPairedRows_DoesNotDependOnDescriptionIncludingBothIsins()
    {
        var events = new IBParseController(new()).ParseFile("""
            <FlexStatement>
              <CorporateAction type="FI" symbol="ABC.OLD" isin="US0000000003" description="ABC SPLIT 10 FOR 1" dateTime="02-Oct-24" actionID="1" />
              <CorporateAction type="FI" symbol="XYZ" isin="US0000000004" description="XYZ SPLIT 10 FOR 1" dateTime="02-Oct-24" actionID="1" />
            </FlexStatement>
            """);
        events.BrokerShareLinks.Single().ShouldBe(new ShareIdentityLink("US0000000003", "US0000000004"));
    }

    [Fact]
    public void IssueChange_LinksOldAndNewIsinsAcrossFiles_MergerNeedsManualConsideration()
    {
        var parser = new IBParseController(new());
        var actions = parser.ParseFile("""
            <FlexStatement>
              <CorporateAction type="IC" assetCategory="STK" quantity="-10" description="OLD(GB0000000001) CUSIP/ISIN CHANGE TO (US0000000002)" />
              <CorporateAction type="IC" assetCategory="STK" quantity="10" isin="US0000000002" description="OLD(GB0000000001) CUSIP/ISIN CHANGE TO (US0000000002)" />
              <CorporateAction type="TC" assetCategory="STK" quantity="20" description="Merger into THIRD" />
            </FlexStatement>
            """);
        actions.BrokerShareLinks.Single().ShouldBe(new ShareIdentityLink("GB0000000001", "US0000000002"));
        actions.ImportWarnings.Single().ShouldContain("Merger into THIRD");
        actions.Trades.ShouldBeEmpty();
        var registry = new ShareIdentityRegistry();
        registry.ImportManualLinks(actions.BrokerShareLinks);
        Trade buy = new()
        {
            AssetName = "OLD", Isin = "GB0000000001", Date = new(2024, 6, 1), AcquisitionDisposal = TradeType.ACQUISITION,
            Quantity = 10, GrossProceed = new(75, "GBP", 1)
        };
        Trade sell = buy with { AssetName = "NEW", Isin = "US0000000002", Date = new(2025, 6, 1), AcquisitionDisposal = TradeType.DISPOSAL, GrossProceed = new(100, "GBP", 1) };
        registry.RegisterEvents([buy, sell]);
        var disposal = TradeCalculationHelper.CalculateTrades([buy, sell], out _).Single(t => t.AcquisitionDisposal == TradeType.DISPOSAL);
        disposal.Gain.Amount.ShouldBe(25m);
        buy.AssetName.ShouldBe("OLD");
    }

    [Theory]
    [InlineData("BOND", "-10", "US0000000002", "0")]
    [InlineData("STK", "-5", "US0000000002", "0")]
    [InlineData("STK", "-10", "US0000000003", "0")]
    [InlineData("STK", "-10", "US0000000002", "5")]
    public void IssueChange_RequiresEvidenceOfAnEvenShareExchange(string category, string removed, string isin, string cash)
    {
        string xml = $"""
            <FlexStatement>
              <CorporateAction type="IC" assetCategory="{category}" quantity="{removed}" description="OLD(GB0000000001) CUSIP/ISIN CHANGE TO (US0000000002)" />
              <CorporateAction type="IC" assetCategory="{category}" quantity="10" isin="{isin}" proceeds="{cash}" description="OLD(GB0000000001) CUSIP/ISIN CHANGE TO (US0000000002)" />
            </FlexStatement>
            """;
        var events = new IBParseController(new()).ParseFile(xml);
        events.BrokerShareLinks.ShouldBeEmpty();
        events.ImportWarnings.Single().ShouldContain("Reconcile");
    }

    [Fact]
    public void BillMaturity_PreservesDistinctAccountsAndRejectsAmbiguousRows()
    {
        var xml = XElement.Parse("""
            <FlexStatements>
              <FlexStatement accountId="A"><CorporateAction type="TM" assetCategory="BILL" symbol="BILL" isin="US0000000001"
                description="Bill maturity" dateTime="01-Jun-25" quantity="-1000" proceeds="1000" currency="GBP" fxRateToBase="1" /></FlexStatement>
              <FlexStatement accountId="B"><CorporateAction type="TM" assetCategory="BILL" symbol="BILL" isin="US0000000001"
                description="Bill maturity" dateTime="01-Jun-25" quantity="-1000" proceeds="1000" currency="GBP" fxRateToBase="1" /></FlexStatement>
            </FlexStatements>
            """);
        IBXmlBondRedemptionParser.ParseXml(xml).Count().ShouldBe(2);
        var last = xml.Descendants("CorporateAction").Last();
        last.Parent!.SetAttributeValue("accountId", "A");
        Should.Throw<ParseException>(() => IBXmlBondRedemptionParser.ParseXml(xml).ToList()).Message.ShouldContain("Transaction ID");
        last.SetAttributeValue("isin", "");
        Should.Throw<ParseException>(() => IBXmlBondRedemptionParser.ParseXml(xml).ToList()).Message.ShouldContain("Include ISIN");
    }

    [Fact]
    public void BondMoneyAndFxRatesUseTheFlexDecimalSeparator()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var xml = XElement.Parse("""
                <Trades><Order levelOfDetail="ORDER" assetCategory="BILL" symbol="BILL" description="Test bill" isin="US0000000001"
                  dateTime="01-Jan-25" buySell="BUY" quantity="10.5" proceeds="-99.50" currency="USD" fxRateToBase="0.75" taxes="0" ibCommission="0" /></Trades>
                """);
            var buy = IBXmlStockTradeParser.ParseBondXml(xml).Single();
            buy.Quantity.ShouldBe(10.5m);
            buy.GrossProceed.Amount.Amount.ShouldBe(99.50m);
            buy.GrossProceed.FxRate.ShouldBe(0.75m);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void BondMaturity_UsesPrincipalAndCommissionOnce_RequiresPerSecurityTreatment()
    {
        const string xml = """
            <FlexStatement>
              <Order levelOfDetail="ORDER" assetCategory="BOND" symbol="TEST" description="Test bond" isin="GB0000000001"
                dateTime="01-Jan-24" currency="GBP" buySell="BUY" quantity="1000" proceeds="-950" fxRateToBase="1"
                taxes="0" ibCommission="-1" ibCommissionCurrency="GBP" accruedInt="-12" />
              <CorporateAction type="BM" assetCategory="BOND" symbol="TEST" isin="GB0000000001" description="Full redemption"
                transactionID="123" dateTime="01-Jun-25" quantity="-1000" proceeds="1000" currency="GBP" fxRateToBase="1" />
              <CorporateAction type="BM" assetCategory="BOND" symbol="TEST" isin="GB0000000001" description="Full redemption"
                transactionID="123" dateTime="01-Jun-25" quantity="-1000" proceeds="1000" currency="GBP" fxRateToBase="1" />
            </FlexStatement>
            """;
        var events = new IBParseController(new()).ParseFile(xml);
        events.Trades.Count.ShouldBe(2);
        events.Trades[0].NetProceed.Amount.ShouldBe(951m);
        Should.Throw<InvalidOperationException>(() => TradeCalculationHelper.CalculateTrades(events.AllEvents, out _));
        // A later import for the same ISIN inherits its one existing choice.
        events.Trades[0].BondTaxTreatment = BondTaxTreatment.ListedCapitalGain;
        var sale = TradeCalculationHelper.CalculateTrades(events.AllEvents, out _).Single(t => t.AcquisitionDisposal == TradeType.DISPOSAL);
        sale.Gain.Amount.ShouldBe(49m);
        sale.AssetCategoryType.GetHmrcAssetCategoryType().ShouldBe(AssetGroupType.LISTEDSHARES);
        events.Trades[1].BondTaxTreatment = BondTaxTreatment.Exempt;
        Should.Throw<InvalidOperationException>(() => TradeCalculationHelper.CalculateTrades(events.AllEvents, out _));
        foreach (var treatment in new[] { BondTaxTreatment.Exempt, BondTaxTreatment.Income, BondTaxTreatment.ReportSeparately })
        {
            foreach (var trade in events.Trades) trade.BondTaxTreatment = treatment;
            TradeCalculationHelper.CalculateTrades(events.AllEvents, out _).ShouldBeEmpty();
        }
        new IBParseController(new() { LoadBonds = false }).ParseFile(xml).Trades.ShouldBeEmpty();
    }
}
