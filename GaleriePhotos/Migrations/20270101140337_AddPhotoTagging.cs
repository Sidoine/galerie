using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GaleriePhotos.Migrations
{
    /// <inheritdoc />
    public partial class AddPhotoTagging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Databases created from the historical migrations can still default the
            // nullable, unused Photos.GalleryId to 0, which prevents scan inserts.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM information_schema.columns
                        WHERE table_schema = current_schema() AND table_name = 'Photos'
                            AND column_name = 'GalleryId' AND is_nullable = 'YES'
                            AND column_default = '0'
                    ) THEN
                        ALTER TABLE "Photos" ALTER COLUMN "GalleryId" DROP DEFAULT;
                    END IF;
                END $$;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "TaggingRevision",
                table: "Photos",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "PhotoTaggingJobs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PhotoId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    PipelineVersion = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    AvailableAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoTaggingJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhotoTaggingJobs_Photos_PhotoId",
                        column: x => x.PhotoId,
                        principalTable: "Photos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PhotoTags",
                columns: table => new
                {
                    JobId = table.Column<long>(type: "bigint", nullable: false),
                    Label = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Score = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoTags", x => new { x.JobId, x.Label });
                    table.ForeignKey(
                        name: "FK_PhotoTags_PhotoTaggingJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "PhotoTaggingJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoTaggingJobs_LeaseId",
                table: "PhotoTaggingJobs",
                column: "LeaseId");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoTaggingJobs_PhotoId_Revision_PipelineVersion",
                table: "PhotoTaggingJobs",
                columns: new[] { "PhotoId", "Revision", "PipelineVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhotoTaggingJobs_PipelineVersion_AvailableAt",
                table: "PhotoTaggingJobs",
                columns: new[] { "PipelineVersion", "AvailableAt" },
                filter: "\"CompletedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhotoTags");

            migrationBuilder.DropTable(
                name: "PhotoTaggingJobs");

            migrationBuilder.DropColumn(
                name: "TaggingRevision",
                table: "Photos");
        }
    }
}
