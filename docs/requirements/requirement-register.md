# Requirement Register — Initial Register

Approved baseline: product market Iran; initial course Mathematics Grade 7; one independent student account per learner; student Android app; ASP.NET Core backend and MVC admin/teacher panels; SQL Server; Modular Monolith/Clean Architecture.

## V1 scope decisions

- Each learner has one independent account and one student profile associated with that account.
- Advancing school grades preserves the same account identity and historical purchases, entitlements, progress, assessments, and Q&A; historical records retain their original course/grade context.
- Parent/guardian accounts managing multiple learner profiles are **out of V1 scope**.
- The student uses the same account for sign-in, course purchase, payment initiation/verification, entitlements, learning progress, exams, questions, and other student operations.
- Do not introduce profile switching or a separate parent-to-learner ownership layer in V1.
- Student-owned records must be scoped to the authenticated student's account. Client-supplied student/account identifiers must not override the authenticated identity.

| ID | Requirement | Priority | Status |
|---|---|---|---|
| IDN-000001 | One independent student account and associated profile per learner | Must | Approved |
| AUTH-000001 | Student registration/login by phone OTP | Must | Approved; current API identity/session implementation is an initial slice; see identity-auth-acceptance.md |
| DEV-000001 | Maximum two active devices per student account | Must | Approved; decomposed in identity-auth-acceptance.md |
| COM-000001 | Course purchase with server-side payment verification; purchase and entitlement belong to the authenticated student account | Must | Approved |
| CNT-000001 | Teacher submits content; admin approves publication | Must | Approved; decomposed in content-management-acceptance.md |
| ASM-000001 | Practice and exam attempts persist with versioned questions and belong to the student account | Must | Approved |
| QNA-000001 | Private course-scoped student-to-teacher questions belong to the student account | Must | Approved |
| SYN-000001 | Offline-first sync preserves pending data and resolves conflicts by data type, scoped to the student account | Must | Approved |
| MED-000001 | Online media playback and PDF support | Must | Approved |
| MED-000002 | Protected offline media with target 180-day license | Must | Needs PoC |
| SEC-000001 | Admin MFA, least privilege, audit logs and security controls | Must | Approved; username/password, Google Authenticator TOTP, 10 recovery codes and 15-minute access tokens selected; role/delegation, bootstrap owner and key management remain open |
| OPS-000001 | Independent Dev/Staging/Production environments and backup/restore | Must | Approved |
| UX-000001 | Persian RTL, responsive Android phone/tablet UX and accessibility | Must | Approved |
| REL-000001 | PR-gated CI and human approval for production release | Must | Approved |

Detailed decomposition and acceptance criteria are maintained per capability. Identity/session, content/catalog, commerce/purchase, and administrator identity/provisioning criteria have been decomposed. Other approved capabilities still require decomposition before their implementation. See `commerce-purchase-acceptance.md` for COM-000001 and `admin-identity-provisioning-acceptance.md` for SEC-000001.

Implementation note: the current `StudentAccount` is the authenticated student identity. Profile attributes can be modeled as a one-to-one student profile associated with that account if/when required; they must not introduce a parent account or multiple learner profiles in V1. Purchases, payment records, entitlements, progress, exams, Q&A, and synchronization must be attributable to the same authenticated student account.
