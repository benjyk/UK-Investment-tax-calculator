using InvestmentTaxCalculator.Model;

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace InvestmentTaxCalculator.Parser.InteractiveBrokersXml;

public static partial class IBXmlShareChangeParser
{
    [GeneratedRegex(@"^[^(]+\(([A-Z]{2}[A-Z0-9]{9}[0-9])\)\s+CUSIP/ISIN CHANGE TO\s+\(([A-Z]{2}[A-Z0-9]{9}[0-9])\)", RegexOptions.CultureInvariant)]
    private static partial Regex IsinChange();

    public static void ReadActions(XElement document, AssetTypeToLoadSetting settings, TaxEventLists result)
    {
        foreach (var row in document.Descendants("CorporateAction"))
        {
            string type = row.GetOptionalAttribute("type");
            if (type is not ("IC" or "TC")) continue;
            string category = row.GetOptionalAttribute("assetCategory");
            bool enabled = category switch
            {
                "STK" or "" => settings.LoadStocks,
                "FUND" => settings.LoadFunds,
                "WAR" => settings.LoadOptions,
                _ => false
            };
            if (!enabled) continue;
            string description = row.GetAttribute("description");
            string message;
            if (type == "IC")
            {
                // IBKR repeats the description on the removal and delivery. Only the delivered instrument
                // can corroborate the new ISIN. Never infer continuity from a ticker reused by another issuer.
                if (!decimal.TryParse(row.GetOptionalAttribute("quantity"), NumberStyles.Number,
                    CultureInfo.InvariantCulture, out decimal quantity) || quantity <= 0) continue;
                var ids = IsinChange().Match(description);
                string isin = row.GetOptionalAttribute("isin");
                if (category != "WAR" && ids.Success && (isin.Length == 0 || isin == ids.Groups[2].Value))
                {
                    var link = new ShareIdentityLink(ids.Groups[1].Value, ids.Groups[2].Value);
                    if (link.Reference != link.LinkedReference && !result.BrokerShareLinks.Contains(link))
                        result.BrokerShareLinks.Add(link);
                    continue;
                }
                message = $"Review the instrument change in your statement and reconcile the affected holdings. {description}";
            }
            else
            {
                message = $"Review this takeover and enter its actual consideration in Corporate Actions. {description}";
            }
            if (!result.ImportWarnings.Contains(message)) result.ImportWarnings.Add(message);
        }
    }
}
