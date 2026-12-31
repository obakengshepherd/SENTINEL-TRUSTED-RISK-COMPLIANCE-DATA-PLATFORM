# Sentinel Core Database Model

## Purpose

This document describes the Product Owner-approved PostgreSQL model for the six domain concepts in [DOMAIN_MODEL.md](./DOMAIN_MODEL.md). It documents tables, fields, keys, and relationships; it is not a migration or final implementation specification.

## Schema and database standards

- Database: PostgreSQL; all six tables belong to the existing `sentinel` schema.
- Each `id` is a UUID primary key.
- Timestamp fields use `TIMESTAMPTZ`.
- Descriptive fields use `TEXT`.
- Status and type fields use `VARCHAR NOT NULL` with a non-empty check, for example `CHECK (length(btrim(status)) > 0)`. No status or type values are prescribed.
- Foreign keys enforce referential integrity. All listed foreign keys are required except `alert.risk_indicator_id` and `investigation.alert_id`, which are nullable.
- Other listed fields are required (`NOT NULL`). No PostgreSQL enums are introduced.

## Core tables and responsibilities

### `sentinel.source_system`

Identifies where information originated.

| Column | Type | Constraints |
|---|---|---|
| `id` | UUID | Primary key, not null |
| `source_name` | TEXT | Not null |
| `source_description` | TEXT | Not null |

### `sentinel.risk_indicator`

Records a signal or observation that may indicate a risk or compliance concern.

| Column | Type | Constraints |
|---|---|---|
| `id` | UUID | Primary key, not null |
| `indicator_type` | VARCHAR | Not null; non-empty check |
| `description` | TEXT | Not null |
| `observed_at` | TIMESTAMPTZ | Not null |
| `source_system_id` | UUID | Not null; foreign key to `sentinel.source_system(id)` |

### `sentinel.alert`

Represents an item raised for attention.

| Column | Type | Constraints |
|---|---|---|
| `id` | UUID | Primary key, not null |
| `alert_reference` | TEXT | Not null |
| `description` | TEXT | Not null |
| `created_at` | TIMESTAMPTZ | Not null |
| `status` | VARCHAR | Not null; non-empty check |
| `risk_indicator_id` | UUID | Nullable; foreign key to `sentinel.risk_indicator(id)` when present |

### `sentinel.investigation`

Represents review of an alert or another concern.

| Column | Type | Constraints |
|---|---|---|
| `id` | UUID | Primary key, not null |
| `reference` | TEXT | Not null |
| `assigned_reviewer` | TEXT | Not null |
| `status` | VARCHAR | Not null; non-empty check |
| `opened_at` | TIMESTAMPTZ | Not null |
| `alert_id` | UUID | Nullable; foreign key to `sentinel.alert(id)` when present |

### `sentinel.evidence`

Records information supporting or challenging an investigation.

| Column | Type | Constraints |
|---|---|---|
| `id` | UUID | Primary key, not null |
| `evidence_type` | VARCHAR | Not null; non-empty check |
| `description` | TEXT | Not null |
| `source_reference` | TEXT | Not null |
| `recorded_at` | TIMESTAMPTZ | Not null |
| `investigation_id` | UUID | Not null; foreign key to `sentinel.investigation(id)` |

### `sentinel.review_outcome`

Records a review conclusion and its rationale.

| Column | Type | Constraints |
|---|---|---|
| `id` | UUID | Primary key, not null |
| `outcome_type` | VARCHAR | Not null; non-empty check |
| `rationale` | TEXT | Not null |
| `reviewer` | TEXT | Not null |
| `decided_at` | TIMESTAMPTZ | Not null |
| `investigation_id` | UUID | Not null; foreign key to `sentinel.investigation(id)` |

## Relationships

- One Source System can have many Risk Indicators; each Risk Indicator references one required Source System.
- One Risk Indicator can inform multiple Alerts. An Alert may have no Risk Indicator; `alert.risk_indicator_id` is nullable.
- One Alert can relate to multiple Investigations. An Investigation may have no Alert; `investigation.alert_id` is nullable.
- One Investigation can have multiple Evidence records and multiple Review Outcome records. Each of those records references one required Investigation.

These are the approved cardinalities and optional links. They do not impose automated alert generation or require an Investigation to originate from an Alert.

## Alignment and limits

The six tables correspond to the six independent concepts in [DOMAIN_MODEL.md](./DOMAIN_MODEL.md), and their fields reflect that document's minimum information requirements. The database types and constraints above do not define allowed status, indicator-type, evidence-type, or outcome-type values. No additional entities, tables, PostgreSQL enums, or business rules are introduced. The existing FluentMigrator setup is the migration mechanism; this document does not create or modify migrations or database objects.
