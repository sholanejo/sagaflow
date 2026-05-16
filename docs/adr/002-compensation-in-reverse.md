# ADR-002: Compensation in Reverse Order

**Status:** Accepted  
**Date:** 2026-01-25

## Context

When a saga step fails, completed steps must be undone. The question is: in what order?

## Decision

Compensations run in **reverse order** of successful execution. If steps A → B → C ran and C fails, we compensate B then A.

This mirrors how database rollbacks work — the most recent change is undone first. It also ensures that dependencies between steps are unwound correctly (e.g., you release inventory before refunding payment, because the refund may depend on knowing the inventory was released).

## Consequences

**Positive:**
- Natural unwinding of dependencies.
- Predictable and easy to reason about.
- Matches developer intuition from DB transactions.

**Negative:**
- Some compensations may be independent and could run in parallel (not supported yet, but possible future enhancement).
