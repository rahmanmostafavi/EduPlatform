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

    public Guid? ActorAdminAccountId { get; private set; }
    public Guid? ActorSessionId { get; private set; }
    public Guid? TargetAdminAccountId { get; private set; }
    public Guid? TargetRoleId { get; private set; }
    public string? Operation { get; private set; }
    public string? ResourceType { get; private set; }
    public Guid? ResourceId { get; private set; }
    public string? Reason { get; private set; }
    public Guid? CorrelationId { get; private set; }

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

    public static SecurityAuditEvent CreateAdminCourseOfferMutation(
        DateTimeOffset occurredAt,
        Guid actorAdminAccountId,
        Guid actorSessionId,
        Guid courseId,
        bool created)
    {
        if (actorAdminAccountId == Guid.Empty)
            throw new ArgumentException("Actor account ID is required.", nameof(actorAdminAccountId));
        if (actorSessionId == Guid.Empty)
            throw new ArgumentException("Actor session ID is required.", nameof(actorSessionId));
        if (courseId == Guid.Empty)
            throw new ArgumentException("Course ID is required.", nameof(courseId));

        var operation = created ? "admin.course.offer.create" : "admin.course.offer.update";
        return new SecurityAuditEvent(
            Guid.NewGuid(),
            occurredAt,
            created ? "admin.course.offer.created" : "admin.course.offer.updated",
            null,
            actorSessionId,
            "success",
            "admin")
        {
            ActorAdminAccountId = actorAdminAccountId,
            ActorSessionId = actorSessionId,
            Operation = operation,
            ResourceType = "course-offer",
            ResourceId = courseId,
            Reason = created ? "Course offer created." : "Course offer terms updated."
        };
    }

    public static SecurityAuditEvent CreateAdminAccountSuspension(
        DateTimeOffset occurredAt,
        Guid actorAdminAccountId,
        Guid actorSessionId,
        Guid targetAdminAccountId,
        string reason)
    {
        if (actorAdminAccountId == Guid.Empty) throw new ArgumentException("Actor account ID is required.", nameof(actorAdminAccountId));
        if (actorSessionId == Guid.Empty) throw new ArgumentException("Actor session ID is required.", nameof(actorSessionId));
        if (targetAdminAccountId == Guid.Empty) throw new ArgumentException("Target account ID is required.", nameof(targetAdminAccountId));
        if (actorAdminAccountId == targetAdminAccountId)
            throw new ArgumentException("An administrator cannot suspend their own account.", nameof(targetAdminAccountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        reason = reason.Trim();
        if (reason.Length > 300) throw new ArgumentOutOfRangeException(nameof(reason));

        return new SecurityAuditEvent(Guid.NewGuid(), occurredAt, "admin.account.suspended",
            targetAdminAccountId, actorSessionId, "success", "admin")
        {
            ActorAdminAccountId = actorAdminAccountId,
            ActorSessionId = actorSessionId,
            TargetAdminAccountId = targetAdminAccountId,
            Operation = "admin.account.suspend",
            ResourceType = "admin-account",
            ResourceId = targetAdminAccountId,
            Reason = reason
        };
    }

    public static SecurityAuditEvent CreateRbac(
        DateTimeOffset occurredAt,
        Guid actorAdminAccountId,
        Guid? actorSessionId,
        Guid? targetAdminAccountId,
        Guid? targetRoleId,
        string operation,
        string resourceType,
        Guid resourceId,
        string reason,
        Guid correlationId,
        string outcome,
        string? source = null)
    {
        if (actorAdminAccountId == Guid.Empty) throw new ArgumentException("Actor account ID is required.", nameof(actorAdminAccountId));
        if (actorSessionId == Guid.Empty) throw new ArgumentException("Actor session ID must be null or non-empty.", nameof(actorSessionId));
        if (targetAdminAccountId == Guid.Empty) throw new ArgumentException("Target account ID must be null or non-empty.", nameof(targetAdminAccountId));
        if (targetRoleId == Guid.Empty) throw new ArgumentException("Target role ID must be null or non-empty.", nameof(targetRoleId));
        if (resourceId == Guid.Empty) throw new ArgumentException("Resource ID is required.", nameof(resourceId));
        if (correlationId == Guid.Empty) throw new ArgumentException("Correlation ID is required.", nameof(correlationId));
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        operation = operation.Trim();
        resourceType = resourceType.Trim();
        outcome = outcome.Trim();
        if (operation.Length > 80) throw new ArgumentOutOfRangeException(nameof(operation));
        if (resourceType.Length > 80) throw new ArgumentOutOfRangeException(nameof(resourceType));
        if (operation is not ("role.assignment.grant" or "role.assignment.revoke" or "permission.grant" or "permission.grant.revoke"))
            throw new ArgumentException("Unsupported RBAC audit operation.", nameof(operation));
        if (resourceType is not ("admin-account-role-assignment" or "admin-role-permission"))
            throw new ArgumentException("Unsupported RBAC audit resource type.", nameof(resourceType));
        var expectedResourceType = operation.StartsWith("role.assignment.", StringComparison.Ordinal)
            ? "admin-account-role-assignment"
            : "admin-role-permission";
        if (!string.Equals(resourceType, expectedResourceType, StringComparison.Ordinal))
            throw new ArgumentException("RBAC audit operation does not match its resource type.", nameof(resourceType));
        var isRoleAssignment = operation.StartsWith("role.assignment.", StringComparison.Ordinal);
        if (isRoleAssignment && (targetAdminAccountId is null || targetRoleId is not null))
            throw new ArgumentException("Role-assignment audit events require a target administrator and no target role.", nameof(targetAdminAccountId));
        if (!isRoleAssignment && (targetAdminAccountId is not null || targetRoleId is null))
            throw new ArgumentException("Permission-grant audit events require a target role and no target administrator.", nameof(targetRoleId));
        if (outcome is not ("success" or "denied" or "failure"))
            throw new ArgumentException("Unsupported RBAC audit outcome.", nameof(outcome));
        if (reason.Trim().Length > 300) throw new ArgumentOutOfRangeException(nameof(reason));
        if (outcome.Length > 40) throw new ArgumentOutOfRangeException(nameof(outcome));
        source = string.IsNullOrWhiteSpace(source) ? null : source.Trim();
        if (source?.Length > 80) throw new ArgumentOutOfRangeException(nameof(source));

        var audit = new SecurityAuditEvent(Guid.NewGuid(), occurredAt, "rbac.mutation",
            targetAdminAccountId, actorSessionId, outcome, source)
        {
            ActorAdminAccountId = actorAdminAccountId,
            ActorSessionId = actorSessionId,
            TargetAdminAccountId = targetAdminAccountId,
            TargetRoleId = targetRoleId,
            Operation = operation,
            ResourceType = resourceType,
            ResourceId = resourceId,
            Reason = reason.Trim(),
            CorrelationId = correlationId
        };
        return audit;
    }
}
