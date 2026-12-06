using InvestmentTaxCalculator.Enumerations;
using InvestmentTaxCalculator.Model.TaxEvents;

using System.Xml;
using System.Xml.Linq;

namespace InvestmentTaxCalculator.Parser.InteractiveBrokersXml;

public static class IBXmlBondRedemptionParser
{
    public static IEnumerable<Trade> ParseXml(XElement document)
    {
        HashSet<(string Account, string Transaction)> seen = [];
        foreach (var row in document.Descendants("CorporateAction").Where(row =>
            row.GetOptionalAttribute("type") == "BM" && row.GetOptionalAttribute("assetCategory") == "BOND"))
        {
            // Flex can include closed-lot rows alongside its transaction detail.
            if (row.GetOptionalAttribute("levelOfDetail") is not ("" or "DETAIL")) continue;
            decimal quantity = XmlConvert.ToDecimal(row.GetAttribute("quantity"));
            if (quantity == 0) continue;
            if (quantity > 0 || XmlConvert.ToDecimal(row.GetAttribute("proceeds")) < 0)
                throw new ParseException($"Review the signed bond maturity for {row.GetAttribute("symbol")}. Only redemption of a long holding is supported.");
            string transaction = row.GetOptionalAttribute("transactionID");
            if (transaction.Length > 0 && !seen.Add((row.GetOptionalAttribute("accountId"), transaction))) continue;
            yield return new Trade
            {
                AssetType = AssetCategoryType.BOND,
                AcquisitionDisposal = TradeType.DISPOSAL,
                AssetName = row.GetAttribute("symbol"),
                Isin = row.GetOptionalAttribute("isin"),
                Date = XmlParserHelper.ParseDate(row.GetAttribute("dateTime")),
                Quantity = -quantity,
                Description = row.GetAttribute("description"),
                GrossProceed = row.BuildDescribedMoney("proceeds", "currency", "fxRateToBase", "Redemption proceeds")
            };
        }
    }
}
