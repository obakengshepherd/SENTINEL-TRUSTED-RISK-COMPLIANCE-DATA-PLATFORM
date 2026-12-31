using FluentMigrator;

namespace Sentinel.Migrations;

[Migration(2, "Create source system, risk indicator, and alert tables")]
public sealed class CreateIngestionTables : Migration
{
    public override void Up()
    {
        Execute.Sql("""
            CREATE TABLE sentinel.source_system (
                id UUID PRIMARY KEY,
                source_name TEXT NOT NULL,
                source_description TEXT NOT NULL
            );
            """);

        Execute.Sql("""
            CREATE TABLE sentinel.risk_indicator (
                id UUID PRIMARY KEY,
                indicator_type VARCHAR NOT NULL
                    CHECK (length(btrim(indicator_type)) > 0),
                description TEXT NOT NULL,
                observed_at TIMESTAMPTZ NOT NULL,
                source_system_id UUID NOT NULL
                    REFERENCES sentinel.source_system(id)
            );
            """);

        Execute.Sql("""
            CREATE TABLE sentinel.alert (
                id UUID PRIMARY KEY,
                alert_reference TEXT NOT NULL,
                description TEXT NOT NULL,
                created_at TIMESTAMPTZ NOT NULL,
                status VARCHAR NOT NULL
                    CHECK (length(btrim(status)) > 0),
                risk_indicator_id UUID NULL
                    REFERENCES sentinel.risk_indicator(id)
            );
            """);
    }

    public override void Down()
    {
        Delete.Table("alert").InSchema("sentinel");
        Delete.Table("risk_indicator").InSchema("sentinel");
        Delete.Table("source_system").InSchema("sentinel");
    }
}
