using HipoSim.Api.Admin;

namespace HipoSim.Api.Parameters;

/// <summary>New reference TEA (US09).</summary>
/// <param name="AnnualEffectiveRate">TEA as a fraction greater than 0 and at most 1: 0.0885 means 8.85%.</param>
/// <param name="SupportingDocument">Document that backs the change, such as a resolution number or its link (3 to 300 characters).</param>
public sealed record UpdateReferenceRateRequest(double? AnnualEffectiveRate, string? SupportingDocument);

/// <summary>One price range of a new Bono del Buen Pagador table. The three fields are required.</summary>
/// <param name="MinPrice">Lowest property price of the range, included. Zero or more.</param>
/// <param name="MaxPrice">Highest property price of the range, included. Greater than the minimum.</param>
/// <param name="Bonus">Bonus amount in PEN, greater than 0 and lower than the maximum price.</param>
public sealed record GoodPayerBonusRangeRequest(double? MinPrice, double? MaxPrice, double? Bonus);

/// <summary>New Bono del Buen Pagador table (US10). It replaces the whole table in force.</summary>
/// <param name="GoodPayerBonusRanges">From 1 to 10 ranges, in any order. They cannot overlap.</param>
/// <param name="SupportingDocument">Document that backs the change, such as a resolution number or its link (3 to 300 characters).</param>
public sealed record UpdateBonusRangesRequest(
    IReadOnlyList<GoodPayerBonusRangeRequest?>? GoodPayerBonusRanges,
    string? SupportingDocument);

/// <summary>
/// What an update of a parameter must satisfy. Every method returns the errors keyed by the camelCase request
/// property; an empty result means the update can be saved.
/// </summary>
public static class ParameterRules
{
    public const int MaxBonusRanges = 10;

    public static Dictionary<string, string[]> Validate(UpdateReferenceRateRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.AnnualEffectiveRate is not { } rate)
            errors["annualEffectiveRate"] = ["The annualEffectiveRate field is required."];
        else
            CheckRate(rate, errors);

        CheckSupportingDocument(request.SupportingDocument, errors);
        return errors;
    }

    public static Dictionary<string, string[]> Validate(UpdateBonusRangesRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        CheckRanges(request.GoodPayerBonusRanges, errors);
        CheckSupportingDocument(request.SupportingDocument, errors);
        return errors;
    }

    /// <summary>A preview (US11) accepts exactly the values that could be saved afterwards.</summary>
    public static Dictionary<string, string[]> Validate(ParameterPreviewRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.AnnualEffectiveRate is null && request.GoodPayerBonusRanges is null)
        {
            const string Message = "Send annualEffectiveRate, goodPayerBonusRanges or both.";
            errors["annualEffectiveRate"] = [Message];
            errors["goodPayerBonusRanges"] = [Message];
            return errors;
        }

        if (request.AnnualEffectiveRate is { } rate)
            CheckRate(rate, errors);
        if (request.GoodPayerBonusRanges is { } ranges)
            CheckRanges(ranges, errors);
        return errors;
    }

    /// <summary>The table as it is stored: sorted by minimum price. Only for ranges that passed validation.</summary>
    public static IReadOnlyList<GoodPayerBonusRange> ToRanges(IReadOnlyList<GoodPayerBonusRangeRequest?> ranges) =>
        ranges
            .Select(range => new GoodPayerBonusRange(range!.MinPrice!.Value, range.MaxPrice!.Value, range.Bonus!.Value))
            .OrderBy(range => range.MinPrice)
            .ToList();

    // The same limits POST /api/simulations applies to the rate, so a saved TEA can always be simulated.
    private static void CheckRate(double rate, Dictionary<string, string[]> errors)
    {
        if (!double.IsFinite(rate) || rate <= 0 || rate > 1)
            errors["annualEffectiveRate"] =
                ["The annualEffectiveRate must be a fraction greater than 0 and at most 1 (0.085 means 8.5%)."];
    }

    private static void CheckSupportingDocument(string? document, Dictionary<string, string[]> errors)
    {
        if (ParameterChangeLog.ValidateSupportingDocument(document) is { } error)
            errors["supportingDocument"] = [error];
    }

    private static void CheckRanges(
        IReadOnlyList<GoodPayerBonusRangeRequest?>? ranges, Dictionary<string, string[]> errors)
    {
        const string Field = "goodPayerBonusRanges";

        // An empty table would silently remove the bonus from every new simulation.
        if (ranges is null || ranges.Count is 0 or > MaxBonusRanges)
        {
            errors[Field] = [$"{Field} is required and must have 1 to {MaxBonusRanges} ranges."];
            return;
        }

        var valid = new List<(double Min, double Max)>();
        for (var index = 0; index < ranges.Count; index++)
        {
            var name = $"{Field}[{index}]";
            if (ranges[index] is not { } range)
            {
                errors[name] = ["The range cannot be null."];
                continue;
            }

            var min = range.MinPrice;
            if (min is null || !double.IsFinite(min.Value) || min < 0)
            {
                errors[$"{name}.minPrice"] = ["The minPrice is required and cannot be negative."];
                min = null;
            }

            var max = range.MaxPrice;
            if (max is null || !double.IsFinite(max.Value) || max <= 0)
            {
                errors[$"{name}.maxPrice"] = ["The maxPrice is required and must be greater than 0."];
                max = null;
            }
            else if (min is not null && max <= min)
            {
                errors[$"{name}.maxPrice"] = ["The maxPrice must be greater than the minPrice."];
                max = null;
            }

            if (range.Bonus is not { } bonus || !double.IsFinite(bonus) || bonus <= 0)
                errors[$"{name}.bonus"] = ["The bonus is required and must be greater than 0."];
            else if (max is not null && bonus >= max)
                errors[$"{name}.bonus"] = ["The bonus must be lower than the maxPrice."];

            if (min is not null && max is not null)
                valid.Add((min.Value, max.Value));
        }

        // Two ranges may share a boundary price (the engine gives it to the lower range) but nothing more.
        var sorted = valid.OrderBy(range => range.Min).ThenBy(range => range.Max).ToList();
        if (sorted.Zip(sorted.Skip(1)).Any(pair => pair.Second.Min < pair.First.Max))
            errors[Field] = ["The ranges cannot overlap. Two ranges may only share a boundary price."];
    }
}
