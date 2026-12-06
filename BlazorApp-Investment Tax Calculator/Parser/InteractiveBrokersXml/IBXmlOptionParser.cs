using InvestmentTaxCalculator.Enumerations;
using InvestmentTaxCalculator.Model.TaxEvents;

using System.Xml.Linq;

namespace InvestmentTaxCalculator.Parser.InteractiveBrokersXml;

public static class IBXmlOptionTradeParser
{
    public static IList<OptionTrade> ParseXml(XElement document)
    {
        IEnumerable<XElement> filteredElements = document.Descendants("Order").Where(row => row.GetAttribute("levelOfDetail") == "ORDER" &&
                                                                                                             row.GetAttribute("assetCategory") is "OPT" or "FOP" or "FSFOP" or "WAR");
        return filteredElements.Select(element => XmlParserHelper.ParserExceptionManager(OptionTradeMaker, element))
                                                                                          .Where(trade => trade != null).ToList()!;

    }

    private static OptionTrade? OptionTradeMaker(XElement element)
    {
        return new OptionTrade
        {
            AcquisitionDisposal = element.GetTradeType(),
            AssetName = element.GetAttribute("symbol"),
            Description = element.GetAttribute("description"),
            Date = XmlParserHelper.ParseDate(element.GetAttribute("dateTime")),
            Quantity = element.GetQuantity(),
            GrossProceed = element.GetGrossProceed(),
            Expenses = element.BuildExpenses(),
            Underlying = element.GetAttribute("underlyingSymbol"),
            StrikePrice = element.BuildMoney("strike", "currency"),
            ExpiryDate = XmlParserHelper.ParseDate(element.GetAttribute("expiry")),
            Multiplier = decimal.Parse(element.GetAttribute("multiplier")),
            PUTCALL = GetPutCall(element),
            TradeReason = element.GetAttribute("notes") switch
            {
                string s when s.Split(";").Contains("Ex") => TradeReason.OwnerExerciseOption,
                string s when s.Split(";").Contains("A") => TradeReason.OptionAssigned,
                string s when s.Split(";").Contains("Ep") => TradeReason.Expired,
                _ => TradeReason.OrderedTrade
            },
            Isin = element.GetOptionalAttribute("isin")
        };
    }

    private static PUTCALL GetPutCall(XElement element)
    {
        string side = element.GetOptionalAttribute("putCall");
        if (side.Length == 0 && element.GetAttribute("assetCategory") == "WAR")
            side = element.GetAttribute("description").Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        return side.ToUpperInvariant() switch
        {
            "C" or "CALL" => PUTCALL.CALL,
            "P" or "PUT" => PUTCALL.PUT,
            _ => throw new ParseException($"Cannot determine put/call for {element.GetAttribute("symbol")}. Include putCall or a warrant description ending in C or P.")
        };
    }
}

