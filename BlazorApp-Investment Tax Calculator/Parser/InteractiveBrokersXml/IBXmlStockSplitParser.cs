using InvestmentTaxCalculator.Model.TaxEvents;

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace InvestmentTaxCalculator.Parser.InteractiveBrokersXml;

public static class IBXmlStockSplitParser
{
    public static IList<StockSplit> ParseXml(XElement document)
    {
        List<StockSplit> splits = [];
        HashSet<(string Symbol, string Event)> seen = [];
        HashSet<string> splitTerms = [];
        foreach (var row in document.Descendants("CorporateAction").Where(row => row.GetAttribute("type") is "FS" or "RS" or "FI"))
        {
            // Flex can include both the removal of the .OLD line and delivery of the new shares.
            if (row.GetAttribute("symbol").EndsWith(".OLD", StringComparison.OrdinalIgnoreCase)) continue;
            if (StockSplitMaker(row) is not { } split) continue;
            string id = row.GetOptionalAttribute("actionID");
            if (id.Length > 0 && !seen.Add((split.AssetName, id))) continue;
            if (splitTerms.Add(split.GetDuplicateSignature())) splits.Add(split);
        }
        return splits;
    }

    private static StockSplit? StockSplitMaker(XElement element)
    {
        // Matches "SPLIT 1 FOR 10", "SPLIT 10 TO 1", "SPLIT 2:1" etc.
        string matchExpression = @"SPLIT\s*(\d+)\s*(?:FOR|TO|:)\s*(\d+)";
        string description = element.GetAttribute("description");
        
        Regex regex = new(matchExpression, RegexOptions.Compiled | RegexOptions.IgnoreCase);
        Match matchResult = regex.Match(description);
        
        if (!matchResult.Success)
        {
            return null; // Or handle unparsed split descriptions as needed
        }

        return new StockSplit
        {
            AssetName = element.GetAttribute("symbol"),
            Isin = element.GetOptionalAttribute("isin"),
            Date = XmlParserHelper.ParseDate(element.GetAttribute("dateTime")),
            SplitTo = int.Parse(matchResult.Groups[1].Value),
            SplitFrom = int.Parse(matchResult.Groups[2].Value),
        };
    }
}
