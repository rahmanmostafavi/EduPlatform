# EduPlatform

Commercial online learning platform for the Iranian market. V1 begins with Mathematics Grade 7.

## Approved baseline
- Student Android app: Flutter/Dart
- Backend: ASP.NET Core / C# with Modular Monolith and Clean Architecture
- Database: SQL Server
- Admin and teacher portals: ASP.NET Core MVC
- Repository: private monorepo

## Documentation
Project documentation and the approved requirements baseline are maintained under `docs/`.

## Implementation status
- .NET 10 backend solution and Clean Architecture project boundaries established.
- Student-account lifecycle, registration orchestration, OTP resend for pending accounts, and phone verification use cases implemented.
- EF Core SQL Server DbContext, repository, unique phone index, and initial schema migration added.
- OTP engine has secure random code generation, SHA-256 code hashing in process memory, three-minute expiry, five-attempt cap, replay prevention, and 60-second resend cooldown.
- HTTP routes for registration and phone verification are mapped and rate-limited per IP; routes fail closed with 503 until SQL Server and an SMS delivery adapter are configured.
- Flutter student app scaffold created with Persian-first RTL home UI for V1 Mathematics Grade 7; widget smoke test added.
- Backend and Flutter CI workflows are configured; execution of the latest commits remains unverified.

The OTP engine is single-process development groundwork only. A production SMS delivery adapter, distributed OTP storage/rate limits, session/authentication, mobile API integration, and operational deployment remain pending. DRM offline licensing (target 180 days), capacity targets, and disaster-recovery objectives remain subject to proof-of-concept or operational testing.
