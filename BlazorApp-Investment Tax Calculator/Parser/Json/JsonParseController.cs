using InvestmentTaxCalculator.Model;
using InvestmentTaxCalculator.Model.TaxEvents;
using InvestmentTaxCalculator.Services;

using System.Text.Json;
using System.Text.Json.Serialization;

namespace InvestmentTaxCalculator.Parser.Json;

public class JsonParseController(AssetTypeToLoadSetting assetTypeToLoadSetting, ResidencyStatusRecord residencyStatusRecord,
    ShareIdentityRegistry shareIdentityRegistry) : ITaxEventFileParser
{
    public TaxEventLists ParseFile(string data)
    {
        TaxEventLists resultFiltered = new();
        using JsonDocument document = JsonDocument.Parse(data);
        JsonElement root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object && IsLegacyForkExport(root))
            throw new ParseException("This older fork used a different format for bonds or corporate actions. Import your original IBKR Flex XML and re-enter any manual events from the archived session.");
        ExportImportData? result = root.Deserialize(MyJsonContext.Default.ExportImportData);
        if (result == null) return resultFiltered;
        RemoveShortPositionPrefixFromFutureNames(result.FutureContractTrades);
        if (result.ResidencyStatusRanges is { Count: > 0 })
        {
            residencyStatusRecord.Ranges = result.ResidencyStatusRanges;
        }
        if (result.ShareIdentityLinks is { Count: > 0 })
        {
            // Restore user declared share links so they apply when the imported events are registered.
            shareIdentityRegistry.ImportManualLinks(result.ShareIdentityLinks);
        }
        resultFiltered = assetTypeToLoadSetting.FilterTaxEvent(result);
        return resultFiltered;
    }

    private static bool IsLegacyForkExport(JsonElement root)
    {
        if (root.TryGetProperty("CorporateActions", out var actions) && actions.ValueKind == JsonValueKind.Array &&
            actions.EnumerateArray().Any(a => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("$type", out var type) &&
                type.ValueKind == JsonValueKind.String && type.GetString() == "symbolChange")) return true;
        // Upstream added residency metadata before it assigned 4 to FUND. The older fork used 4 for BOND.
        bool hasUpstreamResidency = root.TryGetProperty("ResidencyStatusRanges", out var ranges) && ranges.ValueKind == JsonValueKind.Array;
        return (!hasUpstreamResidency && ContainsLegacyValue("Trades", "AssetType")) || ContainsLegacyValue("Trades", "TradeReason") ||
            ContainsLegacyValue("OptionTrades", "TradeReason");

        // The fork also emitted synthetic merger acquisitions with TradeReason.CorporateAction = 4.
        bool ContainsLegacyValue(string list, string property) =>
            root.TryGetProperty(list, out var trades) && trades.ValueKind == JsonValueKind.Array &&
            trades.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.Object && t.TryGetProperty(property, out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int code) && code == 4);
    }

    /// <summary>
    /// Earlier versions renamed a future trade in a short position to "Short &lt;contract&gt;" when calculating, and a session exported
    /// after calculating kept that name, which split the trades of one contract into two assets on the next calculation.
    /// The short position is now worked out on every calculation, so restore the contract name. A contract name cannot start with
    /// the prefix (broker symbols have no space, and the manual entry form and calculation refuse such names), so only names given
    /// by the old calculation are changed.
    /// </summary>
    private static void RemoveShortPositionPrefixFromFutureNames(IEnumerable<FutureContractTrade> trades)
    {
        foreach (FutureContractTrade trade in trades)
        {
            while (trade.AssetName.StartsWith(FutureContractTrade.ShortPositionPrefix, StringComparison.Ordinal))
            {
                trade.AssetName = trade.AssetName[FutureContractTrade.ShortPositionPrefix.Length..];
            }
        }
    }

    public bool CheckFileValidity(string data, string contentType)
    {
        return contentType == "application/json";
    }
}


/// <summary>
/// Workaround due to trimmer problem https://github.com/dotnet/runtime/issues/62242
/// </summary>
[JsonSerializable(typeof(TaxEventLists))]
[JsonSerializable(typeof(ExportImportData))]
[JsonSerializable(typeof(ExcessReportableIncome))]
[JsonSerializable(typeof(FundEqualisation))]
[JsonSerializable(typeof(ShareIdentityLink))]
internal partial class MyJsonContext : JsonSerializerContext { }
