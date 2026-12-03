namespace Recruitment.Aggregator.Clients;

/// <summary>Логічні імена сервісів (ресурсів AppHost) — і для service discovery, і для логів/попереджень.</summary>
public static class Upstreams
{
    public const string Hiring = "recruitment-api";
    public const string Catalog = "vacancy-catalog-api";
    public const string TalentProfiles = "talent-profiles-api";
}

// Джерела даних агрегатора. Кожне має дві реалізації з однаковою поведінкою: REST (typed HttpClient, Лаб. 05) і
// gRPC (згенерований клієнт, Лаб. 06). «Немає такого ресурсу» → null, недоступність → виняток (його перетворює на
// попередження RecruitmentAggregator). Агрегатор не знає, яким транспортом прийшли дані.

/// <summary>recruitment-api (Hiring, Лаб. 02): заявки й кандидати.</summary>
public interface IHiringSource
{
    Task<HiringApplication?> GetApplicationAsync(long id, CancellationToken cancellationToken);

    Task<HiringCandidate?> GetCandidateAsync(long id, CancellationToken cancellationToken);

    Task<IReadOnlyList<HiringBoardItem>?> GetApplicationsForVacancyAsync(long vacancyId, CancellationToken cancellationToken);
}

/// <summary>vacancy-catalog-api (Vacancy Catalog, Лаб. 03): актуальна картка вакансії.</summary>
public interface ICatalogSource
{
    Task<CatalogVacancy?> GetVacancyAsync(long id, CancellationToken cancellationToken);
}

/// <summary>talent-profiles-api (Talent Profiles, Лаб. 04): нотатки співбесід, резюме, статистика.</summary>
public interface ITalentProfilesSource
{
    Task<IReadOnlyList<TalentInterviewNote>?> GetInterviewNotesAsync(long applicationId, CancellationToken cancellationToken);

    Task<TalentResume?> GetResumeAsync(string id, CancellationToken cancellationToken);

    /// <summary>Підсумки співбесід; <paramref name="vacancyId"/> — підказка: gRPC поверне лише цю вакансію, REST — усі.</summary>
    Task<IReadOnlyList<TalentVacancyStats>?> GetInterviewStatsAsync(long? vacancyId, CancellationToken cancellationToken);
}

/// <summary>Яким протоколом Aggregator звертається до сервісів.</summary>
public enum UpstreamTransport
{
    Grpc,
    Http,
}

/// <summary>
/// Подробиці ОДНОГО виклику, які джерело повідомляє агрегатору: транспорт і відповідь кешу сервісу (trailer
/// <c>x-cache</c> gRPC або заголовок <c>X-Cache</c> REST). Агрегатор створює об'єкт перед викликом
/// (<see cref="Begin"/>), джерело заповнює його через <see cref="Current"/>: AsyncLocal передає посилання вниз по
/// async-ланцюжку, тож паралельні виклики (Task.WhenAll) не змішуються — у кожного свій об'єкт.
/// </summary>
public sealed class UpstreamCallInfo
{
    private static readonly AsyncLocal<UpstreamCallInfo?> Slot = new();

    public static UpstreamCallInfo? Current => Slot.Value;

    public string? Transport { get; set; }

    public string? Cache { get; set; }

    public static UpstreamCallInfo Begin() => Slot.Value = new UpstreamCallInfo();

    public static void Report(string transport, string? cache)
    {
        if (Slot.Value is { } info)
        {
            info.Transport = transport;
            info.Cache = string.IsNullOrEmpty(cache) ? null : cache;
        }
    }
}
