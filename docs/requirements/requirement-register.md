# Requirement Register — Initial Register

Approved baseline: product market Iran; initial course Mathematics Grade 7; student Android app; ASP.NET Core backend and MVC admin/teacher panels; SQL Server; Modular Monolith/Clean Architecture.

| ID | Requirement | Priority | Status |
|---|---|---|---|
| IDN-000001 | One independent student account per learner | Must | Approved |
| AUTH-000001 | Student registration/login by phone OTP | Must | Approved; decomposed in identity-auth-acceptance.md |
| DEV-000001 | Maximum two active devices per account | Must | Approved; decomposed in identity-auth-acceptance.md |
| COM-000001 | Course purchase with server-side payment verification | Must | Approved |
| CNT-000001 | Teacher submits content; admin approves publication | Must | Approved; decomposed in content-management-acceptance.md |
| ASM-000001 | Practice and exam attempts persist with versioned questions | Must | Approved |
| QNA-000001 | Private course-scoped student-to-teacher questions | Must | Approved |
| SYN-000001 | Offline-first sync preserves pending data and resolves conflicts by data type | Must | Approved |
| MED-000001 | Online media playback and PDF support | Must | Approved |
| MED-000002 | Protected offline media with target 180-day license | Must | Needs PoC |
| SEC-000001 | Admin MFA, least privilege, audit logs and security controls | Must | Approved |
| OPS-000001 | Independent Dev/Staging/Production environments and backup/restore | Must | Approved |
| UX-000001 | Persian RTL, responsive Android phone/tablet UX and accessibility | Must | Approved |
| REL-000001 | PR-gated CI and human approval for production release | Must | Approved |

Detailed decomposition and acceptance criteria are maintained per capability. Identity/session and content/catalog criteria have been decomposed. Other approved capabilities still require decomposition before their implementation.
