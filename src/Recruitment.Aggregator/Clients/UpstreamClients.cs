using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Recruitment.Aggregator.Clients;

/// <summary>
/// Спільна частина REST-клієнтів (Лаб. 05): GET + десеріалізація System.Text.Json. 404 → <c>null</c> («немає такого
/// ресурсу»), інші помилки — виняток (його перетворює на попередження <see cref="Aggregation.RecruitmentAggregator"/>).
/// BaseAddress (логічне ім'я сервісу), resilience, service discovery і X-Correlation-Id налаштовано при реєстрації
/// клієнта та в ServiceDefaults — тут їх не видно. З Лаб. 06 — запасний транспорт поруч із gRPC (порівняння швидкодії).
/// </summary>
public abstract class UpstreamClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected async Task<T?> GetOrDefaultAsync<T>(string uri, CancellationToken cancellationToken) where T : class
    {
        UpstreamCallInfo.Report("http", null); // транспорт відомий і тоді, коли сервіс не відповість
        using var response = await http.GetAsync(uri, cancellationToken);
        UpstreamCallInfo.Report("http",
            response.Headers.TryGetValues("X-Cache", out var cache) ? string.Join(", ", cache) : null);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken)
               ?? throw new JsonException($"Empty response body for {uri}.");
    }
}

/// <summary>recruitment-api (Hiring, Лаб. 02) через REST.</summary>
public sealed class HiringClient(HttpClient http) : UpstreamClient(http), IHiringSource
{
    public const string ServiceName = Upstreams.Hiring;

    public Task<HiringApplication?> GetApplicationAsync(long id, CancellationToken cancellationToken) =>
        GetOrDefaultAsync<HiringApplication>($"/api/applications/{id}", cancellationToken);

    public Task<HiringCandidate?> GetCandidateAsync(long id, CancellationToken cancellationToken) =>
        GetOrDefaultAsync<HiringCandidate>($"/api/candidates/{id}", cancellationToken);

    public async Task<IReadOnlyList<HiringBoardItem>?> GetApplicationsForVacancyAsync(long vacancyId,
        CancellationToken cancellationToken) =>
        (await GetOrDefaultAsync<HiringBoardPage>($"/api/applications?vacancyId={vacancyId}&pageSize=200",
            cancellationToken))?.Items;
}

/// <summary>vacancy-catalog-api (Vacancy Catalog, Лаб. 03) через REST.</summary>
public sealed class CatalogClient(HttpClient http) : UpstreamClient(http), ICatalogSource
{
    public const string ServiceName = Upstreams.Catalog;

    public Task<CatalogVacancy?> GetVacancyAsync(long id, CancellationToken cancellationToken) =>
        GetOrDefaultAsync<CatalogVacancy>($"/api/vacancies/{id}", cancellationToken);
}

/// <summary>talent-profiles-api (Talent Profiles, Лаб. 04) через REST.</summary>
public sealed class TalentProfilesClient(HttpClient http) : UpstreamClient(http), ITalentProfilesSource
{
    public const string ServiceName = Upstreams.TalentProfiles;

    public async Task<IReadOnlyList<TalentInterviewNote>?> GetInterviewNotesAsync(long applicationId,
        CancellationToken cancellationToken) =>
        (await GetOrDefaultAsync<TalentPage<TalentInterviewNote>>(
            $"/api/interview-notes?applicationId={applicationId}&pageSize=100", cancellationToken))?.Items;

    public Task<TalentResume?> GetResumeAsync(string id, CancellationToken cancellationToken) =>
        GetOrDefaultAsync<TalentResume>($"/api/resumes/{Uri.EscapeDataString(id)}", cancellationToken);

    /// <summary>REST-ендпоінт фільтра за вакансією не має — повертає всі; потрібну вибирає агрегатор.</summary>
    public Task<IReadOnlyList<TalentVacancyStats>?> GetInterviewStatsAsync(long? vacancyId,
        CancellationToken cancellationToken) =>
        GetOrDefaultAsync<IReadOnlyList<TalentVacancyStats>>("/api/interview-notes/stats/by-vacancy", cancellationToken);
}
