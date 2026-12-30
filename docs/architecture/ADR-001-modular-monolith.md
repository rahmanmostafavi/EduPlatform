# ADR-001: Modular Monolith with Clean Architecture

- **Status:** Accepted
- **Decision:** Implement the backend as a Modular Monolith using Clean Architecture and DDD boundaries.
- **Rationale:** Keep domain boundaries explicit while avoiding premature microservice complexity for V1.
- **Constraints:** Modules communicate through defined contracts/domain events; cross-module direct table/repository access and cyclic dependencies are prohibited.
- **Consequences:** Module boundaries and dependency rules must be tested as part of CI.
