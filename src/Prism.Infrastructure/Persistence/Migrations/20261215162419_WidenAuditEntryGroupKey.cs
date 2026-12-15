using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Prism.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class WidenAuditEntryGroupKey : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "group_key",
            table: "audit_entry",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(40)",
            oldMaxLength: 40,
            oldNullable: true);
    }

    /// <summary>
    /// One-way: audit rows are append-only, so once a group key longer than 40 characters is written (an Open AR read naming an insurer) the column cannot be
    /// narrowed again and the rows cannot be changed to fit. Reverting fails here, before anything is touched.
    /// </summary>
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException(
            "WidenAuditEntryGroupKey is one-way: audit_entry rows are append-only and their group_key may now exceed 40 characters, so the column cannot be narrowed back.");
}
