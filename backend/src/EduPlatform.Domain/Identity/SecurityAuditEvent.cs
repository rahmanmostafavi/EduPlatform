using System.Security.Cryptography;

namespace EduPlatform.Domain.Identity;

/// <summary>
/// Append-only security event. Payload intentionally contains no OTP or raw token material.
/// </summary>
public sealed class SecurityAuditEvent
{
    private SecurityAuditEvent() { }

    private SecurityAuditEvent(Guid id, DateTimeOffset occurredAt, string eventType,
        Guid? accountId, Guid? sessionId, string outcome, string? source)
    {
        Id = id;
        OccurredAt = occurredAt;
        EventType = eventType;
        AccountId = accountId;
        SessionId = sessionId;
        Outcome = outcome;
        Source = source;
    }

    public Guid Id { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public Guid? AccountId { get; private set; }
    public Guid? SessionId { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public string? Source { get; private set; }

    public static SecurityAuditEvent Create(DateTimeOffset occurredAt, string eventType,
        Guid? accountId, Guid? sessionId, string outcome, string? source = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        if (eventType.Length > 80) throw new ArgumentOutOfRangeException(nameof(eventType));
        if (outcome.Length > 40) throw new ArgumentOutOfRangeException(nameof(outcome));
        if (source?.Length > 80) throw new ArgumentOutOfRangeException(nameof(source));
        return new SecurityAuditEvent(Guid.NewGuid(), occurredAt, eventType, accountId, sessionId, outcome, source);
    }
}
