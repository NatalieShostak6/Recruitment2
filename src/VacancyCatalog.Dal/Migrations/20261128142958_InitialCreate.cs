using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace VacancyCatalog.Dal.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Companies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Industry = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, defaultValue: "IT"),
                    WebsiteUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.Id);
                    table.CheckConstraint("CK_Companies_Slug", "[Slug] NOT LIKE N'% %'");
                });

            migrationBuilder.CreateTable(
                name: "Skills",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false, defaultValue: "Technical"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Skills", x => x.Id);
                    table.CheckConstraint("CK_Skills_Category", "[Category] IN (N'Technical', N'Tool', N'Language', N'Soft', N'Domain')");
                });

            migrationBuilder.CreateTable(
                name: "CompanyProfiles",
                columns: table => new
                {
                    CompanyId = table.Column<long>(type: "bigint", nullable: false),
                    About = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    FoundedYear = table.Column<short>(type: "smallint", nullable: true),
                    EmployeeCount = table.Column<int>(type: "int", nullable: true),
                    LogoUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyProfiles", x => x.CompanyId);
                    table.CheckConstraint("CK_CompanyProfiles_Employees", "[EmployeeCount] IS NULL OR [EmployeeCount] > 0");
                    table.CheckConstraint("CK_CompanyProfiles_Founded", "[FoundedYear] IS NULL OR [FoundedYear] BETWEEN 1800 AND 2100");
                    table.ForeignKey(
                        name: "FK_CompanyProfiles_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CostCenter = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Departments_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Vacancies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<long>(type: "bigint", nullable: false),
                    DepartmentId = table.Column<long>(type: "bigint", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    EmploymentType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "FullTime"),
                    WorkMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Hybrid"),
                    SeniorityLevel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Middle"),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SalaryMin = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    SalaryMax = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, maxLength: 3, nullable: false, defaultValue: "USD"),
                    IsOpen = table.Column<bool>(type: "bit", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vacancies", x => x.Id);
                    table.CheckConstraint("CK_Vacancies_Currency", "[Currency] IN (N'USD', N'EUR', N'UAH')");
                    table.CheckConstraint("CK_Vacancies_EmpType", "[EmploymentType] IN (N'FullTime', N'PartTime', N'Contract', N'Internship')");
                    table.CheckConstraint("CK_Vacancies_SalaryPositive", "([SalaryMin] IS NULL OR [SalaryMin] > 0) AND ([SalaryMax] IS NULL OR [SalaryMax] > 0)");
                    table.CheckConstraint("CK_Vacancies_SalaryRange", "[SalaryMin] IS NULL OR [SalaryMax] IS NULL OR [SalaryMin] <= [SalaryMax]");
                    table.CheckConstraint("CK_Vacancies_Seniority", "[SeniorityLevel] IN (N'Intern', N'Junior', N'Middle', N'Senior', N'Lead')");
                    table.CheckConstraint("CK_Vacancies_WorkMode", "[WorkMode] IN (N'Onsite', N'Hybrid', N'Remote')");
                    table.ForeignKey(
                        name: "FK_Vacancies_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vacancies_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "VacancySkills",
                columns: table => new
                {
                    VacancyId = table.Column<long>(type: "bigint", nullable: false),
                    SkillId = table.Column<long>(type: "bigint", nullable: false),
                    RequiredLevel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Intermediate"),
                    IsMandatory = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    AddedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VacancySkills", x => new { x.VacancyId, x.SkillId });
                    table.CheckConstraint("CK_VacancySkills_Level", "[RequiredLevel] IN (N'Basic', N'Intermediate', N'Advanced', N'Expert')");
                    table.ForeignKey(
                        name: "FK_VacancySkills_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_VacancySkills_Vacancies_VacancyId",
                        column: x => x.VacancyId,
                        principalTable: "Vacancies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Companies",
                columns: new[] { "Id", "CreatedAt", "Industry", "Name", "Slug", "UpdatedAt", "WebsiteUrl" },
                values: new object[,]
                {
                    { 1L, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "IT Outsourcing", "Softonix", "softonix", null, "https://softonix.example" },
                    { 2L, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "HealthTech", "MedTech UA", "medtech-ua", null, "https://medtech.example" },
                    { 3L, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "GreenTech", "GreenCity Tech", "greencity-tech", null, "https://greencity.example" }
                });

            migrationBuilder.InsertData(
                table: "Skills",
                columns: new[] { "Id", "Category", "CreatedAt", "Name" },
                values: new object[,]
                {
                    { 1L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "C#" },
                    { 2L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "ASP.NET Core" },
                    { 3L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Entity Framework" },
                    { 4L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Dapper" },
                    { 5L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "SQL Server" },
                    { 6L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "MongoDB" },
                    { 7L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "React" },
                    { 8L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "TypeScript" },
                    { 9L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Python" },
                    { 10L, "Technical", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Apache Spark" },
                    { 11L, "Tool", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Docker" },
                    { 12L, "Tool", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Kubernetes" },
                    { 13L, "Tool", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Azure DevOps" },
                    { 14L, "Tool", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Figma" },
                    { 15L, "Tool", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Playwright" },
                    { 16L, "Language", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "English B2+" },
                    { 17L, "Soft", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Комунікація" },
                    { 18L, "Soft", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Менторство" },
                    { 19L, "Domain", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "HL7 / FHIR" },
                    { 20L, "Domain", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "GDPR" }
                });

            migrationBuilder.InsertData(
                table: "CompanyProfiles",
                columns: new[] { "CompanyId", "About", "CreatedAt", "EmployeeCount", "FoundedYear", "LogoUrl", "UpdatedAt" },
                values: new object[,]
                {
                    { 1L, "Продуктова та аутсорс-розробка на .NET і React. Офіси у Львові та Варшаві.", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), 180, (short)2014, "/logos/softonix.svg", null },
                    { 2L, "Інформаційні системи для клінік: EHR, лабораторні модулі, телемедицина.", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), 95, (short)2018, "/logos/medtech.svg", null },
                    { 3L, "Платформи моніторингу енергоспоживання для муніципалітетів.", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), 40, (short)2021, "/logos/greencity.svg", null }
                });

            migrationBuilder.InsertData(
                table: "Departments",
                columns: new[] { "Id", "CompanyId", "CostCenter", "CreatedAt", "Name", "UpdatedAt" },
                values: new object[,]
                {
                    { 1L, 1L, "SX-BE", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Backend", null },
                    { 2L, 1L, "SX-QA", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quality", null },
                    { 3L, 1L, "SX-DS", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Design", null },
                    { 4L, 2L, "MT-DP", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Data Platform", null },
                    { 5L, 2L, "MT-IM", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Implementation", null },
                    { 6L, 3L, "GC-WB", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Web", null },
                    { 7L, 3L, "GC-PL", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Platform", null },
                    { 8L, 3L, "GC-HR", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "People", null }
                });

            migrationBuilder.CreateIndex(
                name: "UX_Companies_Slug",
                table: "Companies",
                column: "Slug",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_CompanyId",
                table: "Departments",
                column: "CompanyId",
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "UX_Skills_Name",
                table: "Skills",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_Company_Department",
                table: "Vacancies",
                columns: new[] { "CompanyId", "DepartmentId" },
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "Title", "IsOpen" });

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_DepartmentId",
                table: "Vacancies",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_Feed",
                table: "Vacancies",
                column: "PublishedAt",
                descending: new bool[0],
                filter: "[IsOpen] = 1 AND [IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "Title", "CompanyId", "City", "WorkMode", "SeniorityLevel", "SalaryMin", "SalaryMax", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_Seniority_WorkMode",
                table: "Vacancies",
                columns: new[] { "SeniorityLevel", "WorkMode", "City" },
                filter: "[IsOpen] = 1 AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "UX_Vacancies_Slug",
                table: "Vacancies",
                column: "Slug",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_VacancySkills_Skill_Level",
                table: "VacancySkills",
                columns: new[] { "SkillId", "RequiredLevel" })
                .Annotation("SqlServer:Include", new[] { "IsMandatory" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompanyProfiles");

            migrationBuilder.DropTable(
                name: "VacancySkills");

            migrationBuilder.DropTable(
                name: "Skills");

            migrationBuilder.DropTable(
                name: "Vacancies");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.DropTable(
                name: "Companies");
        }
    }
}
