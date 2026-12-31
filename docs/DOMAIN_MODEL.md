# Sentinel Domain Model

## Purpose

This document records Sentinel's six approved domain concepts and their proposed relationships. It provides shared terminology, not a database design.

## Core Domain Entities

1. **Risk Indicator** — A recorded signal or observation that may indicate a risk or compliance concern.
2. **Alert** — An item raised for attention based on an indicator or other relevant information.
3. **Investigation** — The review process used to examine an alert or concern.
4. **Evidence** — Information supporting or challenging an investigation.
5. **Review Outcome** — The conclusion of a review, including its rationale.
6. **Source System** — Identifies where information originated.

## Entity Responsibilities

- **Risk Indicator:** Represents an observed signal and identifies its type, description, date, and source.
- **Alert:** Represents an item requiring attention, with a reference, description, creation date, and status.
- **Investigation:** Represents review of an alert or concern, including its reviewer, status, and opening date.
- **Evidence:** Records information relevant to an investigation, including its type, description, source reference, and recorded date.
- **Review Outcome:** Records a review conclusion, its rationale, reviewer, and decision date.
- **Source System:** Identifies an information source by name and description.

## Relationships

The proposed associations are:

```text
Source System -> Risk Indicator -> Alert -> Investigation -> Evidence
                                                  |
                                                  -> Review Outcome
```

These are optional associations, not mandatory stages or one-to-one rules:

- A Risk Indicator does not automatically generate an Alert; an Alert may also be based on other relevant information.
- An Investigation may examine an Alert or another concern and does not have to originate from an Alert.
- Evidence may support or challenge an Investigation.
- A Review Outcome records a conclusion about a review.

The concepts remain independent. A relationship does not require every entity to exist or imply additional business rules.

## Minimum Information Requirements

These approved starting fields describe information to capture; they are not final database column definitions.

- **Risk Indicator:** ID; Indicator type; Description; Observed date; Source.
- **Alert:** ID; Alert reference; Description; Creation date; Status.
- **Investigation:** ID; Reference; Assigned reviewer; Status; Opened date.
- **Evidence:** ID; Evidence type; Description; Source reference; Recorded date.
- **Review Outcome:** ID; Outcome type; Rationale; Reviewer; Decision date.
- **Source System:** ID; Source name; Source description.

## Domain Boundaries and Exclusions

This model is limited to the six approved concepts, their initial information requirements, and the proposed optional relationships above. It does not define database columns, identifier formats, status or outcome values, mandatory lifecycles, automated alert-generation rules, or additional entities or business rules.
