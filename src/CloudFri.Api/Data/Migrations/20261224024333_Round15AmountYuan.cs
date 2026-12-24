using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudFri.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Round15AmountYuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 金额口径由万元改为元：存量数据统一 ×10000（GcfxParses.TotalAmount 本来就是元，不动）
            migrationBuilder.Sql("UPDATE Projects SET SubmitAmount = SubmitAmount * 10000, ApprovedAmount = ApprovedAmount * 10000, ReviewSubmitAmount = ReviewSubmitAmount * 10000, Fee = Fee * 10000");
            migrationBuilder.Sql("UPDATE Contracts SET Amount = Amount * 10000");
            migrationBuilder.Sql("UPDATE Receipts SET Amount = Amount * 10000");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Projects SET SubmitAmount = SubmitAmount / 10000, ApprovedAmount = ApprovedAmount / 10000, ReviewSubmitAmount = ReviewSubmitAmount / 10000, Fee = Fee / 10000");
            migrationBuilder.Sql("UPDATE Contracts SET Amount = Amount / 10000");
            migrationBuilder.Sql("UPDATE Receipts SET Amount = Amount / 10000");
        }
    }
}
