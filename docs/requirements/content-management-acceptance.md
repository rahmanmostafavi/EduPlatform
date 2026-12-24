# Content Management & Course Catalog — Acceptance Criteria

Status: engineering decomposition of approved CNT-000001 and the V1 course baseline.
Scope: teacher-authored course structure, administrative publication review, and the student-facing published catalog. This document is a reconstructed engineering specification, not a verbatim recovery of historical AC-001..AC-995 material.

## 1. Core terminology and boundaries

- A **course** is a sellable/assignable learning product for a specific subject and school grade.
- A **course version** is an immutable snapshot of the structure and learning content approved for publication. Changes to a published course create a new draft version; they do not silently mutate the version already used by enrolled students or historical attempts.
- A **section** groups lessons within a course version.
- A **lesson** is an ordered learning unit. V1 lesson content may include text, a video asset reference, and a PDF asset reference. Asset delivery and protection are governed by MED-000001/MED-000002 and their separate acceptance criteria.
- A **teacher** owns and edits only courses assigned to them. An administrator reviews submissions and controls publication.
- Student-facing catalog APIs expose published, currently available versions only. Draft, submitted, rejected, and archived content must never leak through student endpoints.

## 2. Course authoring and ownership

- **CNT-AC-001**: A course has a stable identifier, title, subject, grade, description, lifecycle state, owner teacher identifier, and creation/update timestamps.
- **CNT-AC-002**: Course title and subject are required; title and description enforce documented maximum lengths at both application and persistence boundaries.
- **CNT-AC-003**: A course is associated with one or more supported grade levels only where the product rules explicitly permit it; V1 Mathematics course is associated with Grade 7.
- **CNT-AC-004**: A teacher can list and access only courses for which that teacher has an explicit ownership or assignment grant.
- **CNT-AC-005**: A teacher cannot change course ownership, administrative approval state, publication timestamps, or publication version through ordinary authoring commands.
- **CNT-AC-006**: A teacher can create and edit a draft course and its sections/lessons.
- **CNT-AC-007**: Section and lesson ordering is explicit and deterministic; duplicate order positions within the same parent are rejected or resolved by a single documented reorder operation.
- **CNT-AC-008**: A lesson must belong to a section in the same course version; cross-course references are rejected.
- **CNT-AC-009**: A draft may be saved incrementally, but it cannot be submitted while required course metadata or required lesson content is missing.
- **CNT-AC-010**: All authoring writes validate the caller's role and resource-level permission on the server; hiding UI controls is not authorization.

## 3. Submission and administrative review

- **CNT-AC-011**: A teacher can submit a complete draft for review. The transition is Draft -> Submitted and records actor and timestamp.
- **CNT-AC-012**: A submitted version is read-only to the submitting teacher until the administrator requests changes or rejects it.
- **CNT-AC-013**: An authorized administrator can approve a submitted version. Approval records reviewer identity, timestamp, and the exact version reviewed.
- **CNT-AC-014**: Approval publishes the reviewed version atomically; students must never observe a partially published course structure.
- **CNT-AC-015**: An administrator can reject a submission with a mandatory reason visible to the teacher.
- **CNT-AC-016**: An administrator can request changes with actionable review notes; the teacher receives an editable revision without losing prior review history.
- **CNT-AC-017**: Only Submitted versions can be approved, rejected, or returned for changes. Invalid lifecycle transitions are rejected and audited.
- **CNT-AC-018**: A reviewer cannot approve a version that changed after submission; optimistic concurrency/version checks prevent approval of unreviewed edits.
- **CNT-AC-019**: Administrative review actions are audit-recorded with actor, target, action, timestamp, and reason where applicable. Secrets and protected media bytes are excluded from audit payloads.

## 4. Versioning and publication lifecycle

- **CNT-AC-020**: The lifecycle states are Draft, Submitted, Published, Rejected, and Archived; transitions are explicitly enforced in the domain/application layer.
- **CNT-AC-021**: Editing a Published course creates a new Draft version. The currently published version remains available until a replacement version is approved and published.
- **CNT-AC-022**: Publishing a replacement version is atomic and retains the prior published version for existing purchases, learning progress, and assessment history according to their own version-pinning rules.
- **CNT-AC-023**: Published version content and ordering are immutable. Corrections require a new version and a new review.
- **CNT-AC-024**: Archiving prevents new catalog discovery and new purchases, but does not erase ownership, historical progress, or records required for financial/legal audit.
- **CNT-AC-025**: Every version has a stable identifier and monotonically increasing version number within its course.
- **CNT-AC-026**: Concurrent edits use optimistic concurrency. A stale update receives a conflict response and cannot overwrite newer work.

## 5. Student catalog and discovery

