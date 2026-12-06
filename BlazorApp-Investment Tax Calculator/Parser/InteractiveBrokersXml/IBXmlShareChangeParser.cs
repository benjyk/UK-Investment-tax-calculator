using InvestmentTaxCalculator.Model;

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace InvestmentTaxCalculator.Parser.InteractiveBrokersXml;

public static partial class IBXmlShareChangeParser
{
    private const string Isin = @"([A-Z]{2}[A-Z0-9]{9}[0-9])";
    [GeneratedRegex(@"^[^(]+\(" + Isin + @"\)\s+CUSIP/ISIN CHANGE TO\s+\(" + Isin + @"\)", RegexOptions.CultureInvariant)]
    private static partial Regex IsinChange();

    [GeneratedRegex(@"^[^(]+\(" + Isin + @"\)\s+SPLIT\s+[^()]+\(([^,]+),.*?,\s*" + Isin + @"\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SplitWithIsins();

    public static void ReadActions(XElement document, AssetTypeToLoadSetting settings, TaxEventLists result)
    {
        var rows = document.Descendants("CorporateAction").Where(row => row.GetOptionalAttribute("levelOfDetail") is "" or "DETAIL")
            .Where(row => row.GetOptionalAttribute("type") is "IC" or "TC" or "FI" or "FS" or "RS");
        foreach (var group in rows.GroupBy(row =>
        {
            string type = row.GetOptionalAttribute("type");
            string description = row.GetOptionalAttribute("description");
            Match ids = type == "IC" ? IsinChange().Match(description) : Match.Empty;
            return (Type: type, Category: row.GetOptionalAttribute("assetCategory"), Description: ids.Success ? ids.Value : description,
                Account: row.GetOptionalAttribute("accountId"), Date: row.GetOptionalAttribute("dateTime"), Id: row.GetOptionalAttribute("actionID"));
        }))
        {
            var (type, category, description, _, _, _) = group.Key;
            bool enabled = category switch
            {
                "STK" or "" => settings.LoadStocks,
                "FUND" => settings.LoadFunds,
                "WAR" => settings.LoadOptions,
                "BOND" or "BILL" => settings.LoadBonds,
                _ => false
            };
            if (!enabled) continue;

            if (type is "FS" or "RS" or "FI")
            {
                var ids = SplitWithIsins().Match(description);
                if (category is not ("" or "STK" or "FUND") || !ids.Success) continue;
                foreach (var row in group)
                {
                    string symbol = row.GetAttribute("symbol");
                    if (symbol.EndsWith(".OLD", StringComparison.OrdinalIgnoreCase) || ids.Groups[2].Value.Trim() != symbol) continue;
                    string newIsin = ids.Groups[3].Value;
                    string reported = row.GetOptionalAttribute("isin");
                    if (reported.Length == 0 || reported == newIsin)
                        AddLink(result, ids.Groups[1].Value, newIsin);
                    else
                        Warn(result, $"Check the ISINs of both holdings for this stock split. {description}");
                }
            }
            else if (type == "IC")
            {
                var ids = IsinChange().Match(description);
                if (category is "STK" or "FUND" && ids.Success && IsShareExchange(group, ids.Groups[1].Value, ids.Groups[2].Value))
                    AddLink(result, ids.Groups[1].Value, ids.Groups[2].Value);
                else
                    Warn(result, $"Reconcile this issue change before using the tax totals. Review both holdings and any consideration. {description}");
            }
            else if (type == "TC")
            {
                Warn(result, $"Check that this takeover and its actual consideration are entered in Corporate Actions. {description}");
            }
        }
    }

    private static bool IsShareExchange(IEnumerable<XElement> rows, string oldIsin, string newIsin)
    {
        decimal removed = 0, delivered = 0;
        foreach (var row in rows)
        {
            if (!decimal.TryParse(row.GetOptionalAttribute("quantity"), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal quantity)) return false;
            string cash = row.GetOptionalAttribute("proceeds");
            if (cash.Length > 0 && (!decimal.TryParse(cash, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal proceeds) || proceeds != 0)) return false;
            string reported = row.GetOptionalAttribute("isin");
            if (reported.Length > 0 && reported != (quantity > 0 ? newIsin : oldIsin)) return false;
            if (quantity > 0) delivered += quantity;
            else removed -= quantity;
        }
        return delivered > 0 && (removed == 0 || removed == delivered);
    }

    private static void AddLink(TaxEventLists result, string oldIsin, string newIsin)
    {
        var link = new ShareIdentityLink(oldIsin, newIsin);
        if (oldIsin != newIsin && !result.BrokerShareLinks.Contains(link)) result.BrokerShareLinks.Add(link);
    }

    private static void Warn(TaxEventLists result, string message)
    {
        if (!result.ImportWarnings.Contains(message)) result.ImportWarnings.Add(message);
    }
}
