IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE TABLE [Companies] (
        [Id] bigint NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Slug] nvarchar(100) NOT NULL,
        [Industry] nvarchar(100) NOT NULL DEFAULT N'IT',
        [WebsiteUrl] nvarchar(300) NULL,
        [CreatedAt] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(3) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Companies] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Companies_Slug] CHECK ([Slug] NOT LIKE N'% %')
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE TABLE [Skills] (
        [Id] bigint NOT NULL IDENTITY,
        [Name] nvarchar(80) NOT NULL,
        [Category] nvarchar(40) NOT NULL DEFAULT N'Technical',
        [CreatedAt] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_Skills] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Skills_Category] CHECK ([Category] IN (N'Technical', N'Tool', N'Language', N'Soft', N'Domain'))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE TABLE [CompanyProfiles] (
        [CompanyId] bigint NOT NULL,
        [About] nvarchar(2000) NULL,
        [FoundedYear] smallint NULL,
        [EmployeeCount] int NULL,
        [LogoUrl] nvarchar(300) NULL,
        [CreatedAt] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_CompanyProfiles] PRIMARY KEY ([CompanyId]),
        CONSTRAINT [CK_CompanyProfiles_Employees] CHECK ([EmployeeCount] IS NULL OR [EmployeeCount] > 0),
        CONSTRAINT [CK_CompanyProfiles_Founded] CHECK ([FoundedYear] IS NULL OR [FoundedYear] BETWEEN 1800 AND 2100),
        CONSTRAINT [FK_CompanyProfiles_Companies_CompanyId] FOREIGN KEY ([CompanyId]) REFERENCES [Companies] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE TABLE [Departments] (
        [Id] bigint NOT NULL IDENTITY,
        [CompanyId] bigint NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [CostCenter] nvarchar(20) NULL,
        [CreatedAt] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(3) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Departments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Departments_Companies_CompanyId] FOREIGN KEY ([CompanyId]) REFERENCES [Companies] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE TABLE [Vacancies] (
        [Id] bigint NOT NULL IDENTITY,
        [CompanyId] bigint NOT NULL,
        [DepartmentId] bigint NULL,
        [Title] nvarchar(200) NOT NULL,
        [Slug] nvarchar(150) NOT NULL,
        [Description] nvarchar(max) NULL,
        [EmploymentType] nvarchar(20) NOT NULL DEFAULT N'FullTime',
        [WorkMode] nvarchar(20) NOT NULL DEFAULT N'Hybrid',
        [SeniorityLevel] nvarchar(20) NOT NULL DEFAULT N'Middle',
        [City] nvarchar(100) NULL,
        [SalaryMin] decimal(18,2) NULL,
        [SalaryMax] decimal(18,2) NULL,
        [Currency] char(3) NOT NULL DEFAULT 'USD',
        [IsOpen] bit NOT NULL,
        [PublishedAt] datetime2(3) NULL,
        [CreatedAt] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2(3) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Vacancies] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Vacancies_Currency] CHECK ([Currency] IN (N'USD', N'EUR', N'UAH')),
        CONSTRAINT [CK_Vacancies_EmpType] CHECK ([EmploymentType] IN (N'FullTime', N'PartTime', N'Contract', N'Internship')),
        CONSTRAINT [CK_Vacancies_SalaryPositive] CHECK (([SalaryMin] IS NULL OR [SalaryMin] > 0) AND ([SalaryMax] IS NULL OR [SalaryMax] > 0)),
        CONSTRAINT [CK_Vacancies_SalaryRange] CHECK ([SalaryMin] IS NULL OR [SalaryMax] IS NULL OR [SalaryMin] <= [SalaryMax]),
        CONSTRAINT [CK_Vacancies_Seniority] CHECK ([SeniorityLevel] IN (N'Intern', N'Junior', N'Middle', N'Senior', N'Lead')),
        CONSTRAINT [CK_Vacancies_WorkMode] CHECK ([WorkMode] IN (N'Onsite', N'Hybrid', N'Remote')),
        CONSTRAINT [FK_Vacancies_Companies_CompanyId] FOREIGN KEY ([CompanyId]) REFERENCES [Companies] ([Id]),
        CONSTRAINT [FK_Vacancies_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE TABLE [VacancySkills] (
        [VacancyId] bigint NOT NULL,
        [SkillId] bigint NOT NULL,
        [RequiredLevel] nvarchar(20) NOT NULL DEFAULT N'Intermediate',
        [IsMandatory] bit NOT NULL DEFAULT CAST(1 AS bit),
        [AddedAt] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_VacancySkills] PRIMARY KEY ([VacancyId], [SkillId]),
        CONSTRAINT [CK_VacancySkills_Level] CHECK ([RequiredLevel] IN (N'Basic', N'Intermediate', N'Advanced', N'Expert')),
        CONSTRAINT [FK_VacancySkills_Skills_SkillId] FOREIGN KEY ([SkillId]) REFERENCES [Skills] ([Id]),
        CONSTRAINT [FK_VacancySkills_Vacancies_VacancyId] FOREIGN KEY ([VacancyId]) REFERENCES [Vacancies] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CreatedAt', N'Industry', N'Name', N'Slug', N'UpdatedAt', N'WebsiteUrl') AND [object_id] = OBJECT_ID(N'[Companies]'))
        SET IDENTITY_INSERT [Companies] ON;
    EXEC(N'INSERT INTO [Companies] ([Id], [CreatedAt], [Industry], [Name], [Slug], [UpdatedAt], [WebsiteUrl])
    VALUES (CAST(1 AS bigint), ''2026-01-01T00:00:00.000Z'', N''IT Outsourcing'', N''Softonix'', N''softonix'', NULL, N''https://softonix.example''),
    (CAST(2 AS bigint), ''2026-01-01T00:00:00.000Z'', N''HealthTech'', N''MedTech UA'', N''medtech-ua'', NULL, N''https://medtech.example''),
    (CAST(3 AS bigint), ''2026-01-01T00:00:00.000Z'', N''GreenTech'', N''GreenCity Tech'', N''greencity-tech'', NULL, N''https://greencity.example'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CreatedAt', N'Industry', N'Name', N'Slug', N'UpdatedAt', N'WebsiteUrl') AND [object_id] = OBJECT_ID(N'[Companies]'))
        SET IDENTITY_INSERT [Companies] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Category', N'CreatedAt', N'Name') AND [object_id] = OBJECT_ID(N'[Skills]'))
        SET IDENTITY_INSERT [Skills] ON;
    EXEC(N'INSERT INTO [Skills] ([Id], [Category], [CreatedAt], [Name])
    VALUES (CAST(1 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''C#''),
    (CAST(2 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''ASP.NET Core''),
    (CAST(3 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''Entity Framework''),
    (CAST(4 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''Dapper''),
    (CAST(5 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''SQL Server''),
    (CAST(6 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''MongoDB''),
    (CAST(7 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''React''),
    (CAST(8 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''TypeScript''),
    (CAST(9 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''Python''),
    (CAST(10 AS bigint), N''Technical'', ''2026-01-01T00:00:00.000Z'', N''Apache Spark''),
    (CAST(11 AS bigint), N''Tool'', ''2026-01-01T00:00:00.000Z'', N''Docker''),
    (CAST(12 AS bigint), N''Tool'', ''2026-01-01T00:00:00.000Z'', N''Kubernetes''),
    (CAST(13 AS bigint), N''Tool'', ''2026-01-01T00:00:00.000Z'', N''Azure DevOps''),
    (CAST(14 AS bigint), N''Tool'', ''2026-01-01T00:00:00.000Z'', N''Figma''),
    (CAST(15 AS bigint), N''Tool'', ''2026-01-01T00:00:00.000Z'', N''Playwright''),
    (CAST(16 AS bigint), N''Language'', ''2026-01-01T00:00:00.000Z'', N''English B2+''),
    (CAST(17 AS bigint), N''Soft'', ''2026-01-01T00:00:00.000Z'', N''Комунікація''),
    (CAST(18 AS bigint), N''Soft'', ''2026-01-01T00:00:00.000Z'', N''Менторство''),
    (CAST(19 AS bigint), N''Domain'', ''2026-01-01T00:00:00.000Z'', N''HL7 / FHIR''),
    (CAST(20 AS bigint), N''Domain'', ''2026-01-01T00:00:00.000Z'', N''GDPR'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Category', N'CreatedAt', N'Name') AND [object_id] = OBJECT_ID(N'[Skills]'))
        SET IDENTITY_INSERT [Skills] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'CompanyId', N'About', N'CreatedAt', N'EmployeeCount', N'FoundedYear', N'LogoUrl', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[CompanyProfiles]'))
        SET IDENTITY_INSERT [CompanyProfiles] ON;
    EXEC(N'INSERT INTO [CompanyProfiles] ([CompanyId], [About], [CreatedAt], [EmployeeCount], [FoundedYear], [LogoUrl], [UpdatedAt])
    VALUES (CAST(1 AS bigint), N''Продуктова та аутсорс-розробка на .NET і React. Офіси у Львові та Варшаві.'', ''2026-01-01T00:00:00.000Z'', 180, CAST(2014 AS smallint), N''/logos/softonix.svg'', NULL),
    (CAST(2 AS bigint), N''Інформаційні системи для клінік: EHR, лабораторні модулі, телемедицина.'', ''2026-01-01T00:00:00.000Z'', 95, CAST(2018 AS smallint), N''/logos/medtech.svg'', NULL),
    (CAST(3 AS bigint), N''Платформи моніторингу енергоспоживання для муніципалітетів.'', ''2026-01-01T00:00:00.000Z'', 40, CAST(2021 AS smallint), N''/logos/greencity.svg'', NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'CompanyId', N'About', N'CreatedAt', N'EmployeeCount', N'FoundedYear', N'LogoUrl', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[CompanyProfiles]'))
        SET IDENTITY_INSERT [CompanyProfiles] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CompanyId', N'CostCenter', N'CreatedAt', N'Name', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[Departments]'))
        SET IDENTITY_INSERT [Departments] ON;
    EXEC(N'INSERT INTO [Departments] ([Id], [CompanyId], [CostCenter], [CreatedAt], [Name], [UpdatedAt])
    VALUES (CAST(1 AS bigint), CAST(1 AS bigint), N''SX-BE'', ''2026-01-01T00:00:00.000Z'', N''Backend'', NULL),
    (CAST(2 AS bigint), CAST(1 AS bigint), N''SX-QA'', ''2026-01-01T00:00:00.000Z'', N''Quality'', NULL),
    (CAST(3 AS bigint), CAST(1 AS bigint), N''SX-DS'', ''2026-01-01T00:00:00.000Z'', N''Design'', NULL),
    (CAST(4 AS bigint), CAST(2 AS bigint), N''MT-DP'', ''2026-01-01T00:00:00.000Z'', N''Data Platform'', NULL),
    (CAST(5 AS bigint), CAST(2 AS bigint), N''MT-IM'', ''2026-01-01T00:00:00.000Z'', N''Implementation'', NULL),
    (CAST(6 AS bigint), CAST(3 AS bigint), N''GC-WB'', ''2026-01-01T00:00:00.000Z'', N''Web'', NULL),
    (CAST(7 AS bigint), CAST(3 AS bigint), N''GC-PL'', ''2026-01-01T00:00:00.000Z'', N''Platform'', NULL),
    (CAST(8 AS bigint), CAST(3 AS bigint), N''GC-HR'', ''2026-01-01T00:00:00.000Z'', N''People'', NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CompanyId', N'CostCenter', N'CreatedAt', N'Name', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[Departments]'))
        SET IDENTITY_INSERT [Departments] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Companies_Slug] ON [Companies] ([Slug]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Departments_CompanyId] ON [Departments] ([CompanyId]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Skills_Name] ON [Skills] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Vacancies_Company_Department] ON [Vacancies] ([CompanyId], [DepartmentId]) INCLUDE ([Title], [IsOpen]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Vacancies_DepartmentId] ON [Vacancies] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Vacancies_Feed] ON [Vacancies] ([PublishedAt] DESC) INCLUDE ([Title], [CompanyId], [City], [WorkMode], [SeniorityLevel], [SalaryMin], [SalaryMax], [Currency]) WHERE [IsOpen] = 1 AND [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Vacancies_Seniority_WorkMode] ON [Vacancies] ([SeniorityLevel], [WorkMode], [City]) WHERE [IsOpen] = 1 AND [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Vacancies_Slug] ON [Vacancies] ([Slug]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_VacancySkills_Skill_Level] ON [VacancySkills] ([SkillId], [RequiredLevel]) INCLUDE ([IsMandatory]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128142958_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128142958_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

