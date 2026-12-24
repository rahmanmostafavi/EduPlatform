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
- API health endpoints implemented as operational scaffolding.
- Student-account domain lifecycle and application ports for account persistence and OTP workflows introduced.
- API integration tests and domain unit tests added to the solution.
- CI is configured to restore, build, and test the full solution; the latest execution needs confirmation.

Product implementation remains in progress. OTP delivery, persistence, authentication/session management, and other production capabilities are not yet implemented. DRM offline licensing (target 180 days), capacity targets, and disaster-recovery objectives remain subject to proof-of-concept or operational testing.
