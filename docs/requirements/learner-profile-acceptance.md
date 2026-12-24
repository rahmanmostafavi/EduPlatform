# Parent Account & Learner Profile Acceptance Criteria

Status: engineering decomposition of the approved account/profile baseline.
Scope: parent/guardian account ownership and persistent learner profiles. This document records the approved product behavior; it does not claim that the current identity implementation already supports these capabilities.

## Account and profile relationship

- **IDN-AC-001**: A parent/guardian account can create and manage more than one learner profile.
- **IDN-AC-002**: A learner profile belongs to exactly one parent/guardian account.
- **IDN-AC-003**: A learner profile has a stable identity that does not change when the learner advances to another school grade.
- **IDN-AC-004**: The active grade is a profile attribute that can advance over time; grade progression must not create a replacement profile.
- **IDN-AC-005**: The account can select which learner profile is currently active in the student experience.
- **IDN-AC-006**: Data belonging to one learner profile must not be exposed as another profile's data, even when both profiles share the same parent/guardian account.
- **IDN-AC-007**: Server-side authorization must verify both account ownership and learner-profile scope for every profile-specific operation.

## Learner-owned records

- **IDN-AC-008**: Course purchases and entitlements are attributable to the learner profile for which the course was purchased.
- **IDN-AC-009**: Course progress, lesson completion, bookmarks, and learning activity remain associated with the same profile across grade progression and device changes.
- **IDN-AC-010**: Practice attempts, exam attempts, answers, scores, and result history are scoped to the learner profile and remain available after grade progression.
- **IDN-AC-011**: Course-scoped questions, answers, and teacher responses retain their learner-profile attribution.
- **IDN-AC-012**: Installing the app again and signing in to the owning account restores server-held profile data and learner history.
- **IDN-AC-013**: Offline data and pending synchronization operations must retain the learner-profile identifier so that records cannot be merged into the wrong profile.

## Account deletion and protected content

- **IDN-AC-014**: Before account deletion is finalized, clearly explain that protected educational content and offline downloads will become unusable after an offline device reconnects to the server and receives the revoked authorization.
- **IDN-AC-015**: A device that remains completely offline cannot be assumed to receive a revocation immediately; enforcement occurs when it reconnects and synchronizes authorization state.

## Implementation constraints

- Authentication identifies the parent/guardian account; profile selection establishes the learner context for learner-owned operations.
- Never trust a client-supplied learner-profile ID without checking that it belongs to the authenticated account.
- Do not model a learner profile as a second login account.
- Keep account-level sessions and device limits separate from learner-profile identity.
- Profile deletion, profile transfer between accounts, and detailed data-retention policy require explicit product decisions before implementation; this document does not invent those rules.

## Verification

- Unit tests must cover profile creation, ownership, grade progression without identity replacement, and invalid ownership.
- API tests must prove that one account cannot access another account's learner profile by substituting an identifier.
- Persistence tests must prove that learner-owned records remain linked to the same profile after reload.
- Sync tests must prove that queued offline operations preserve profile scope.
