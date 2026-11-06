using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudFri.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Round11Departments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Sort = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MemberDepartments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MemberId = table.Column<int>(type: "int", nullable: false),
                    DepartmentId = table.Column<int>(type: "int", nullable: false),
                    IsPrimary = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemberDepartments", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_Name",
                table: "Departments",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MemberDepartments_MemberId_DepartmentId",
                table: "MemberDepartments",
                columns: new[] { "MemberId", "DepartmentId" },
                unique: true);

            // 存量回填：成员旧 Department 字符串 → 部门表（按名称序生成 Sort），并给每名成员建一条主部门关联，然后才删旧列
            migrationBuilder.Sql(
                "INSERT INTO `Departments` (`Name`, `Sort`, `IsActive`, `CreatedAt`) " +
                "SELECT t.Department, (SELECT COUNT(*) FROM (SELECT DISTINCT Department FROM `Members` WHERE Department IS NOT NULL AND Department <> '') u WHERE u.Department <= t.Department), 1, NOW() " +
                "FROM (SELECT DISTINCT Department FROM `Members` WHERE Department IS NOT NULL AND Department <> '') t;");
            migrationBuilder.Sql(
                "INSERT INTO `MemberDepartments` (`MemberId`, `DepartmentId`, `IsPrimary`) " +
                "SELECT m.Id, d.Id, 1 FROM `Members` m JOIN `Departments` d ON d.`Name` = m.Department " +
                "WHERE m.Department IS NOT NULL AND m.Department <> '';");

            migrationBuilder.DropColumn(
                name: "Department",
                table: "Members");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Department",
                table: "Members",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            // 回滚回填：主部门名写回旧字符串列
            migrationBuilder.Sql(
                "UPDATE `Members` m JOIN `MemberDepartments` md ON md.MemberId = m.Id AND md.IsPrimary = 1 " +
                "JOIN `Departments` d ON d.Id = md.DepartmentId SET m.Department = d.`Name`;");

            migrationBuilder.DropTable(
                name: "MemberDepartments");

            migrationBuilder.DropTable(
                name: "Departments");
        }
    }
}
