/* ПРОЄКТ №1 — HiringDb: ручні перевірки (виконувати ПІСЛЯ schema.sql, procedures.sql, seed.sql).
   Винесено з seed.sql у Лаб. 02: перевірки [4]-[6] навмисно викликають помилки процедур
   (50002/50003/50013), що зупиняє автоматичне наповнення бази. seed.sql тепер лише наповнює дані. */

USE HiringDb;
GO

/* 
    ПЕРЕВІРКИ (ВИКОНАТИ ПІСЛЯ SEED) — відповідають розділу умови
    «Перед здачею перевірте себе»
    */

-- [1] Жодного FOREIGN KEY за межі цієї бази. У SQL Server такий FK створити
--     неможливо в принципі, тому запит показує лише внутрішні зв'язки.
SELECT  fk.name                      AS ForeignKey,
        OBJECT_NAME(fk.parent_object_id)     AS FromTable,
        OBJECT_NAME(fk.referenced_object_id) AS ToTable,
        fk.delete_referential_action_desc    AS OnDelete
FROM    sys.foreign_keys fk
ORDER   BY FromTable;
GO

-- [2] Усі три типи зв'язків присутні:
--     1:1  CandidateProfiles.CandidateId (PK = FK), Offers.ApplicationId (PK = FK)
--     1:N  ApplicationStageHistory.ApplicationId
--     M:N  Applications (CandidateId + VacancyId + власні поля)
SELECT  OBJECT_NAME(fk.parent_object_id) AS ChildTable,
        c.name                           AS ChildColumn,
        OBJECT_NAME(fk.referenced_object_id) AS ParentTable,
        CASE WHEN EXISTS (SELECT 1 FROM sys.index_columns ic
                          JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                          WHERE i.is_primary_key = 1 AND ic.object_id = fk.parent_object_id
                            AND ic.column_id = fkc.parent_column_id)
             THEN N'1:1 або частина M:N' ELSE N'1:N' END AS RelationshipHint
FROM    sys.foreign_keys fk
JOIN    sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
JOIN    sys.columns c ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id;
GO

-- [3] Перелік індексів із їх типом (фільтровані / унікальні / покриваючі).
SELECT  OBJECT_NAME(i.object_id) AS TableName,
        i.name                   AS IndexName,
        i.is_unique, i.has_filter, i.filter_definition
FROM    sys.indexes i
WHERE   i.object_id IN (OBJECT_ID(N'dbo.Candidates'), OBJECT_ID(N'dbo.Applications'),
                        OBJECT_ID(N'dbo.ApplicationStageHistory'), OBJECT_ID(N'dbo.Offers'),
                        OBJECT_ID(N'dbo.Vacancies'))
  AND   i.name IS NOT NULL
ORDER   BY TableName, IndexName;
GO

-- [4] >>> ГОЛОВНА ПЕРЕВІРКА УМОВИ <<<
--     Свідомо недопустимий перехід має завершитися КЕРОВАНОЮ ПОМИЛКОЮ,
--     а не виконати дію. Очікуємо помилку 50002.
BEGIN TRY
    DECLARE @justApplied BIGINT = (SELECT TOP 1 Id FROM dbo.Applications WHERE Status = N'Applied' ORDER BY Id);
    EXEC dbo.usp_Application_ChangeStatus @justApplied, N'Hired', N'tester', N'Спроба перестрибнути етапи';
    PRINT N'ПОМИЛКА ТЕСТУ: перехід Applied -> Hired пройшов, хоча не мав!';
END TRY
BEGIN CATCH
    PRINT CONCAT(N'OK, перехід відхилено. Код ', ERROR_NUMBER(), N': ', ERROR_MESSAGE());
END CATCH
GO

-- [5] Друга перевірка: найм без ПРИЙНЯТОГО офера. Очікуємо помилку 50003.
BEGIN TRY
    DECLARE @offerSent BIGINT = (SELECT TOP 1 a.Id FROM dbo.Applications a
                                 JOIN dbo.Offers o ON o.ApplicationId = a.Id
                                 WHERE a.Status = N'Offer' AND o.Status = N'Sent' ORDER BY a.Id);
    EXEC dbo.usp_Application_ChangeStatus @offerSent, N'Hired', N'tester', N'Спроба найняти без згоди кандидата';
    PRINT N'ПОМИЛКА ТЕСТУ: найм без прийнятого офера пройшов!';
END TRY
BEGIN CATCH
    PRINT CONCAT(N'OK, найм відхилено. Код ', ERROR_NUMBER(), N': ', ERROR_MESSAGE());
END CATCH
GO

-- [6] Третя перевірка: повторна заявка на ту саму вакансію. Очікуємо 50013.
BEGIN TRY
    DECLARE @c BIGINT = (SELECT Id FROM dbo.Candidates WHERE Email = N'olena.kravets@example.com');
    DECLARE @dup BIGINT;
    EXEC dbo.usp_Application_Create @CandidateId = @c, @VacancyId = 1, @ApplicationId = @dup OUTPUT;
    PRINT N'ПОМИЛКА ТЕСТУ: дубль заявки створено!';
END TRY
BEGIN CATCH
    PRINT CONCAT(N'OK, дубль відхилено. Код ', ERROR_NUMBER(), N': ', ERROR_MESSAGE());
END CATCH
GO

-- [7] CRUD-приклади, які не обгорнуті в процедури (для повноти CRUD).
--     READ з пагінацією через процедуру:
EXEC dbo.usp_Application_Search @Status = N'Rejected', @Page = 1, @PageSize = 10;
GO
--     READ агрегату (3 набори результатів):
DECLARE @first BIGINT = (SELECT MIN(Id) FROM dbo.Applications);
EXEC dbo.usp_Application_GetById @first;
GO
--     DELETE = м'яке видалення (рядок залишається, зникає з індексів і вюшки):
-- UPDATE dbo.Candidates SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = N'admin' WHERE Id = 8;
-- SELECT * FROM dbo.vw_ApplicationBoard WHERE CandidateId = 8;   -- порожньо

-- [8] Підсумок стану воронки.
SELECT Status, COUNT(*) AS Applications
FROM   dbo.Applications WHERE IsDeleted = 0
GROUP  BY Status ORDER BY Applications DESC;
GO
