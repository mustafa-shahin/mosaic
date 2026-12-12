using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mosaic.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MakeSshKeySecretUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ssh_keys_private_key_secret_id",
                table: "ssh_keys");

            migrationBuilder.CreateIndex(
                name: "ix_ssh_keys_private_key_secret_id",
                table: "ssh_keys",
                column: "private_key_secret_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ssh_keys_private_key_secret_id",
                table: "ssh_keys");

            migrationBuilder.CreateIndex(
                name: "ix_ssh_keys_private_key_secret_id",
                table: "ssh_keys",
                column: "private_key_secret_id");
        }
    }
}
