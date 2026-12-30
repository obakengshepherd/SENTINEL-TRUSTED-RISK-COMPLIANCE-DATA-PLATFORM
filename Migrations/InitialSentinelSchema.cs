using FluentMigrator;

namespace Sentinel.Migrations;

[Migration(1, "Create the initial Sentinel schema")]
public sealed class InitialSentinelSchema : Migration
{
    public override void Up()
    {
        Create.Schema("sentinel");
    }

    public override void Down()
    {
        Delete.Schema("sentinel");
    }
}
