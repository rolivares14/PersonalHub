# PersonalHub — Codex Implementation Handoff (v2)

**Purpose:** Operational handoff for implementing PersonalHub locally with Codex and Visual Studio.  
**Status:** User approved the proposed architecture and authorized implementation. This is a development specification, **not** proof of completed tests or a formally audited architecture evidence registry.  
**Scope:** Windows-first, local-first PersonalHub v1.0. No cloud services required.

## Start here

1. Read the repository-root `AGENTS.md`, if present, and `docs/PERSONALHUB_ARCHITECTURE.md`, if present. These remain project guidance; this file adds implementation sequencing, acceptance tests, and visual references. If they conflict, preserve data-integrity and security invariants, surface the discrepancy, and ask before making a breaking architectural change.
2. Examine the current repository. **Do not recreate or overwrite** an existing solution, application, test project, or edited file without checking what is present.
3. Confirm the local Windows/.NET/WinUI toolchain and whether builds and Windows UI execution are supported in the active environment. Clearly report unexecuted checks.
4. Begin with the smallest working vertical slice: launchable WinUI 3 shell, persistent workspace settings, SQLite initialization, and one verified end-to-end operation. Build incrementally.
5. For every change, identify filenames, record test results, and preserve user-owned data. No speculative migrations or destructive refactors.

## Product goal

PersonalHub is a single-user, local-first Windows productivity suite integrating:
- **Knowledge Vault:** rich text, notes, PDFs with annotations, immutable versions, attachments, organization, search, import/export.
- **Projects & Coding Journal:** projects, nested tasks, dependencies, milestones, journal entries, read-only local Git activity and reconciliation.
- **Finance Manager:** user-friendly income/expense/transfer flows backed by a balanced double-entry ledger; payroll estimates, budgets, savings, bills, debt, investments, reporting.
- **Shared shell and services:** dashboard, tabs, Ctrl+K universal command/search, reminders, notifications, background jobs, security, backups, diagnostics, settings, import/export.

## Technology & repository rules

- C# + **.NET 10**, **WinUI 3** / Windows App SDK, SQLite, EF Core, selective direct SQL and FTS5.
- **Modular monolith** with enforceable assembly boundaries. Give each business module its own domain/application/persistence responsibilities. Shared infrastructure never takes ownership of Finance, Projects, or Vault business rules.
- SQLite is authoritative. Use one coordinated writable workspace owner; multiple app windows use the same owner. Other processes must not bypass the exclusion mechanism.
- UUIDv7 stable IDs for persisted records. Maintain revision metadata and expected-revision checks for mutable records.
- Prefer clear interfaces and separation of concerns. Add dependency/architecture tests to prevent direct cross-module table writes and cyclic references.
- No required account, cloud, analytics upload or telemetry. Privacy-first local diagnostics with redaction and correlation IDs.
- Use NuGet package versions compatible with the actual Windows build environment; validate rather than assuming package availability.

## Non-negotiable invariants

1. **Finance:** every ledger transaction balances; no duplicate financial effect on retry, restore, import, or reconciliation; transfer and principal repayment are not income/expense. Actuals are distinct from projections. Use fixed-point accounting with explicit currency and rounding policy.
2. **Persistence:** validate, stage, hash-check, and durably publish immutable files **before** committing their active SQLite references. Commit domain changes + transactional outbox events in one SQLite transaction; reconcile crash states and safe orphan cleanup.
3. **Security:** authorized access only; optional app lock and full encrypted workspace; no unlocked key exposure during restricted lock state. Unattended access requires explicit limited grant. Key rotation must be checkpointed and verified before retiring old keys.
4. **Backups:** encrypted independently recoverable snapshots; never claim a local fallback on the same device protects against device loss. Verify manifests/assets and protect references while backup operations run. Restore non-destructively with identity and conflict checks.
5. **Concurrency:** reject stale expected-revision saves; preserve unsaved drafts, never silently overwrite committed data.
6. **Async work:** stable operation identity and scoped idempotency keys; rejected/conflict/committed/pending/unknown results; reconcile unknown outcomes before retrying. Events are at-least-once, consumers must be idempotent.
7. **Derived data:** FTS5 indexes and reporting caches are rebuildable and revision-aware. Never use stale caches to authorize financial or security-critical actions.
8. **Privacy:** cached previews, indexing, notifications, imports and exports enforce current authorization and workspace-lock policies.

