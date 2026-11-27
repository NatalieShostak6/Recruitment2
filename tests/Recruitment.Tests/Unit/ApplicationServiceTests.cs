using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Domain.Exceptions;
using Recruitment.Domain.Models;
using Recruitment.Tests.Support;

namespace Recruitment.Tests.Unit;

public class ApplicationServiceTests
{
    private readonly FakeUnitOfWork _uow = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
    private readonly ApplicationService _service;

    public ApplicationServiceTests()
    {
        _service = new ApplicationService(_uow, TestMapper.Create(), NullLogger<ApplicationService>.Instance, _time);
    }

    private static readonly JobApplication OfferStageApplication = new()
    {
        Id = 6, CandidateId = 60, VacancyId = 600, Status = ApplicationStatuses.Offer
    };

    private void ArrangeHire(Offer? offer, bool vacancyClosedSuccessfully = true)
    {
        _uow.ApplicationsMock.Setup(r => r.GetByIdAsync(6, It.IsAny<CancellationToken>())).ReturnsAsync(OfferStageApplication);
        _uow.VacanciesMock.Setup(r => r.GetByIdForUpdateAsync(600, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Vacancy { Id = 600, IsOpen = true });
        _uow.OffersMock.Setup(r => r.GetByIdAsync(6, It.IsAny<CancellationToken>())).ReturnsAsync(offer);
        _uow.OffersMock.Setup(r => r.UpdateStatusAsync(6, OfferStatuses.Accepted, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _uow.ApplicationsMock.Setup(r => r.ChangeStatusAsync(6, ApplicationStatuses.Hired, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StatusChangeResult(6, ApplicationStatuses.Offer, ApplicationStatuses.Hired));
        _uow.VacanciesMock.Setup(r => r.CloseAsync(600, It.IsAny<CancellationToken>())).ReturnsAsync(vacancyClosedSuccessfully);
    }

    [Fact]
    public async Task Hire_changes_offer_application_vacancy_and_rejects_others_in_one_committed_transaction()
    {
        ArrangeHire(new Offer { ApplicationId = 6, Status = OfferStatuses.Sent });
        _uow.ApplicationsMock.Setup(r => r.GetActiveByVacancyAsync(600, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new JobApplication { Id = 7 }, new JobApplication { Id = 8 }]);
        _uow.ApplicationsMock.Setup(r => r.ChangeStatusAsync(It.IsIn(7L, 8L), ApplicationStatuses.Rejected, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((long id, string _, string _, string? _, CancellationToken _) =>
                new StatusChangeResult(id, ApplicationStatuses.Screening, ApplicationStatuses.Rejected));

        var result = await _service.HireAsync(6, new HireDto(), CancellationToken.None);

        Assert.Equal(ApplicationStatuses.Hired, result.Status);
        Assert.True(result.VacancyClosed);
        Assert.Equal([7L, 8L], result.AutoRejectedApplicationIds);
        Assert.Equal(1, _uow.Commits);
        Assert.Equal(0, _uow.Rollbacks);
        Assert.Equal(System.Data.IsolationLevel.ReadCommitted, _uow.LastIsolationLevel);
        _uow.OffersMock.Verify(r => r.UpdateStatusAsync(6, OfferStatuses.Accepted, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Hire_rolls_back_when_vacancy_is_already_closed()
    {
        ArrangeHire(new Offer { ApplicationId = 6, Status = OfferStatuses.Sent }, vacancyClosedSuccessfully: false);

        var ex = await Assert.ThrowsAsync<BusinessConflictException>(() =>
            _service.HireAsync(6, new HireDto(), CancellationToken.None));

        Assert.Equal("vacancy_closed", ex.ErrorCode);
        Assert.Equal(0, _uow.Commits);
        Assert.Equal(1, _uow.Rollbacks);
    }

    [Fact]
    public async Task Hire_without_offer_is_a_conflict()
    {
        ArrangeHire(offer: null);

        await Assert.ThrowsAsync<BusinessConflictException>(() => _service.HireAsync(6, new HireDto(), CancellationToken.None));
        Assert.Equal(1, _uow.Rollbacks);
    }

    [Fact]
    public async Task Hire_of_missing_application_is_not_found()
    {
        _uow.ApplicationsMock.Setup(r => r.GetByIdAsync(404, It.IsAny<CancellationToken>())).ReturnsAsync((JobApplication?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.HireAsync(404, new HireDto(), CancellationToken.None));
    }

    [Fact]
    public async Task Create_rejects_closed_vacancy()
    {
        _uow.CandidatesMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new Candidate { Id = 1 });
        _uow.VacanciesMock.Setup(r => r.GetByIdForUpdateAsync(8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Vacancy { Id = 8, IsOpen = false });

        var ex = await Assert.ThrowsAsync<BusinessConflictException>(() =>
            _service.CreateAsync(new CreateApplicationDto { CandidateId = 1, VacancyId = 8 }, CancellationToken.None));

        Assert.Equal("vacancy_closed", ex.ErrorCode);
    }

    [Fact]
    public async Task Create_with_unknown_candidate_is_a_validation_error()
    {
        _uow.CandidatesMock.Setup(r => r.GetByIdAsync(999, It.IsAny<CancellationToken>())).ReturnsAsync((Candidate?)null);

        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(new CreateApplicationDto { CandidateId = 999, VacancyId = 1 }, CancellationToken.None));

        Assert.Contains("CandidateId", ex.Errors.Keys);
    }

    [Fact]
    public async Task Create_snapshots_vacancy_title_and_company()
    {
        JobApplication? inserted = null;
        _uow.CandidatesMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new Candidate { Id = 1 });
        _uow.VacanciesMock.Setup(r => r.GetByIdForUpdateAsync(3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Vacancy { Id = 3, Title = "Product Designer", CompanyName = "Softonix", IsOpen = true });
        _uow.ApplicationsMock.Setup(r => r.ExistsAsync(1, 3, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _uow.ApplicationsMock.Setup(r => r.AddAsync(It.IsAny<JobApplication>(), It.IsAny<CancellationToken>()))
            .Callback((JobApplication a, CancellationToken _) => inserted = a).ReturnsAsync(42);
        _uow.ApplicationsMock.Setup(r => r.AddHistoryAsync(It.Is<StageHistoryEntry>(h => h.ApplicationId == 42 && h.ToStatus == ApplicationStatuses.Applied), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _uow.ApplicationsMock.Setup(r => r.GetWithDetailsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new JobApplication { Id = 42, VacancyTitle = "Product Designer" });

        var created = await _service.CreateAsync(new CreateApplicationDto { CandidateId = 1, VacancyId = 3 }, CancellationToken.None);

        Assert.Equal(42, created.Id);
        Assert.Equal("Product Designer", inserted!.VacancyTitle);
        Assert.Equal("Softonix", inserted.CompanyName);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Offer_with_start_date_in_the_past_is_a_validation_error()
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.CreateOfferAsync(3,
            new CreateOfferDto { Salary = 1000, Currency = "USD", StartDate = new DateOnly(2026, 11, 27) },
            CancellationToken.None));

        Assert.Contains("StartDate", ex.Errors.Keys);
    }
}
