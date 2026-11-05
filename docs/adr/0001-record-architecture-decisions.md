# 0001. Record architecture decisions

- **Status:** Accepted
- **Date:** 2026-11-02

## Context

This repository is built in phases and makes several non-obvious choices (SQL-first data access, load strategy, indexing). Without a written record, the reasons behind those choices get lost, and reviewers only see the result, not the trade-offs.

## Decision

Every non-obvious design decision is recorded as an Architecture Decision Record (ADR) in `docs/adr/NNNN-title.md`, numbered sequentially. Each ADR has four sections: **Context**, **Decision**, **Alternatives considered**, **Consequences**, and fits in about one page.

ADRs are immutable once accepted. If a decision changes, a new ADR supersedes the old one, and the old one is marked `Superseded by NNNN`.

## Alternatives considered

- **No written decisions.** Cheapest today, but the reasoning lives only in commit messages or memory.
- **A single design document.** Easy to start, but it becomes long, mixes current and outdated decisions, and is hard to review in a pull request.

## Consequences

- Small writing cost for each significant decision.
- Reviewers and future contributors can see why the system looks the way it does, including the options that were rejected.
- The ADR list doubles as a short tour of the architecture, linked from the README.