## User-facing design reference

Images are under `design/reference-images/`:
- `personalhub-dashboard.png`
- `personalhub-knowledge-vault.png`
- `personalhub-projects-journal.png`
- `personalhub-finance-manager.png`
- `personalhub-ui-overview.png`

**Important:** These are *concept mockups*, not pixel-accurate requirements, actual app screenshots, verified user data, or finalized assets. Names, dates, metrics, and amounts in images are illustrative; **do not seed them as genuine financial or personal records**. Some text rendering in the image may be imperfect. Build accessible native WinUI 3 controls, responsive layouts, consistent navigation, and meaningful empty/loading/error/locked states. The dark charcoal + warm copper/orange palette is a reference; support user-selectable themes. Maintain keyboard support, scaling, contrast, focus and reduced-motion preferences. The pre-existing project's theme or design assets take precedence where explicitly approved.

## Suggested solution boundaries (names provisional)

- `PersonalHub.App`: WinUI composition root, navigation, windows, UI shell, view models.
- `PersonalHub.Contracts`: stable cross-module behavioral contracts and IDs.
- `PersonalHub.Core`: shared primitives that do not reference feature modules.
- `PersonalHub.Infrastructure`: SQLite, file storage, outbox, background scheduler, encryption adapters, backup mechanics.
- `PersonalHub.Modules.KnowledgeVault`: Vault-owned domain/application/persistence.
- `PersonalHub.Modules.Projects`: Projects and Journal domain/application/persistence.
- `PersonalHub.Modules.Finance`: Finance domain/application/persistence.
- `PersonalHub.Tests.Unit`, `PersonalHub.Tests.Integration`, `PersonalHub.Tests.Architecture`, optional Windows UI tests.

Avoid over-splitting assemblies before a working vertical slice. Module boundaries and dependency direction matter more than exact assembly names.

## Implementation sequence and stage acceptance

### Phase 1 — Application foundation
- Inspect repository and confirm solution/toolchain.
- Bootstrap or extend a working WinUI 3 .NET 10 app, compile and run where Windows UI is available.
- Main shell: sidebar for Dashboard, Knowledge Vault, Projects, Finance; top search/command affordance; tabs/navigation history groundwork; settings and status.
- Workspace creation/opening, single writable owner, SQLite initialization, schema/version tracking, migrations with recoverability.
- Typed settings, local structured logs and privacy filters, core contracts, result taxonomy, revision primitive, durable operation identity.
- Basic unit/integration/architecture tests.
**Done when:** app launches on supported Windows host; a workspace opens/reopens without losing saved settings; a competing owner is rejected; tests for basic persistence and architecture boundaries pass.

### Phase 2 — Knowledge Vault
- Structured rich-text model and immutable document versions; safe autosave and draft recovery.
- Managed content-addressed attachments, reference tracking and conservative cleanup.
- PDF storage and portable annotations; organization, links, named snapshots and Recently Deleted (30-day default).
- FTS5 indexing with per-partition freshness and privacy; import/export.
**Done when:** document saves produce immutable revisions, interrupted saves never activate missing assets, stale saves preserve drafts, search can rebuild, and protected references survive cleanup.

### Phase 3 — Projects & Coding Journal
- Projects, nested tasks (depth 3 default/configurable), custom statuses, dependency validation, milestones and scheduling suggestions.
- Journal history and read-only Git ingestion with baseline, periodic reconcile, dedup across branches and optional explicit commit-task association.
- Derived combined activity feed and planned tests for conflict/failure scenarios.
**Done when:** invalid dependency cycles are rejected; repeated Git scans do not duplicate commits; task changes have revision checks.

