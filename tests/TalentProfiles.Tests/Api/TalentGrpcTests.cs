using System.Net;
using System.Net.Http.Json;
using Grpc.Core;
using Recruitment.Testing;
using TalentProfiles.Grpc;
using TalentProfiles.Tests.Support;
using TalentProfiles.WebApi.GrpcServices;

namespace TalentProfiles.Tests.Api;

/// <summary>
/// gRPC-API Talent Profiles наскрізно: справжній Program.cs (gRPC-сервіс → MediatR → behaviors → MongoDB з
/// Testcontainers). Перевіряються кеш на рівні gRPC-сервісу (нотатки заявки), кеш у pipeline MediatR (статистика,
/// спільна для REST і gRPC), інвалідація командами через REST і статуси помилок.
/// </summary>
[Collection(MongoCollection.Name)]
public sealed class TalentGrpcTests(MongoFixture mongo) : IAsyncLifetime
{
    private const string Service = "talent.TalentProfilesService";

    private TalentApiFactory _factory = null!;
    private HttpClient _http = null!;
    private GrpcTestClient _grpc = null!;

    public Task InitializeAsync()
    {
        _factory = new TalentApiFactory(mongo.ConnectionString, MongoFixture.NewDatabaseName("grpc"));
        _http = _factory.CreateClient();
        _grpc = GrpcTestClient.Create(_factory, Service);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task CreateNote(long applicationId, int round, long vacancyId = 1)
    {
        var response = await _http.PostAsJsonAsync("/api/interview-notes", new
        {
            applicationId,
            resumeId = TestData.AndriiResumeId.ToString(),
            vacancyId,
            vacancyTitle = "Senior .NET Developer",
            round,
            stage = "Technical",
            interviewer = new { userId = "u-101", displayName = "Тарас Гнатюк", role = "Tech Lead" },
            scores = new Dictionary<string, double> { ["technical"] = 9, ["communication"] = 8 },
            recommendation = "Hire",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private Task<GrpcResult<ListApplicationInterviewsResponse>> ListInterviews(long applicationId) =>
        _grpc.CallAsync<ListApplicationInterviewsRequest, ListApplicationInterviewsResponse>("ListApplicationInterviews",
            new ListApplicationInterviewsRequest { ApplicationId = applicationId });

    [Fact]
    public async Task Application_interviews_are_cached_at_the_grpc_level_and_a_new_note_invalidates_them()
    {
        await CreateNote(9001, round: 1);

        var first = await ListInterviews(9001);
        var second = await ListInterviews(9001);
        await CreateNote(9001, round: 2);   // REST-команда → behavior інвалідує ключ talent:application:9001:interviews
        var third = await ListInterviews(9001);

        Assert.Equal(("application-interviews=MISS", "application-interviews=HIT-L1", "application-interviews=MISS"),
            (first.Cache, second.Cache, third.Cache));
        Assert.Single(second.Response.Notes);
        Assert.Equal([1, 2], third.Response.Notes.Select(n => n.Round));
        var note = third.Response.Notes[0];
        Assert.Equal((InterviewStage.Technical, Recommendation.Hire, 8.5), (note.Stage, note.Recommendation, note.TotalScore));
    }

    [Fact]
    public async Task Interview_stats_cache_is_shared_by_rest_and_grpc_and_refreshed_by_a_new_note()
    {
        var rest = await _http.GetAsync("/api/interview-notes/stats/by-vacancy");
        var grpc = await _grpc.CallAsync<GetInterviewStatsRequest, GetInterviewStatsResponse>("GetInterviewStats",
            new GetInterviewStatsRequest());

        Assert.Equal("interview-stats=MISS", rest.Headers.GetValues("X-Cache").Single());
        Assert.Equal("interview-stats=HIT-L1", grpc.Cache);   // REST уже поклав результат у кеш
        Assert.NotEmpty(grpc.Response.Stats);

        await CreateNote(9100, round: 1, vacancyId: 77);
        var vacancy77 = await _grpc.CallAsync<GetInterviewStatsRequest, GetInterviewStatsResponse>("GetInterviewStats",
            new GetInterviewStatsRequest { VacancyId = 77 });

        Assert.Equal("interview-stats=MISS", vacancy77.Cache);
        var stats = Assert.Single(vacancy77.Response.Stats);
        Assert.Equal((77L, 1, 1), (stats.VacancyId, stats.Rounds, stats.Recommendations["Hire"]));
    }

    [Fact]
    public async Task GetResume_maps_skills_without_personal_data_and_maps_errors_to_statuses()
    {
        var resume = (await _grpc.CallAsync<GetResumeRequest, Resume>("GetResume",
            new GetResumeRequest { Id = TestData.AndriiResumeId.ToString() })).Response;
        var missing = await Assert.ThrowsAsync<RpcException>(() => _grpc.CallAsync<GetResumeRequest, Resume>("GetResume",
            new GetResumeRequest { Id = "650000000000000000009999" }));
        var invalid = await Assert.ThrowsAsync<RpcException>(() => _grpc.CallAsync<GetResumeRequest, Resume>("GetResume",
            new GetResumeRequest { Id = "not-an-object-id" }));

        Assert.Equal(TestData.AndriiResumeId.ToString(), resume.Id);
        Assert.NotEmpty(resume.Skills);
        Assert.DoesNotContain(Resume.Descriptor.Fields.InDeclarationOrder(), f => f.Name.Contains("email") || f.Name.Contains("phone"));
        Assert.Equal(StatusCode.NotFound, missing.StatusCode);
        Assert.Equal(StatusCode.InvalidArgument, invalid.StatusCode);
        Assert.Contains("Id", invalid.Status.Detail);
    }

    [Fact]
    public async Task Invalid_application_id_is_rejected_before_touching_the_cache()
    {
        var error = await Assert.ThrowsAsync<RpcException>(() => ListInterviews(0));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public void Mongo_outage_maps_to_Unavailable_so_the_client_may_retry()
    {
        var mapper = new TalentGrpcExceptionMapper();

        Assert.Equal(StatusCode.Unavailable, mapper.Map(new TimeoutException("server selection timeout"))?.StatusCode);
        Assert.Null(mapper.Map(new InvalidOperationException()));
    }
}
