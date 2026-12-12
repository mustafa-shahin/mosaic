using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mosaic.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEncryptionState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "encryption_state",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    canary = table.Column<byte[]>(type: "bytea", nullable: false),
                    canary_key_id = table.Column<byte[]>(type: "bytea", nullable: false, computedColumnSql: "substring(canary from 2 for 8)", stored: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_encryption_state", x => x.id);
                    table.CheckConstraint("ck_encryption_state_canary_key_id_length", "octet_length(canary_key_id) = 8");
                    table.CheckConstraint("ck_encryption_state_single_row", "id = 1");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "encryption_state");
        }
    }
}
