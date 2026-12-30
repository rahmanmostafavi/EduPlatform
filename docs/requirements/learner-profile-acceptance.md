# Student Account & Profile Acceptance Criteria

Status: engineering decomposition of the approved V1 identity baseline.
Scope: one independent student account per learner. Parent/guardian accounts and multiple learner profiles per account are explicitly out of V1 scope.

## Account and student profile

- **IDN-AC-001**: Each learner has one independent student account.
- **IDN-AC-002**: The student profile belongs to that student and is associated one-to-one with the student's account.
- **IDN-AC-003**: The student uses the same account to sign in, purchase courses, initiate/complete payment, access entitlements, and use learning features.
- **IDN-AC-004**: V1 does not provide a parent/guardian account that creates or switches between multiple learner profiles.
- **IDN-AC-005**: Student-owned operations derive the student identity from the authenticated account. A client-supplied account/student ID must not be trusted as the authorization boundary.

## Grade progression and continuity

- **IDN-AC-014**: When a student advances to a new school grade, the same student account remains the identity; grade progression must not create a replacement account or detach existing records.
- **IDN-AC-015**: Previous purchases, course entitlements, progress, lesson activity, practice/exam attempts, scores, and course-scoped Q&A remain accessible as historical records after grade progression, subject to their existing access and retention rules.
- **IDN-AC-016**: The student's current grade may be updated independently of the account identifier; historical records retain their original course/grade context.

## Student-owned records

- **IDN-AC-006**: Course purchases, payment references, and entitlements belong to the authenticated student account.
- **IDN-AC-007**: Course progress, lesson completion, bookmarks, and learning activity belong to the same student account.
- **IDN-AC-008**: Practice attempts, exam attempts, answers, scores, and result history belong to the same student account.
- **IDN-AC-009**: Course-scoped questions, answers, and teacher responses retain the authenticated student's identity.
- **IDN-AC-010**: Installing the app again and signing in to the same account restores server-held student data and learning history.
- **IDN-AC-011**: Offline data and pending synchronization operations retain the student account scope and cannot be attributed to another account.

## Account deletion and protected content

- **IDN-AC-012**: Before account deletion is finalized, clearly explain that protected educational content and offline downloads will become unusable after an offline device reconnects to the server and receives the revoked authorization.
- **IDN-AC-013**: A device that remains completely offline cannot be assumed to receive a revocation immediately; enforcement occurs when it reconnects and synchronizes authorization state.

## Implementation constraints

- Authentication identifies the student; no separate parent identity or profile-selection context is introduced in V1.
- Payment verification must be server-side. A client success screen or callback alone is not proof of payment.
- Course ownership/entitlement checks must use the authenticated student identity.
- Account-level session and two-device limits apply to the student's account.
- Parent-managed multi-profile functionality is not part of V1 and must not be added implicitly.

## Verification

- Unit tests must cover student identity and profile association if a separate one-to-one profile entity is introduced.
- API tests must prove that one student cannot access another student's purchases, progress, exams, or Q&A by substituting an identifier.
- Payment tests must prove that purchase and entitlement are granted only after server-side payment verification.
- Persistence and sync tests must prove that student-owned records remain scoped to the same account after reload and offline synchronization.
