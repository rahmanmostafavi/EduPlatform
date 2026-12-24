# Requirement Register — Initial Register

Approved baseline: product market Iran; initial course Mathematics Grade 7; parent/guardian account with multiple persistent learner profiles; student Android app; ASP.NET Core backend and MVC admin/teacher panels; SQL Server; Modular Monolith/Clean Architecture.

| ID | Requirement | Priority | Status |
|---|---|---|---|
| IDN-000001 | A parent/guardian account can own and manage multiple persistent learner profiles; each learner profile remains stable across grade progression | Must | Approved; decomposition in learner-profile-acceptance.md |
| AUTH-000001 | Account registration/login by phone OTP | Must | Approved; current API identity/session implementation is an initial slice; see identity-auth-acceptance.md |
| DEV-000001 | Maximum two active devices per account | Must | Approved; decomposed in identity-auth-acceptance.md |
| COM-000001 | Course purchase with server-side payment verification; learner entitlements and purchase history remain attributable to the selected learner profile | Must | Approved |
| CNT-000001 | Teacher submits content; admin approves publication | Must | Approved; decomposed in content-management-acceptance.md |
| ASM-000001 | Practice and exam attempts persist with versioned questions and are scoped to the learner profile | Must | Approved |
| QNA-000001 | Private course-scoped student-to-teacher questions, attributable to the learner profile | Must | Approved |
| SYN-000001 | Offline-first sync preserves pending data and resolves conflicts by data type | Must | Approved |
| MED-000001 | Online media playback and PDF support | Must | Approved |
| MED-000002 | Protected offline media with target 180-day license | Must | Needs PoC |
| SEC-000001 | Admin MFA, least privilege, audit logs and security controls | Must | Approved |
| OPS-000001 | Independent Dev/Staging/Production environments and backup/restore | Must | Approved |
| UX-000001 | Persian RTL, responsive Android phone/tablet UX and accessibility | Must | Approved |
| REL-000001 | PR-gated CI and human approval for production release | Must | Approved |

Detailed decomposition and acceptance criteria are maintained per capability. Identity/session and content/catalog criteria have been decomposed. Other approved capabilities still require decomposition before their implementation.

Implementation note: the current `StudentAccount` identity model is an initial OTP/session slice, not the final learner-profile model. Do not treat one login account as one learner, or attach learner-owned data directly to the account, when implementing purchases, progress, exams, Q&A, or offline synchronization.
