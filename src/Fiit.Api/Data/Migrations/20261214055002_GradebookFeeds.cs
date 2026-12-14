using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiit.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GradebookFeeds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gradebook_feeds",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    teacher_id = table.Column<int>(type: "integer", nullable: false),
                    subject_id = table.Column<int>(type: "integer", nullable: false),
                    semester_year = table.Column<int>(type: "integer", nullable: false),
                    semester_term = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gradebook_feeds", x => x.id);
                    table.ForeignKey(
                        name: "fk_gradebook_feeds_subjects_subject_id",
                        column: x => x.subject_id,
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gradebook_feeds_teachers_teacher_id",
                        column: x => x.teacher_id,
                        principalTable: "teachers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gradebook_feeds_subject_id",
                table: "gradebook_feeds",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "ix_gradebook_feeds_teacher_id_subject_id_semester_year_semeste",
                table: "gradebook_feeds",
                columns: new[] { "teacher_id", "subject_id", "semester_year", "semester_term" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gradebook_feeds_token",
                table: "gradebook_feeds",
                column: "token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gradebook_feeds");
        }
    }
}
