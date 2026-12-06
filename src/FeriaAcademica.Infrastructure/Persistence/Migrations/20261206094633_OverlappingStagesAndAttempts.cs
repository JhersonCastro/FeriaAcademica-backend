using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FeriaAcademica.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OverlappingStagesAndAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attempt",
                table: "Artifacts",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // An artifact belongs to the attempt that was open when it was uploaded: one more than the times the work went back to draft
            // after a review (sent back, or reopened) before the upload.
            migrationBuilder.Sql(@"
UPDATE ""Artifacts"" a SET ""Attempt"" = 1 + (
    SELECT COUNT(*) FROM ""WorkHistory"" h
    WHERE h.""WorkId"" = a.""WorkId"" AND h.""NewStatus"" = 'Draft' AND h.""PreviousStatus"" IN ('InReview', 'RejectedDefinitively') AND h.""At"" < a.""UploadedAt"");");

            // 'Approved with changes' was stored as the review result 'Rejected'; it is now 'SentBack' (the decision itself is never stored).
            migrationBuilder.Sql(@"UPDATE ""ReviewQueue"" SET ""Result"" = 'SentBack' WHERE ""Result"" = 'Rejected';");

            // The new Event stage of existing fairs: the evaluation dates when the fair has them, otherwise unscheduled (a coordinator must set it).
            migrationBuilder.Sql(@"
INSERT INTO ""EventStages"" (""Id"", ""EventId"", ""Type"", ""Status"", ""StartDate"", ""EndDate"")
SELECT gen_random_uuid(), e.""Id"", 'Event', 'Scheduled', ev.""StartDate"", ev.""EndDate""
FROM ""Events"" e
LEFT JOIN ""EventStages"" ev ON ev.""EventId"" = e.""Id"" AND ev.""Type"" = 'Evaluation' AND ev.""Status"" <> 'Disabled'
WHERE NOT EXISTS (SELECT 1 FROM ""EventStages"" x WHERE x.""EventId"" = e.""Id"" AND x.""Type"" = 'Event');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DELETE FROM ""EventStages"" WHERE ""Type"" = 'Event';");
            migrationBuilder.Sql(@"UPDATE ""ReviewQueue"" SET ""Result"" = 'Rejected' WHERE ""Result"" = 'SentBack';");
            migrationBuilder.DropColumn(
                name: "Attempt",
                table: "Artifacts");
        }
    }
}
