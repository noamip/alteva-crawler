using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crawler.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPageFinalUrl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "final_url",
                table: "crawl_pages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "final_url_hash",
                table: "crawl_pages",
                type: "bytea",
                fixedLength: true,
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_crawl_pages_job_id_final_url_hash",
                table: "crawl_pages",
                columns: new[] { "job_id", "final_url_hash" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_crawl_pages_job_id_final_url_hash",
                table: "crawl_pages");

            migrationBuilder.DropColumn(
                name: "final_url",
                table: "crawl_pages");

            migrationBuilder.DropColumn(
                name: "final_url_hash",
                table: "crawl_pages");
        }
    }
}
