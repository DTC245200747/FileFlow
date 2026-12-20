using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FileFlow.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FileFlowDbContext))]
[Migration("20261220120000_UniqueJobResultPerJob")]
public sealed class UniqueJobResultPerJob : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_JobResults_JobId", table: "JobResults");
        migrationBuilder.CreateIndex(name: "IX_JobResults_JobId", table: "JobResults", column: "JobId", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_JobResults_JobId", table: "JobResults");
        migrationBuilder.CreateIndex(name: "IX_JobResults_JobId", table: "JobResults", column: "JobId");
    }
}