- **CAT-AC-001**: The student catalog returns only Published, non-archived courses available for discovery.
- **CAT-AC-002**: A catalog item includes stable course/version identifiers, title, subject, grade, short description, teacher display name, cover reference when present, and current price when commerce configuration is available.
- **CAT-AC-003**: The catalog supports filtering by grade and subject; V1 must support Mathematics Grade 7.
- **CAT-AC-004**: Search matches course title and teacher display name using normalized Persian/Arabic character handling and case-insensitive Latin matching.
- **CAT-AC-005**: Catalog results have deterministic sorting and bounded pagination; clients cannot request unbounded result sets.
- **CAT-AC-006**: Catalog detail exposes only the currently published version and public preview metadata; private teacher notes, review notes, draft data, internal asset paths, and student-specific data are excluded.
- **CAT-AC-007**: An unpublished or archived course is indistinguishable from a nonexistent course to an unauthenticated student catalog caller unless a separate authorized management endpoint is used.
- **CAT-AC-008**: Catalog responses do not imply purchase entitlement. Ownership, payment verification, and playback authorization are separate server-side checks.

## 6. API and security requirements

- **API-CNT-001**: Management endpoints require authenticated teacher or administrator identities and enforce role plus resource-level authorization.
- **API-CNT-002**: Student catalog endpoints expose published catalog data only; draft or review endpoints are never reused for student clients.
- **API-CNT-003**: Request DTOs are allow-listed; server-controlled fields such as owner, lifecycle state, version number, reviewer, and publication time cannot be mass-assigned.
- **API-CNT-004**: Validation failures return consistent field-level validation responses; missing resources return 404; unauthorized access returns 403 or a privacy-preserving 404 according to the endpoint's disclosure policy; concurrency conflicts return 409.
- **API-CNT-005**: Mutating commands are cancellation-aware and transactional where a lifecycle transition spans multiple records.
- **API-CNT-006**: All list/detail endpoints enforce bounded response sizes and do not expose database entities directly.
- **API-CNT-007**: Management and publication actions are audit logged. Student catalog reads may use aggregate operational telemetry but must not log unnecessary personal data.

## 7. Persistence and quality

- **DATA-CNT-001**: Content tables use a dedicated `content` schema and explicit foreign keys/indexes.
- **DATA-CNT-002**: Course/version/section/lesson relationships enforce referential integrity and cascade behavior is explicitly chosen; deleting a published version by cascade is prohibited.
- **DATA-CNT-003**: Unique constraints prevent duplicate version numbers per course and duplicate section/lesson order positions within their parent.
- **DATA-CNT-004**: Persistence supports optimistic concurrency for mutable drafts and review transitions.
- **QA-CNT-001**: Domain tests cover all allowed and forbidden lifecycle transitions.
- **QA-CNT-002**: Application/API tests prove teacher isolation, admin-only review, and student-only published catalog visibility.
- **QA-CNT-003**: Persistence model tests verify schema, foreign keys, unique indexes, and concurrency configuration.
- **QA-CNT-004**: Integration tests verify publication atomicity and that a new draft cannot alter the currently published version.
- **QA-CNT-005**: Tests include Persian text search normalization and deterministic pagination.
- **QA-CNT-006**: CI builds and tests all affected backend projects on every change.

## 8. Explicit dependencies and exclusions

- Teacher/admin account provisioning, role assignment, and MFA are prerequisites for production management authorization; these are not assumed to exist merely because content entities are implemented.
- Course pricing, checkout, payment-provider callbacks, refunds, teacher revenue share, and entitlement issuance belong to COM-000001 and require their own acceptance criteria.
- Video transcoding, streaming, PDF delivery, offline DRM, license renewal, and download revocation belong to MED-000001/MED-000002 and require a separate media design/PoC. Content records store asset references, not media bytes.
- Exams, question banks, attempts, scoring, and historical question versioning belong to ASM-000001 and require a separate assessment specification.
- Course-scoped student/teacher conversations belong to QNA-000001 and require a separate messaging specification.
- Offline synchronization and conflict resolution belong to SYN-000001 and require a separate sync protocol specification.

## 9. V1 acceptance gate

The content/catalog slice is not considered complete until:
1. A teacher-authorized draft can be created and edited with ordered sections and lessons.
2. A complete draft can be submitted and becomes read-only for the teacher.
3. An authorized administrator can approve or reject with audit history.
4. Publication is atomic and version-pinned; a new draft cannot mutate the active published version.
5. Student catalog/search/filter/detail APIs return only eligible published courses.
6. Automated tests prove ownership isolation, lifecycle rules, concurrency, publication integrity, and student visibility boundaries.
7. The Grade 7 Mathematics course can be represented without hard-coded UI-only data.
