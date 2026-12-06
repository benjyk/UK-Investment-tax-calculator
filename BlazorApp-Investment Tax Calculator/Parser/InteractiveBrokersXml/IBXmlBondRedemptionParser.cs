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
        Dictionary<(string Account, string Isin, DateTime Date, decimal Quantity, decimal Proceeds, string Currency), bool> hasTransactionId = [];
        foreach (var row in document.Descendants("CorporateAction").Where(row =>
            (row.GetOptionalAttribute("type") is "BM" or "TM") && (row.GetOptionalAttribute("assetCategory") is "BOND" or "BILL")))
        {
            // Flex can include closed-lot rows alongside its transaction detail.
            if (row.GetOptionalAttribute("levelOfDetail") is not ("" or "DETAIL")) continue;
            decimal quantity = XmlConvert.ToDecimal(row.GetAttribute("quantity"));
            if (quantity == 0) continue;
            decimal proceeds = XmlConvert.ToDecimal(row.GetAttribute("proceeds"));
            if (quantity > 0 || proceeds < 0)
                throw new ParseException($"Review the signed bond maturity for {row.GetAttribute("symbol")}. Only redemption of a long holding is supported.");
            string isin = row.GetBondIsin();
            DateTime date = XmlParserHelper.ParseDate(row.GetAttribute("dateTime"));
            string account = row.GetOptionalAttribute("accountId");
            if (account.Length == 0) account = row.Ancestors("FlexStatement").FirstOrDefault()?.GetOptionalAttribute("accountId") ?? "";
            string transaction = row.GetOptionalAttribute("transactionID");
            if (transaction.Length > 0 && !seen.Add((account, transaction))) continue;
            var terms = (account, isin, date, quantity, proceeds, row.GetAttribute("currency"));
            if (hasTransactionId.TryGetValue(terms, out bool identified) && (!identified || transaction.Length == 0))
                throw new ParseException($"Include Transaction ID for repeated bond maturity rows for {isin} so each redemption can be counted once.");
            hasTransactionId[terms] = transaction.Length > 0;
            yield return new Trade
            {
                AssetType = AssetCategoryType.BOND,
                AcquisitionDisposal = TradeType.DISPOSAL,
                AssetName = row.GetAttribute("symbol"),
                Isin = isin,
                Date = date,
                Quantity = -quantity,
                Description = row.GetAttribute("description"),
                GrossProceed = row.BuildDescribedMoney("proceeds", "currency", "fxRateToBase", "Redemption proceeds")
            };
        }
    }
}
