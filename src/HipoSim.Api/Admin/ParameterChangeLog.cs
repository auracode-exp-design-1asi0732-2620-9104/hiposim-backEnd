using System.Text.Json;
using HipoSim.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HipoSim.Api.Admin;

/// <summary>Administrator who made a parameter change.</summary>
public sealed record ParameterChangeAuthor(Guid Id, string FullName, string Email);

/// <summary>One entry of the parameter history (US12).</summary>
/// <param name="Id">Identifier of the change.</param>
/// <param name="ParameterKey">Parameter that changed, for example `annualEffectiveRate` or `goodPayerBonusRanges`.</param>
/// <param name="PreviousValue">Value before the change, or null for the first value of a parameter.</param>
/// <param name="NewValue">Value after the change.</param>
/// <param name="ChangedBy">Administrator who saved the change.</param>
/// <param name="ChangedAt">When the change was saved.</param>
/// <param name="SupportingDocument">Document that backs the change, such as a resolution number or its link.</param>
public sealed record ParameterChangeResponse(
    Guid Id,
    string ParameterKey,
    JsonElement? PreviousValue,
    JsonElement NewValue,
    ParameterChangeAuthor ChangedBy,
    DateTimeOffset ChangedAt,
    string SupportingDocument);

/// <summary>
/// History of the financial parameters (US12). The endpoints that update a parameter (US09 and US10) call
/// <see cref="Record"/> with the old and the new value before <c>SaveChangesAsync</c>, so the change and its history
/// entry are stored in the same transaction: there is never a change without history or history without a change.
/// </summary>
public sealed class ParameterChangeLog(HipoSimDbContext database, TimeProvider clock)
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;
    public const int MaxKeyLength = 60;
    public const int MinSupportingDocumentLength = 3;
    public const int MaxSupportingDocumentLength = 300;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Adds a history entry to the current unit of work. It does not save: the caller saves it together with the
    /// parameter it changed.
    /// </summary>
    /// <param name="parameterKey">Stable camelCase name of the parameter, such as <c>annualEffectiveRate</c>.</param>
    /// <param name="previousValue">Value before the change; null when the parameter had no value.</param>
    /// <param name="newValue">Value after the change.</param>
    /// <param name="adminId">Id of the administrator (the <c>sub</c> of the JWT).</param>
    /// <param name="supportingDocument">
    /// Document that backs the change (US12), as the administrator typed it. Check it first with
    /// <see cref="ValidateSupportingDocument"/> so the update endpoint answers 400 instead of failing here.
    /// </param>
    public ParameterChange Record(
        string parameterKey, object? previousValue, object? newValue, Guid adminId, string supportingDocument)
    {
        if (string.IsNullOrWhiteSpace(parameterKey) || parameterKey.Length > MaxKeyLength)
            throw new ArgumentException($"The parameter key must have 1 to {MaxKeyLength} characters.", nameof(parameterKey));
        if (ValidateSupportingDocument(supportingDocument) is { } error)
            throw new ArgumentException(error, nameof(supportingDocument));

        var change = new ParameterChange
        {
            Id = Guid.NewGuid(),
            ParameterKey = parameterKey,
            PreviousValue = previousValue is null ? null : JsonSerializer.Serialize(previousValue, Json),
            NewValue = JsonSerializer.Serialize(newValue, Json),
            ChangedBy = adminId,
            ChangedAt = clock.GetUtcNow(),
            SupportingDocument = supportingDocument.Trim()
        };
        database.ParameterChanges.Add(change);
        return change;
    }

    /// <summary>
    /// Null when <paramref name="supportingDocument"/> is acceptable; otherwise the message for the
    /// <c>supportingDocument</c> field of a 400 answer. Every parameter change needs one (US12).
    /// </summary>
    public static string? ValidateSupportingDocument(string? supportingDocument)
    {
        var length = supportingDocument?.Trim().Length ?? 0;
        return length is < MinSupportingDocumentLength or > MaxSupportingDocumentLength
            ? $"supportingDocument is required and must have {MinSupportingDocumentLength} to {MaxSupportingDocumentLength} characters."
            : null;
    }

    /// <summary>The newest changes first, optionally only those of one parameter.</summary>
    public async Task<IReadOnlyList<ParameterChangeResponse>> ListAsync(
        string? parameterKey, int limit, CancellationToken cancellationToken)
    {
        var changes = database.ParameterChanges.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(parameterKey))
            changes = changes.Where(c => c.ParameterKey == parameterKey);

        var rows = await changes
            .OrderByDescending(c => c.ChangedAt)
            .ThenByDescending(c => c.Id)
            .Take(limit)
            .Join(database.Users, c => c.ChangedBy, u => u.Id,
                (c, u) => new { Change = c, u.Id, u.FullName, u.Email })
            .ToListAsync(cancellationToken);

        return rows
            .OrderByDescending(r => r.Change.ChangedAt)
            .ThenByDescending(r => r.Change.Id)
            .Select(r => new ParameterChangeResponse(
                r.Change.Id,
                r.Change.ParameterKey,
                r.Change.PreviousValue is null ? null : Parse(r.Change.PreviousValue),
                Parse(r.Change.NewValue),
                new ParameterChangeAuthor(r.Id, r.FullName, r.Email),
                r.Change.ChangedAt,
                r.Change.SupportingDocument))
            .ToList();
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
