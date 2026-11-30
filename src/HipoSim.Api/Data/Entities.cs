namespace HipoSim.Api.Data;

public sealed class Agency
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AppUser
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string EmailNormalized { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "buyer";
    public Guid? AgencyId { get; set; }
    public DateTimeOffset AcceptedTermsAt { get; set; }
    public DateTimeOffset AcceptedDataProcessingAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ContactMessage
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Anonymous usage event for the experiments (TS09). No personal data.</summary>
public sealed class UsageEvent
{
    public Guid Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Properties { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

/// <summary>
/// A financial parameter in force (US09 and US10), one row per parameter. The value is JSON, with the same keys and
/// shapes as <see cref="ParameterChange"/>, which keeps the past values (US12).
/// </summary>
public sealed class AdminParameter
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = "null";
    public DateTimeOffset EffectiveFrom { get; set; }
}

/// <summary>
/// One change of a financial parameter made by a platform administrator (US12). Values are stored as JSON so the
/// same table holds the rate (a number) and the bonus ranges (a list).
/// </summary>
public sealed class ParameterChange
{
    public Guid Id { get; set; }
    public string ParameterKey { get; set; } = string.Empty;
    public string? PreviousValue { get; set; }
    public string NewValue { get; set; } = "null";
    public Guid ChangedBy { get; set; }
    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>Document that backs the change (US12), for example a resolution number or the link to it.</summary>
    public string SupportingDocument { get; set; } = string.Empty;
}

/// <summary>A simulation that a buyer saved under a name (US06).</summary>
public sealed class Scenario
{
    public Guid Id { get; set; }
    public Guid BuyerId { get; set; }
    public Guid SimulationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class StoredSimulation
{
    public Guid Id { get; set; }
    public Guid? BuyerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string InputJson { get; set; } = "{}";
    public string ResponseJson { get; set; } = "{}";
}

public sealed class Lead
{
    public Guid Id { get; set; }
    public Guid BuyerId { get; set; }
    public Guid AgencyId { get; set; }
    public Guid SimulationId { get; set; }
    public string Status { get; set; } = "New";
    public DateTimeOffset ConsentGrantedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class LeadNote
{
    public Guid Id { get; set; }
    public Guid LeadId { get; set; }
    public Guid AuthorId { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class LeadStatusChange
{
    public Guid Id { get; set; }
    public Guid LeadId { get; set; }
    public Guid ChangedBy { get; set; }
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public DateTimeOffset ChangedAt { get; set; }
}
