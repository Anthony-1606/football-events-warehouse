# 0003. Lookup tables for StatsBomb catalogs

- **Status:** Accepted
- **Date:** 2026-12-07

## Context

StatsBomb writes every categorical value as an `{"id": ..., "name": ...}` pair: event `type`, `play_pattern`, `position`, and inside `pass` and `shot` the `height`, `body_part`, `type`, `outcome` and `technique`. We have to choose how many catalog tables to create. That depends on one fact the documentation does not state clearly: **is an id unique across categories, or does the same number mean different things in different places?**

We measured it instead of assuming. The `check-lookups` command (`LookupIdAudit` in Domain) reads every downloaded events file and reports, for each pair of categories, the ids that carry different names. Run on the 18 Champions League finals (65,634 events, 2004 to 2019):

| Category pairs | Result |
|---|---|
| `type`, `play_pattern`, `position` with each other | Conflicts, e.g. id 2 = "Ball Recovery" (type), "From Corner" (play pattern), "Right Back" (position) |
| `type` / `play_pattern` / `position` with pass and shot details | Conflicts, e.g. id 9 = "Clearance" (type), "Incomplete" (pass outcome) |
| The 9 pass and shot categories with each other | **No conflicts.** Shared ids keep the same name, e.g. 62 = "Free Kick" as both pass type and shot type, 40 = "Right Foot" as both pass and shot body part |

## Decision

- `core.EventType`, `core.PlayPattern` and `core.Position` each get their own table (`tinyint` keys), because their ids overlap.
- All pass and shot details share **one** table, `core.EventAttribute` (`smallint` key). Columns such as `core.Pass.OutcomeId` and `core.Shot.BodyPartId` reference it with foreign keys.
- Keys are StatsBomb's own ids (natural keys). Every match load agrees on them without a lookup step.
- The loader removes a duplicate only when the category, id and name all match. If future data gives one id two names, both rows reach staging and `etl.LoadMatch` rejects the match with a clear error (50002), instead of silently keeping one of the names.

## Alternatives considered

- **One table per category** (`PassHeight`, `PassOutcome`, `ShotOutcome`, ...). That means about 12 tables, 12 MERGEs and more joins, and it would store "Right Foot" twice. The data shows no need to separate them.
- **One generic `Lookup (Category, Id, Name)` table.** A foreign key to it would need a constant `Category` column on every fact row (or no foreign keys at all), which is awkward and wastes space.
- **Store names in the fact tables** (no catalogs). Simple to query, but it repeats long strings millions of times and makes a renamed value impossible to fix in one place.

## Consequences

- Four small catalog tables with real foreign keys, and simple joins (`JOIN core.EventAttribute a ON a.AttributeId = s.OutcomeId`).
- The evidence covers 18 matches. Phase 2 loads 1,265 matches: `check-lookups` must be re-run on the full download. If a conflict appears, the load fails loudly and this decision must be revisited.
- Catalogs of other event details (duel type, goalkeeper actions, ...) are not modeled yet. Phase 2 will decide whether they also fit `core.EventAttribute`.

## Follow-up (Phase 2, 2026-12-08)

`check-lookups` was re-run on the full download: 4,512,123 events from 1,265 matches, now also covering freeze-frame positions and dribble outcomes.

- **The decision holds.** Every pass, shot and dribble attribute category shares one consistent id space: no pair among them has an id with two names, so `core.EventAttribute` stays one table. `dribble.outcome` joins it (`8 = Complete`).
- As in Phase 1, the conflicts are only between attributes and the three catalogs that have their own tables, for example `position` and `type` (19 ids, `2 = Right Back | Ball Recovery`) and `play_pattern` and `position` (9 ids).
- The other event details (duel, goalkeeper, clearance, ...) are not modelled as catalogs. They are kept in `core.Event.ExtraJson` ([ADR 0005](0005-json-for-rare-event-attributes.md)).
