using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCoreSessionCheckoutIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_InvoiceId",
                table: "PaymentTransactions");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_InvoiceId_TransactionNo",
                table: "PaymentTransactions",
                columns: new[] { "InvoiceId", "TransactionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_CoreSessionId_CoreCheckout",
                table: "Invoices",
                column: "CoreSessionId",
                unique: true,
                filter: "\"Purpose\" = 'CORE_SESSION_CHECKOUT' AND \"CoreSessionId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_InvoiceId_TransactionNo",
                table: "PaymentTransactions");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_CoreSessionId_CoreCheckout",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_InvoiceId",
                table: "PaymentTransactions",
                column: "InvoiceId");
        }
    }
}
