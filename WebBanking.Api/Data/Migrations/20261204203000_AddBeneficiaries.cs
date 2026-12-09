using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace WebBanking.Api.Data.Migrations;

public partial class AddBeneficiaries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Beneficiaries",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                UserId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Beneficiaries", x => x.Id);
                table.ForeignKey(
                    name: "FK_Beneficiaries_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Beneficiaries_UserId",
            table: "Beneficiaries",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Beneficiaries_UserId_Iban",
            table: "Beneficiaries",
            columns: new[] { "UserId", "Iban" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "Beneficiaries");
    }
}
