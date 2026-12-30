# Sentinel — Trusted Risk & Compliance Data Platform

## Purpose and users

Sentinel is a Product Owner-approved platform within the Financial Intelligence Ecosystem for bringing relevant risk and compliance information together and making it more trustworthy and useful for review. It is intended for financial crime, compliance and risk analysts, their managers, and oversight and audit teams.

## Problem and intended value

Risk and compliance work can depend on information spread across teams and systems, with inconsistent quality and limited context. Sentinel aims to reduce time spent reconciling information, help teams focus reviews on relevant risk, and make decisions easier to explain and evidence.

## Capabilities and scope

Sentinel is intended to:

- Bring relevant risk and compliance information together for review.
- Highlight data-quality issues and provide context for risk indicators.
- Help users identify, prioritize, and investigate items that may need attention.
- Record review outcomes, rationale, and supporting evidence.
- Provide oversight views of review activity and outcomes.

The scope is decision support for risk and compliance review: trusted information, risk visibility, investigation support, and review traceability. Accountable people make decisions. Sentinel is not an autonomous authority for consequential decisions or a general-purpose financial transaction-processing platform. Regulatory obligations, data sources, workflows, and decision rights remain to be confirmed.

## Technical direction

**The technology stack and architecture below are proposals awaiting Product Owner approval.** A proportionate starting point is:

- ASP.NET Core on .NET 10 LTS with server-rendered Razor Pages.
- PostgreSQL for structured operational information and review history.
- One modular-monolith application, with internal responsibilities for data intake, review, evidence, and oversight.
- Local development using the .NET SDK and PostgreSQL in Docker Compose, with synthetic demonstration data.
- Unit and integration tests using .NET tooling, plus Playwright for key browser workflows.

This keeps the first version to one application and one relational store. Microservices, message brokers, and cloud infrastructure are not justified by the current scope.

## High-level architecture and flow

```text
Approved source data
        |
        v
Import and validation -> Sentinel application -> Analyst and oversight views
                              |
                              v
                   PostgreSQL and evidence references
```

Approved source information is checked for completeness, format, and basic consistency. Validation issues are shown to users; accepted information is presented with its source and freshness context. Analysts investigate and record outcomes, rationale, and evidence. Authorized oversight users review activity and outcomes. Use synthetic data for demonstrations until real sources and permitted handling are approved.

## Data, security, and audit

Store structured information, validation results, review outcomes, and evidence references in the recommended relational store. Preserve source provenance, relevant timestamps, and material change history. The production evidence-storage mechanism, retention, deletion, and integrity requirements remain undecided.

Plan for organization-approved single sign-on and least-privilege, role-based access. Record the actor and time for material review and data changes. Application-level append-only audit history supports traceability, but **does not by itself provide tamper-resistant audit storage** or prevent privileged tampering. Production controls for audit integrity, encryption, data classification, privacy, retention, and incident response require approval.

## Exclusions and limitations

This proposal does not define detailed schemas or API contracts, production integrations, regulatory filing, cloud hosting, or autonomous risk decisions. Sentinel can support review and evidence but does not itself establish regulatory compliance. Production availability, recovery, and operating requirements have not been set.

## Current status and decisions

The product definition and scope were approved by the Product Owner in Phase 1, Step 1. The technical stack and architecture above are proposals awaiting Product Owner approval.

Product Owner approval is needed for the technical direction; initial data sources and import method; user roles, decision rights, and identity provider; data classification, evidence formats, retention and audit-integrity requirements; production hosting and operational needs; and first-release workflows and oversight measures.

No application, database, schema, or infrastructure has been implemented.
