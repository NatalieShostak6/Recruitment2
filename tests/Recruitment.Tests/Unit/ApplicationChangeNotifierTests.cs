using Moq;
using Recruitment.Api.Caching;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Domain.Exceptions;
using Recruitment.ServiceDefaults.Caching;

namespace Recruitment.Tests.Unit;

/// <summary>
/// Після зміни заявки Hiring публікує інвалідацію (Redis pub/sub) ключів, з яких Aggregator будує свої кешовані
/// відповіді: заявки й заявок вакансії. Відхилена бізнес-правилом зміна нічого не публікує.
/// </summary>
public sealed class ApplicationChangeNotifierTests
{
    private readonly Mock<IApplicationService> _inner = new();
    private readonly Mock<ITwoLevelCache> _cache = new();
    private readonly List<(string[] Keys, string Reason)> _published = [];
    private readonly ApplicationChangeNotifier _notifier;

    public ApplicationChangeNotifierTests()
    {
        _cache.Setup(c => c.InvalidateAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyCollection<string> keys, string reason, CancellationToken _) => _published.Add((keys.ToArray(), reason)))
            .Returns(Task.CompletedTask);
        _inner.Setup(s => s.GetByIdAsync(6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApplicationDetailsDto { Id = 6, VacancyId = 2 });
        _notifier = new ApplicationChangeNotifier(_inner.Object, _cache.Object);
    }

    [Fact]
    public async Task New_application_invalidates_the_vacancy_pipeline()
    {
        _inner.Setup(s => s.CreateAsync(It.IsAny<CreateApplicationDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApplicationDetailsDto { Id = 11, VacancyId = 2 });

        await _notifier.CreateAsync(new CreateApplicationDto { CandidateId = 4, VacancyId = 2 }, CancellationToken.None);

        var (keys, reason) = Assert.Single(_published);
        Assert.Equal(["hiring:application:11", "hiring:vacancy:2:applications"], keys);
        Assert.Equal("ApplicationCreated", reason);
    }

    [Fact]
    public async Task Status_change_looks_up_the_vacancy_and_publishes_after_the_write()
    {
        var order = new List<string>();
        _inner.Setup(s => s.ChangeStatusAsync(6, It.IsAny<ChangeStatusDto>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("write")).Returns(Task.CompletedTask);
        _cache.Setup(c => c.InvalidateAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("invalidate")).Returns(Task.CompletedTask);

        await _notifier.ChangeStatusAsync(6, new ChangeStatusDto { Status = "Interview" }, CancellationToken.None);

        Assert.Equal(["write", "invalidate"], order);
        _cache.Verify(c => c.InvalidateAsync(
            It.Is<IReadOnlyCollection<string>>(k => k.SequenceEqual(new[] { "hiring:application:6", "hiring:vacancy:2:applications" })),
            "ApplicationStatusChanged", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task Hire_also_invalidates_auto_rejected_applications()
    {
        _inner.Setup(s => s.HireAsync(6, It.IsAny<HireDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HireResultDto { ApplicationId = 6, VacancyId = 2, AutoRejectedApplicationIds = [7, 8] });

        await _notifier.HireAsync(6, new HireDto(), CancellationToken.None);

        Assert.Equal(["hiring:application:6", "hiring:application:7", "hiring:application:8", "hiring:vacancy:2:applications"],
            Assert.Single(_published).Keys);
    }

    [Fact]
    public async Task Rejected_change_publishes_nothing_but_an_unknown_failure_does()
    {
        _inner.Setup(s => s.ChangeStatusAsync(6, It.IsAny<ChangeStatusDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BusinessConflictException("Transition is not allowed.", "50002"));
        _inner.Setup(s => s.CreateOfferAsync(6, It.IsAny<CreateOfferDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("Connection lost after COMMIT"));

        await Assert.ThrowsAsync<BusinessConflictException>(() =>
            _notifier.ChangeStatusAsync(6, new ChangeStatusDto(), CancellationToken.None));
        Assert.Empty(_published);

        await Assert.ThrowsAsync<TimeoutException>(() =>
            _notifier.CreateOfferAsync(6, new CreateOfferDto(), CancellationToken.None));
        Assert.Equal("OfferCreated", Assert.Single(_published).Reason);
    }

    [Fact]
    public async Task Missing_application_is_reported_before_any_write()
    {
        _inner.Setup(s => s.GetByIdAsync(404, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Application", 404));

        await Assert.ThrowsAsync<NotFoundException>(() => _notifier.DeleteAsync(404, CancellationToken.None));

        _inner.Verify(s => s.DeleteAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(_published);
    }
}
