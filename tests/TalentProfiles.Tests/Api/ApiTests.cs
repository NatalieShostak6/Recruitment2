using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MongoDB.Bson;
using TalentProfiles.Tests.Support;

namespace TalentProfiles.Tests.Api;

/// <summary>
/// Наскрізно через HTTP: справжній Program.cs (контролери → MediatR → behaviors → обробники → MongoDB).
/// Перевіряються коди 200/201/204/400/404/409/503, ProblemDetails, ETag/If-Match і Swagger.
/// </summary>
[Collection(MongoCollection.Name)]
public sealed class ApiTests(MongoFixture mongo) : IAsyncLifetime
{
    private TalentApiFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new TalentApiFactory(mongo.ConnectionString, MongoFixture.NewDatabaseName("api"));
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static object Note(long applicationId, int round, double technical = 8, string recommendation = "Hire") => new
    {
        applicationId,
        resumeId = TestData.AndriiResumeId.ToString(),
        vacancyId = 1,
        vacancyTitle = "Senior .NET Developer",
        round,
        stage = "Technical",
        interviewer = new { userId = "u-101", displayName = "Тарас Гнатюк", role = "Tech Lead" },
        scores = new Dictionary<string, double> { ["technical"] = technical, ["communication"] = 8 },
        recommendation
    };

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<string> CreateNote(long applicationId, int round)
    {
        var response = await _client.PostAsJsonAsync("/api/interview-notes", Note(applicationId, round));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Json(response)).GetProperty("id").GetString()!;
    }

    private Task<HttpResponseMessage> Put(string url, object body, string? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return _client.SendAsync(request);
    }

    // --- Контрольна точка Частини 6: «POST повертає 201 + Location із рядковим ObjectId, а не сирим BSON» ---
    [Fact]
    public async Task Post_returns_201_with_location_containing_a_string_ObjectId()
    {
        var response = await _client.PostAsJsonAsync("/api/resumes", new
        {
            candidateId = 7001,
            candidateFullName = "Demo Candidate",
            source = "Referral",
            skills = new[] { new { name = "C#", years = 4 } },
            tags = new[] { "Demo" }
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await Json(response)).GetProperty("id").GetString()!;
        Assert.True(ObjectId.TryParse(id, out _));
        Assert.Equal($"/api/resumes/{id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal("\"0\"", response.Headers.ETag!.Tag);

        var created = await Json(await _client.GetAsync(response.Headers.Location));
        Assert.Equal("demo", created.GetProperty("tags")[0].GetString());
        Assert.Equal(id, created.GetProperty("id").GetString());
    }

    // --- «команда з Rating = 10 повертає 400 ще до виклику обробника» ---
    [Fact]
    public async Task Invalid_scores_return_400_with_field_errors()
    {
        var response = await _client.PostAsJsonAsync("/api/interview-notes", Note(applicationId: 7002, round: 1, technical: 15));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var problem = await Json(response);
        Assert.Equal("Score 'technical' must be between 0 and 10 (actual: 15).",
            problem.GetProperty("errors").GetProperty("Scores.technical")[0].GetString());
        Assert.True(problem.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Missing_required_fields_are_reported_by_FluentValidation_in_one_response()
    {
        var response = await _client.PostAsJsonAsync("/api/resumes", new { candidateId = 0, source = "Website" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await Json(response)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("CandidateId", out _));
        Assert.True(errors.TryGetProperty("CandidateFullName", out _));
        Assert.True(errors.TryGetProperty("Skills", out _));
    }

    // --- Контрольна точка Частини 7: повторний відгук → 400 від валідатора або 409 від unique-індексу ---
    [Fact]
    public async Task Second_note_for_the_same_round_is_rejected_with_400_not_500()
    {
        await CreateNote(applicationId: 7003, round: 1);

        var response = await _client.PostAsJsonAsync("/api/interview-notes", Note(applicationId: 7003, round: 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("already has an interview note",
            (await Json(response)).GetProperty("errors").GetProperty("Round")[0].GetString());
    }

    [Fact]
    public async Task Moving_a_note_to_a_taken_round_returns_409_from_the_unique_index()
    {
        await CreateNote(applicationId: 7004, round: 1);
        var second = await CreateNote(applicationId: 7004, round: 2);

        var response = await Put($"/api/interview-notes/{second}",
            new { round = 1, stage = "Final", scores = new { technical = 9 }, recommendation = "Hire" }, ifMatch: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await Json(response);
        Assert.Equal("duplicate_key", problem.GetProperty("errorCode").GetString());
        Assert.Equal("ux_notes_application_round", problem.GetProperty("index").GetString());
        Assert.DoesNotContain("dup key", problem.GetProperty("detail").GetString()); // значення ключа не витікають
    }

    [Fact]
    public async Task ETag_and_If_Match_prevent_lost_updates()
    {
        var id = await CreateNote(applicationId: 7005, round: 1);
        var get = await _client.GetAsync($"/api/interview-notes/{id}");
        var etag = get.Headers.ETag!.Tag;
        Assert.Equal("\"0\"", etag);

        var update = new { round = 1, stage = "Final", scores = new { technical = 9, culture = 9 }, recommendation = "StrongHire" };
        var first = await Put($"/api/interview-notes/{id}", update, etag);
        var second = await Put($"/api/interview-notes/{id}", update, etag); // той самий, вже застарілий ETag

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("\"1\"", first.Headers.ETag!.Tag);
        Assert.Equal(9, (await Json(first)).GetProperty("totalScore").GetDouble());
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("version_conflict", (await Json(second)).GetProperty("errorCode").GetString());

        var malformed = await Put($"/api/interview-notes/{id}", update, "abc");
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Fact]
    public async Task Domain_rule_violation_returns_400()
    {
        var id = await CreateNote(applicationId: 7006, round: 1);

        var response = await Put($"/api/interview-notes/{id}",
            new { round = 1, stage = "Final", scores = new { technical = 6 }, recommendation = "StrongHire" }, null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Business rule violation.", (await Json(response)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Comments_are_added_to_the_embedded_array()
    {
        var id = await CreateNote(applicationId: 7007, round: 1);

        var response = await _client.PostAsJsonAsync($"/api/interview-notes/{id}/comments", new { author = "Ірина", text = "Ок" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"1\"", response.Headers.ETag!.Tag);
        Assert.Equal("Ок", (await Json(response)).GetProperty("comments")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Not_found_and_malformed_ids_have_distinct_statuses()
    {
        var missing = await _client.GetAsync("/api/resumes/650000000000000000009999");
        var malformed = await _client.GetAsync("/api/resumes/not-an-id");

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("Resource not found.", (await Json(missing)).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Fact]
    public async Task Delete_returns_204_then_404_and_referenced_resume_cannot_be_deleted()
    {
        var id = await CreateNote(applicationId: 7008, round: 1);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/interview-notes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/interview-notes/{id}")).StatusCode);

        var referenced = await _client.DeleteAsync($"/api/resumes/{TestData.OlenaResumeId}");
        Assert.Equal(HttpStatusCode.Conflict, referenced.StatusCode);
        Assert.Equal("resume_has_interview_notes", (await Json(referenced)).GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Lists_return_pagination_metadata()
    {
        var notes = await Json(await _client.GetAsync($"/api/interview-notes?resumeId={TestData.OlenaResumeId}&pageSize=2"));
        Assert.Equal(3, notes.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, notes.GetProperty("items").GetArrayLength());

        var resumes = await Json(await _client.GetAsync("/api/resumes?limit=2"));
        Assert.True(resumes.GetProperty("hasMore").GetBoolean());
        var next = await Json(await _client.GetAsync($"/api/resumes?limit=2&after={resumes.GetProperty("nextCursor").GetString()}"));
        Assert.Equal(2, next.GetProperty("items").GetArrayLength());

        var invalid = await _client.GetAsync("/api/interview-notes?pageSize=1000");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Enums_are_strings_and_numbers_are_rejected()
    {
        var resume = await Json(await _client.GetAsync($"/api/resumes/{TestData.OlenaResumeId}"));
        Assert.Equal("LinkedIn", resume.GetProperty("source").GetString());

        var numeric = await _client.PostAsync("/api/resumes", new StringContent(
            """{"candidateId":7009,"candidateFullName":"X","source":2,"skills":[{"name":"C#"}]}""",
            new MediaTypeHeaderValue("application/json")));
        Assert.Equal(HttpStatusCode.BadRequest, numeric.StatusCode);
    }

    [Fact]
    public async Task Swagger_describes_all_endpoints_and_health_includes_mongodb()
    {
        var swagger = await _client.GetStringAsync("/swagger/v1/swagger.json");
        foreach (var path in new[] { "/api/resumes", "/api/resumes/{id}", "/api/resumes/{id}/skills", "/api/resumes/stats/top-skills",
                     "/api/interview-notes", "/api/interview-notes/{id}", "/api/interview-notes/{id}/comments", "/api/interview-notes/stats/by-vacancy" })
        {
            Assert.Contains($"\"{path}\"", swagger);
        }

        // Лаб. 06: /health повертає JSON з усіма перевірками (у т. ч. "cache": L1, Redis, pub/sub), а не лише рядок.
        var health = JsonDocument.Parse(await _client.GetStringAsync("/health")).RootElement;
        Assert.Equal("Healthy", health.GetProperty("status").GetString());
        var checks = health.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToList();
        Assert.Contains("mongodb", checks);
        Assert.Contains("cache", checks);
    }
}

/// <summary>MongoDB недоступний → 503 з Retry-After, а не 500 (MongoDB-специфічна помилка з'єднання).</summary>
public sealed class MongoUnavailableTests
{
    [Fact]
    public async Task Database_outage_returns_503_problem_details()
    {
        // Порт, на якому нікого немає, і короткий таймаут вибору сервера; індекси/сідінг на старті вимкнено.
        await using var factory = new TalentApiFactory(
            "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=300&connectTimeoutMS=300", "down", initialize: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/resumes");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("5", response.Headers.RetryAfter!.ToString());
        Assert.Equal("The database is temporarily unavailable.",
            JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("title").GetString());
    }
}
