# ADR-006: EF Core Migration Authoring Without a Model Snapshot

- Status: Accepted
- Date: 2026-12-27
- Scope: Backend persistence migrations

## Context

The current `EduPlatform.Infrastructure` persistence project contains EF Core migration classes discovered through explicit `[DbContext]` and `[Migration]` attributes. The repository currently has no `EduPlatformDbContextModelSnapshot` (or another EF Core model snapshot), and the Infrastructure project does not reference `Microsoft.EntityFrameworkCore.Design`.

The existing migrations are therefore maintained as explicit migration classes rather than being safely scaffolded from a checked-in model snapshot. Runtime migration discovery and application are covered by the SQL Server integration suite, but that does not make ordinary migration scaffolding safe.

Without a model snapshot, a future developer must not assume that `dotnet ef migrations add` will calculate a minimal delta from the current database model. Introducing EF scaffolding without first establishing a correct baseline could generate a migration that attempts to recreate existing tables or otherwise diverges from the deployed schema.

## Decision

Until a reviewed model snapshot and an explicit scaffolding workflow are introduced:

1. Do not run or merge output from `dotnet ef migrations add` for this DbContext.
2. Add schema changes through explicit migration classes in `Persistence/Migrations`, following the existing attribute-based discovery convention.
3. Every schema change must update the corresponding EF entity configuration and include a migration with both `Up` and `Down`.
4. Migration identifiers must be unique and sort in the intended application order.
5. SQL Server integration tests must apply the complete migration chain to a clean database and re-apply it after a full rollback. Changes affecting constraints or persisted data must also include focused persistence and failure-path assertions.
6. Never edit a migration that may already have been applied to a shared or deployed database; add a forward corrective migration instead.

## Future transition to scaffolded migrations

Before adopting EF Core migration scaffolding:

- Add the matching EF Core Design tooling version as a deliberate dependency.
- Generate and review a complete model snapshot representing the current model and migration baseline.
- Verify that the snapshot matches the schema produced by the existing migration chain on SQL Server.
- Demonstrate that a no-op scaffold produces no schema operations.
- Document the approved command and ensure CI detects unintended snapshot/migration drift.

The transition must be a separate reviewed change. Do not create a speculative or partial snapshot as part of an unrelated feature.

## Consequences

- Current explicit migrations remain usable and testable without introducing a potentially destructive scaffolding workflow.
- Migration authoring requires careful manual alignment between EF configuration and SQL operations.
- A future move to scaffolded migrations remains possible, but requires a dedicated baseline and validation task.
