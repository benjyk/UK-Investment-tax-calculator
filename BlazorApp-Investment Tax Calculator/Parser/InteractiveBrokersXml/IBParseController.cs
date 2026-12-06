using InvestmentTaxCalculator.Model;

using System.Xml.Linq;

namespace InvestmentTaxCalculator.Parser.InteractiveBrokersXml;

public class IBParseController(AssetTypeToLoadSetting assetTypeToLoadSetting) : ITaxEventFileParser
{
    private readonly IBXmlFxParser _xmlFxParser = new();

    public TaxEventLists ParseFile(string data)
    {
        TaxEventLists result = new();
        XElement? xml = XDocument.Parse(data).Root;
        if (xml is not null)
        {
            if (assetTypeToLoadSetting.LoadDividends) result.Dividends.AddRange(IBXmlDividendParser.ParseXml(xml));
            if (assetTypeToLoadSetting.LoadDividends) result.CorporateActions.AddRange(IBXmlDividendParser.ParseReturnOfCapital(xml));
            result.CorporateActions.AddRange(IBXmlStockSplitParser.ParseXml(xml));
            IBXmlShareChangeParser.ReadActions(xml, assetTypeToLoadSetting, result);
            if (assetTypeToLoadSetting.LoadStocks) result.Trades.AddRange(IBXmlStockTradeParser.ParseXml(xml));
            if (assetTypeToLoadSetting.LoadFunds) result.Trades.AddRange(IBXmlStockTradeParser.ParseFundXml(xml));
            if (assetTypeToLoadSetting.LoadBonds)
            {
                result.Trades.AddRange(IBXmlStockTradeParser.ParseBondXml(xml));
                result.Trades.AddRange(IBXmlBondRedemptionParser.ParseXml(xml));
            }
            if (assetTypeToLoadSetting.LoadFutures) result.FutureContractTrades.AddRange(IBXmlFutureTradeParser.ParseXml(xml));
            if (assetTypeToLoadSetting.LoadFx) result.Trades.AddRange(_xmlFxParser.ParseXml(xml));
            if (assetTypeToLoadSetting.LoadOptions) result.OptionTrades.AddRange(IBXmlOptionTradeParser.ParseXml(xml));
            if (assetTypeToLoadSetting.LoadOptions) result.CashSettlements.AddRange(IBXmlCashSettlementParser.ParseXml(xml));
            if (assetTypeToLoadSetting.LoadInterestIncome) result.InterestIncomes.AddRange(IBXmlInterestIncomeParser.ParseXml(xml));
        }
        return result;
    }

    public bool CheckFileValidity(string data, string contentType)
    {
        if (contentType.Split(';')[0].Trim().ToLowerInvariant() is not ("text/xml" or "application/xml")) return false;
        XElement? xml = XDocument.Parse(data).Root;
        if (xml is null) return false;
        return xml.DescendantsAndSelf("FlexQueryResponse").Any() && xml.Descendants("FlexStatements").Any();
    }
}
