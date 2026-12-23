using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortfolioApi.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectContentFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Additive only: new nullable columns, and two array columns defaulting to empty.
            // Nothing is dropped or renamed, so the contact endpoint is unaffected.
            migrationBuilder.AddColumn<string>(name: "SummaryAr", table: "projects", type: "character varying(600)", maxLength: 600, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AltText", table: "projects", type: "character varying(300)", maxLength: 300, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AltTextAr", table: "projects", type: "character varying(300)", maxLength: 300, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AriaLabel", table: "projects", type: "character varying(200)", maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AriaLabelAr", table: "projects", type: "character varying(200)", maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<string>(name: "PreviewUrl", table: "projects", type: "character varying(500)", maxLength: 500, nullable: true);
            migrationBuilder.AddColumn<string[]>(name: "FeaturesEn", table: "projects", type: "text[]", nullable: false, defaultValue: new string[0]);
            migrationBuilder.AddColumn<string[]>(name: "FeaturesAr", table: "projects", type: "text[]", nullable: false, defaultValue: new string[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "SummaryAr", table: "projects");
            migrationBuilder.DropColumn(name: "AltText", table: "projects");
            migrationBuilder.DropColumn(name: "AltTextAr", table: "projects");
            migrationBuilder.DropColumn(name: "AriaLabel", table: "projects");
            migrationBuilder.DropColumn(name: "AriaLabelAr", table: "projects");
            migrationBuilder.DropColumn(name: "PreviewUrl", table: "projects");
            migrationBuilder.DropColumn(name: "FeaturesEn", table: "projects");
            migrationBuilder.DropColumn(name: "FeaturesAr", table: "projects");
        }
    }
}
