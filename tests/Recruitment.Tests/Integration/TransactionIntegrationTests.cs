using Microsoft.Extensions.DependencyInjection;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Dal;
using Recruitment.Domain.Exceptions;
using Recruitment.Domain.Models;

namespace Recruitment.Tests.Integration;

/// <summary>
/// Інтеграційні тести проти справжньої HiringDb (потрібен Docker).
/// Запуск лише unit/API-тестів: dotnet test --filter "Category!=Integration".
/// </summary>
[Collection(SqlServerCollection.Name)]
[Trait("Category", "Integration")]
public class TransactionIntegrationTests(SqlServerFixture db)
{
    [Fact]
    public async Task Special_characters_are_passed_as_parameters_and_do_not_break_sql()
    {
        await using var scope = db.CreateScope();
        var candidates = scope.ServiceProvider.GetRequiredService<ICandidateService>();

        var created = await candidates.CreateAsync(new CreateCandidateDto
        {
            Email = "conor.obrien@example.com",
            FullName = "Conor O'Brien",
            Source = "Website",
            Profile = new CandidateProfileInputDto { Headline = "x'); DROP TABLE dbo.Candidates; --", Currency = "EUR" }
        }, CancellationToken.None);

        var loaded = await candidates.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal("Conor O'Brien", loaded.FullName);
        Assert.Equal("x'); DROP TABLE dbo.Candidates; --", loaded.Profile!.Headline);
        Assert.True(await db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Candidates") > 1);
    }

    [Fact]
    public async Task Error_in_second_repository_rolls_back_changes_of_the_first()
    {
        // Заявка 4 (сценарій D seed) — Applied на вакансію 3.
        await using var scope = db.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<BusinessConflictException>(() => uow.ExecuteInTransactionAsync(async ct =>
        {
            // 1) ADO.NET-репозиторій: закриваємо вакансію 3
            Assert.True(await uow.Vacancies.CloseAsync(3, ct));
            // 2) Dapper-репозиторій: недопустимий перехід Applied -> Hired (THROW 50002)
            await uow.Applications.ChangeStatusAsync(4, ApplicationStatuses.Hired, "test", null, ct);
        }));

        Assert.True(await db.ScalarAsync<bool>("SELECT IsOpen FROM dbo.Vacancies WHERE Id = 3"));
        Assert.Equal("Applied", await db.ScalarAsync<string>("SELECT Status FROM dbo.Applications WHERE Id = 4"));
        Assert.False(uow.HasActiveTransaction);
    }

    [Fact]
    public async Task Hire_is_atomic_rolls_back_on_closed_vacancy_and_repeated_hire_is_409()
    {
        // Заявка 6 (сценарій F seed): Offer, офер Sent, вакансія 6.
        await db.ScalarAsync<int>("UPDATE dbo.Vacancies SET IsOpen = 0 WHERE Id = 6; SELECT 1");

        await using (var scope = db.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IApplicationService>();
            var conflict = await Assert.ThrowsAsync<BusinessConflictException>(() =>
                service.HireAsync(6, new HireDto(), CancellationToken.None));
            Assert.Equal("vacancy_closed", conflict.ErrorCode);
        }

        // Відкат: ні офер, ні заявка, ні історія не змінилися.
        Assert.Equal("Sent", await db.ScalarAsync<string>("SELECT Status FROM dbo.Offers WHERE ApplicationId = 6"));
        Assert.Equal("Offer", await db.ScalarAsync<string>("SELECT Status FROM dbo.Applications WHERE Id = 6"));
        Assert.Equal(0, await db.ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.ApplicationStageHistory WHERE ApplicationId = 6 AND ToStatus = N'Hired'"));

        await db.ScalarAsync<int>("UPDATE dbo.Vacancies SET IsOpen = 1 WHERE Id = 6; SELECT 1");

        await using (var scope = db.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IApplicationService>();
            var result = await service.HireAsync(6, new HireDto(), CancellationToken.None);
            Assert.Equal("Hired", result.Status);
        }

        Assert.Equal("Accepted", await db.ScalarAsync<string>("SELECT Status FROM dbo.Offers WHERE ApplicationId = 6"));
        Assert.False(await db.ScalarAsync<bool>("SELECT IsOpen FROM dbo.Vacancies WHERE Id = 6"));

        await using (var scope = db.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IApplicationService>();
            var repeated = await Assert.ThrowsAsync<BusinessConflictException>(() =>
                service.HireAsync(6, new HireDto(), CancellationToken.None));
            Assert.Equal("50002", repeated.ErrorCode);
        }
    }

    [Fact]
    public async Task Full_flow_hire_rejects_other_active_applications_on_the_vacancy()
    {
        // Вакансія 5 у seed без заявок: подаємо двох кандидатів і наймаємо одного.
        await using var scope = db.CreateScope();
        var candidates = scope.ServiceProvider.GetRequiredService<ICandidateService>();
        var applications = scope.ServiceProvider.GetRequiredService<IApplicationService>();

        var winner = await candidates.CreateAsync(new CreateCandidateDto { Email = "winner@example.com", FullName = "Winner", Source = "Event" }, default);
        var other = await candidates.CreateAsync(new CreateCandidateDto { Email = "other@example.com", FullName = "Other", Source = "Event" }, default);

        var winnerApp = await applications.CreateAsync(new CreateApplicationDto { CandidateId = winner.Id, VacancyId = 5 }, default);
        var otherApp = await applications.CreateAsync(new CreateApplicationDto { CandidateId = other.Id, VacancyId = 5 }, default);
        Assert.Equal("Clinical Systems Analyst", winnerApp.VacancyTitle); // знімок

        await applications.ChangeStatusAsync(winnerApp.Id, new ChangeStatusDto { Status = "Screening" }, default);
        await applications.ChangeStatusAsync(winnerApp.Id, new ChangeStatusDto { Status = "Interview" }, default);
        await applications.CreateOfferAsync(winnerApp.Id, new CreateOfferDto
        {
            Salary = 2500, Currency = "USD", StartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30))
        }, default);

        var result = await applications.HireAsync(winnerApp.Id, new HireDto(), default);

        Assert.Equal([otherApp.Id], result.AutoRejectedApplicationIds);
        var otherDetails = await applications.GetByIdAsync(otherApp.Id, default);
        Assert.Equal("Rejected", otherDetails.Status);
        Assert.Equal(2, otherDetails.History.Count);

        var winnerDetails = await applications.GetByIdAsync(winnerApp.Id, default);
        Assert.Equal("Hired", winnerDetails.Status);
        Assert.Equal(5, winnerDetails.History.Count); // Applied, Screening, Interview, Offer, Hired
        Assert.Equal("Accepted", winnerDetails.Offer!.Status);
    }

    [Fact]
    public async Task Duplicate_email_violating_unique_index_maps_to_conflict()
    {
        await using var scope = db.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Минаємо перевірку сервісу, щоб спрацював саме UNIQUE-індекс (2601).
        await Assert.ThrowsAsync<BusinessConflictException>(() => uow.Candidates.AddAsync(new Candidate
        {
            Email = "olena.kravets@example.com", FullName = "Duplicate", Source = "Website"
        }));
    }

    [Fact]
    public async Task Missing_application_status_change_maps_to_not_found()
    {
        await using var scope = db.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IApplicationService>();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ChangeStatusAsync(999_999, new ChangeStatusDto { Status = "Screening" }, default));
    }
}
