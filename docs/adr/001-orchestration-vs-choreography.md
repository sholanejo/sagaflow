# ADR-001: Orchestration-Based Sagas

**Status:** Accepted  
**Date:** 2026-01-25

## Context

Distributed transactions across microservices require either a central coordinator (orchestration) or event-driven reactions (choreography). Both have trade-offs.

## Decision

SagaFlow implements the **orchestration pattern** — a central `SagaOrchestrator` drives the saga forward, decides when to compensate, and persists the full timeline.

## Consequences

**Positive:**
- The entire saga flow is visible in one place (the `SagaDefinition`).
- Compensation order is deterministic and easily testable.
- Step execution timeline is persisted for debugging and auditing.
- Easy to add retry logic, timeouts, and circuit breakers per step.

**Negative:**
- The orchestrator is a single point of coordination (mitigated by persisting state — a new instance can pick up).
- Tighter coupling than choreography — the orchestrator must know about all steps.
- For very simple two-service flows, choreography may be lighter weight.