### Phase 4 — Finance Manager
- Start with immutable posting identities, accounts, balanced double-entry ledger, transfers, account reconciliation, corrections/reversals, strict idempotency.
- Then payroll rule profiles and forecasts distinct from actual paychecks, budgets, category splits, savings allocations, scheduled bills, debt and payment matching.
- Then investment holdings/lots/price observations and revision-aware reporting.
**Done when:** integration tests prove balanced postings, no duplicate effect from retries/imports/restores, and account balances reconcile correctly. The module must not silently initiate real-world money transfers.

### Phase 5 — Shared-service integration
- Durable jobs, transactional outbox consumption, notifications/reminders, global command/search, import/export workflows, consistent freshness UI.
- Optional lock/encrypted workspace and limited unattended key access; independently encrypted backups, independent destination delivery, verification and non-destructive restore.
- Durable cross-module workflows and versioned event-upcasting/recovery.
**Done when:** crash/retry and privacy tests pass and backups can be independently restored on a test workspace.

### Phase 6 — Release hardening
- Windows installer/update/upgrade compatibility, accessibility, performance, corruption/crash/restore tests, privacy and threat review, documented recovery objectives.
- No unresolved Critical or High incidents for release, with the approved exception policy for noncritical items.
**Done when:** defined v1.0 acceptance tests pass and the release gate is explicitly evaluated. Do not confuse an approved design with passing implementation tests.

## Baseline defaults

- Backup: daily independently stored encrypted copies; 24-hour **target** RPO; initial 2-hour reference-workspace **benchmark** RTO; integrity checks after each backup; monthly non-destructive isolated restoration test.
- When independent storage is unavailable: bounded encrypted local fallback, durable transfer retry, verified promotion after independent delivery; accurate risk warnings.
- Retention: Recently Deleted 30 days by default; historical version/snapshot policies independently configured; reference-aware cleanup.
- Error handling: impact-based Critical / High / Medium / Low / Informational, with correlation, isolation, auditing, recovery, release blocking for unresolved Critical/High.
- Performance: risk-based p95 targets to verify on defined Windows SSD + 16GB RAM fixture: warm startup <=2s, cold <=5s, navigation <=200ms, search <=300ms, common note open/save <=500ms, Finance dashboard <=1s, standard reports <=2s. These are proposed targets, not verified measurements.

## Design review / architecture documentation obligations

For every significant new contract or persistent schema, document:
- Owner, inputs/outputs, authorization, expected revision, idempotency and failure outcomes.
- Transaction boundary; outbox/events; retry and recovery checkpoints; version compatibility.
- Requirement IDs and planned test cases, with critical invariants highlighted.
- ADR for any material change to approved design, plus alternative/rationale and migration impact.

The long-term goal is an authoritative `PersonalHub Architecture v1.0.0` baseline with individually versioned requirements, ADRs, contracts, risks and test plans. Existing consolidated design decisions are approved for implementation, but exhaustive traceability and formal testing evidence are still a work product, **not completed proof**.

## Scope exclusions for v1.0

No required cloud account, cross-device synchronization, collaboration server, mobile app, automatic bank sync, autonomous money movement, plugin marketplace, mandatory external AI, or portable/no-install distribution. Keep boundaries future-ready without implementing deferred features now.

## Codex first-task prompt

> Read AGENTS.md, docs/PERSONALHUB_ARCHITECTURE.md (if present), and docs/CODEX_IMPLEMENTATION_HANDOFF_V2.md. Inspect the existing project before making edits. Begin Phase 1: establish or adapt the .NET 10 WinUI 3 solution, application shell, module boundaries, local workspace settings and SQLite initialization, plus the smallest useful tests. Use design/reference-images only as UI inspiration. Do not seed sample finances as real data, do not overwrite existing files blindly, and report changed file paths and tests executed versus not executed.
