using Grpc.Core;
using Hiring.Grpc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Recruitment.Api.Caching;
using Recruitment.Api.GrpcServices;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Domain.Exceptions;
using Recruitment.Testing;

namespace Recruitment.Tests.GrpcApi;

/// <summary>
/// gRPC-API Hiring через WebApplicationFactory (сервіси BLL — моки): мапінг рядкових статусів у enum контракту,
/// грошей у DecimalValue, дат у Timestamp/DateValue, статуси помилок і параметри пагінації.
/// </summary>
public sealed class HiringGrpcTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Service = "hiring.HiringService";

    private readonly Mock<IApplicationService> _applications = new();
    private readonly Mock<ICandidateService> _candidates = new();
    private readonly WebApplicationFactory<Program> _factory;

    public HiringGrpcTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped(_ => _applications.Object);
            services.AddScoped(_ => _candidates.Object);
        }));
    }

    private GrpcTestClient Client() => GrpcTestClient.Create(_factory, Service);

    [Fact]
    public async Task GetApplication_maps_statuses_history_and_offer()
    {
        _applications.Setup(s => s.GetByIdAsync(6, It.IsAny<CancellationToken>())).ReturnsAsync(new ApplicationDetailsDto
        {
            Id = 6, CandidateId = 4, VacancyId = 2, VacancyTitle = "Senior .NET Developer", CompanyName = "Softonix",
            Status = "Offer", Score = 9, AppliedAt = new DateTime(2026, 10, 1, 8, 0, 0),
            History =
            [
                new StageHistoryDto { ToStatus = "Applied", ChangedAt = new DateTime(2026, 10, 1, 8, 0, 0), Note = "Заявку подано" },
                new StageHistoryDto { FromStatus = "Interview", ToStatus = "Offer", ChangedAt = new DateTime(2026, 10, 20), ChangedBy = "recruiter" },
            ],
            Offer = new OfferDto
            {
                Salary = 5200.50m, Currency = "USD", StartDate = new DateOnly(2027, 1, 15), Status = "Sent",
                SentAt = new DateTime(2026, 10, 21),
            },
        });

        var application = (await Client().CallAsync<GetApplicationRequest, Application>("GetApplication",
            new GetApplicationRequest { Id = 6 })).Response;

        Assert.Equal((ApplicationStatus.Offer, 9), (application.Status, application.Score));
        Assert.Equal(new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc), application.AppliedAt.ToDateTime());
        Assert.Null(application.ClosedAt);
        Assert.Equal(ApplicationStatus.Unspecified, application.History[0].FromStatus); // перший етап — «нізвідки»
        Assert.False(application.History[0].HasChangedBy);
        Assert.Equal((ApplicationStatus.Interview, ApplicationStatus.Offer), (application.History[1].FromStatus, application.History[1].ToStatus));
        Assert.Equal(5200.50m, application.Offer.Salary.ToDecimal());
        Assert.Equal(new DateOnly(2027, 1, 15), application.Offer.StartDate.ToDateOnly());
        Assert.Equal(OfferStatus.Sent, application.Offer.Status);
    }

    [Fact]
    public async Task Missing_application_returns_NotFound_and_invalid_id_InvalidArgument()
    {
        _applications.Setup(s => s.GetByIdAsync(999, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Application", 999));
        var client = Client();

        var notFound = await Assert.ThrowsAsync<RpcException>(() =>
            client.CallAsync<GetApplicationRequest, Application>("GetApplication", new GetApplicationRequest { Id = 999 }));
        var invalid = await Assert.ThrowsAsync<RpcException>(() =>
            client.CallAsync<GetApplicationRequest, Application>("GetApplication", new GetApplicationRequest { Id = 0 }));

        Assert.Equal(StatusCode.NotFound, notFound.StatusCode);
        Assert.Equal("Application with key '999' was not found.", notFound.Status.Detail);
        Assert.Equal(StatusCode.InvalidArgument, invalid.StatusCode);
    }

    [Fact]
    public async Task GetCandidate_maps_profile_and_leaves_absent_fields_unset()
    {
        _candidates.Setup(s => s.GetByIdAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(new CandidateDto
        {
            Id = 4, Email = "olena@example.com", FullName = "Olena Kovalenko", Source = "LinkedIn",
            Profile = new CandidateProfileDto { Headline = ".NET developer", Currency = "USD", ExpectedSalary = 4800m, NoticePeriodDays = 14 },
        });

        var candidate = (await Client().CallAsync<GetCandidateRequest, Candidate>("GetCandidate",
            new GetCandidateRequest { Id = 4 })).Response;

        Assert.Equal(CandidateSource.LinkedIn, candidate.Source);
        Assert.False(candidate.HasPhone);
        Assert.Equal(4800m, candidate.Profile.ExpectedSalary.ToDecimal());
        Assert.False(candidate.Profile.HasLinkedInUrl);
    }

    [Fact]
    public async Task ListVacancyApplications_uses_defaults_and_validates_paging()
    {
        _applications.Setup(s => s.SearchAsync(It.IsAny<ApplicationSearchQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResultDto<ApplicationBoardItemDto>
            {
                Items =
                [
                    new ApplicationBoardItemDto { ApplicationId = 6, VacancyId = 2, CandidateName = "Olena", Status = "Offer", OfferSalary = 5200m, OfferStatus = "Sent" },
                    new ApplicationBoardItemDto { ApplicationId = 7, VacancyId = 2, CandidateName = "Ivan", Status = "Screening" },
                ],
                Page = 1, PageSize = 200, TotalCount = 2,
            });
        var client = Client();

        var response = (await client.CallAsync<ListVacancyApplicationsRequest, ListVacancyApplicationsResponse>(
            "ListVacancyApplications", new ListVacancyApplicationsRequest { VacancyId = 2 })).Response;
        var tooBig = await Assert.ThrowsAsync<RpcException>(() =>
            client.CallAsync<ListVacancyApplicationsRequest, ListVacancyApplicationsResponse>("ListVacancyApplications",
                new ListVacancyApplicationsRequest { VacancyId = 2, PageSize = 500 }));

        _applications.Verify(s => s.SearchAsync(It.Is<ApplicationSearchQuery>(q =>
            q.VacancyId == 2 && q.Page == 1 && q.PageSize == HiringGrpcService.MaxPageSize), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(2, response.TotalCount);
        Assert.Equal((OfferStatus.Sent, 5200m), (response.Items[0].OfferStatus, response.Items[0].OfferSalary.ToDecimal()));
        Assert.Equal((OfferStatus.Unspecified, (Recruitment.Grpc.Common.DecimalValue?)null), (response.Items[1].OfferStatus, response.Items[1].OfferSalary));
        Assert.Equal(StatusCode.InvalidArgument, tooBig.StatusCode);
    }

    public static TheoryData<Exception, StatusCode> Exceptions => new()
    {
        { new NotFoundException("Candidate", 1), StatusCode.NotFound },
        { new ValidationException("VacancyId", "Vacancy 9 does not exist."), StatusCode.InvalidArgument },
        { new BusinessConflictException("Already applied.", "duplicate_application"), StatusCode.AlreadyExists },
        { new BusinessConflictException("Modified by another user.", "concurrency_conflict"), StatusCode.Aborted },
        { new BusinessConflictException("Transition is not allowed.", "50002"), StatusCode.FailedPrecondition },
    };

    [Theory]
    [MemberData(nameof(Exceptions))]
    public void Domain_exceptions_map_to_grpc_status_codes(Exception exception, StatusCode expected)
    {
        Assert.Equal(expected, new HiringGrpcExceptionMapper().Map(exception)?.StatusCode);
        Assert.Null(new HiringGrpcExceptionMapper().Map(new InvalidOperationException()));
    }

    [Fact]
    public async Task Application_service_is_decorated_with_the_change_notifier()
    {
        await using var factory = new WebApplicationFactory<Program>();
        await using var scope = factory.Services.CreateAsyncScope(); // UnitOfWork — лише IAsyncDisposable

        Assert.IsType<ApplicationChangeNotifier>(scope.ServiceProvider.GetRequiredService<IApplicationService>());
    }
}
