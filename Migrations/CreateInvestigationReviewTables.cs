using FluentMigrator;

namespace Sentinel.Migrations;

[Migration(3, "Create investigation, evidence, and review outcome tables")]
public sealed class CreateInvestigationReviewTables : Migration
{
    public override void Up()
    {
        Execute.Sql("""
            CREATE TABLE sentinel.investigation (
                id UUID PRIMARY KEY,
                reference TEXT NOT NULL,
                assigned_reviewer TEXT NOT NULL,
                status VARCHAR NOT NULL
                    CHECK (length(btrim(status)) > 0),
                opened_at TIMESTAMPTZ NOT NULL,
                alert_id UUID NULL
                    REFERENCES sentinel.alert(id)
            );
            """);

        Execute.Sql("""
            CREATE TABLE sentinel.evidence (
                id UUID PRIMARY KEY,
                evidence_type VARCHAR NOT NULL
                    CHECK (length(btrim(evidence_type)) > 0),
                description TEXT NOT NULL,
                source_reference TEXT NOT NULL,
                recorded_at TIMESTAMPTZ NOT NULL,
                investigation_id UUID NOT NULL
                    REFERENCES sentinel.investigation(id)
            );
            """);

        Execute.Sql("""
            CREATE TABLE sentinel.review_outcome (
                id UUID PRIMARY KEY,
                outcome_type VARCHAR NOT NULL
                    CHECK (length(btrim(outcome_type)) > 0),
                rationale TEXT NOT NULL,
                reviewer TEXT NOT NULL,
                decided_at TIMESTAMPTZ NOT NULL,
                investigation_id UUID NOT NULL
                    REFERENCES sentinel.investigation(id)
            );
            """);
    }

    public override void Down()
    {
        Delete.Table("review_outcome").InSchema("sentinel");
        Delete.Table("evidence").InSchema("sentinel");
        Delete.Table("investigation").InSchema("sentinel");
    }
}
