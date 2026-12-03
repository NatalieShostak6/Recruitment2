using System.Diagnostics;
using Microsoft.Extensions.Options;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;

namespace VacancyCatalog.Api.Caching;

/// <summary>Розділ <c>Caching:WarmUp</c>.</summary>
public sealed class CatalogWarmUpOptions
{
    public const string SectionName = "Caching:WarmUp";

    public bool Enabled { get; set; }

    /// <summary>Скільки найсвіжіших відкритих вакансій прогрівати (картки).</summary>
    public int OpenVacancies { get; set; } = 50;

    /// <summary>Як часто повторювати: записи, які вже є в кеші, не перечитуються з бази.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(10);
}

/// <summary>
/// Прогрівання кешу (Частина 3, опційно): одразу після старту довідник навичок і картки відкритих вакансій
/// потрапляють у L1 і Redis — перші користувачі не чекають на базу, а після перезапуску сервісу немає «шторму»
/// запитів до бази. Через ті самі кешовані сервіси (декоратори), що й запити, тож ключі й TTL однакові.
/// Помилка прогрівання не зупиняє сервіс — кеш просто заповниться звичайними запитами.
/// </summary>
public sealed class CatalogCacheWarmupService(
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    IOptions<CatalogWarmUpOptions> options,
    ILogger<CatalogCacheWarmupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Після ApplicationStarted: міграції й сідінг (DatabaseInitializer) уже виконано, Kestrel приймає запити.
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
            {
                await started.Task.WaitAsync(stoppingToken);
            }

            using var timer = new PeriodicTimer(options.Value.Interval);
            do
            {
                await WarmUpAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // сервіс зупиняється
        }
    }

    public async Task WarmUpAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var skills = scope.ServiceProvider.GetRequiredService<ISkillService>();
            var vacancies = scope.ServiceProvider.GetRequiredService<IVacancyService>();

            var allSkills = await skills.GetAllAsync(null, cancellationToken);
            var open = await vacancies.GetListAsync(new VacancyQuery { IsOpen = true, PageSize = options.Value.OpenVacancies },
                cancellationToken);
            foreach (var vacancy in open.Items)
            {
                await vacancies.GetByIdAsync(vacancy.Id, cancellationToken); // послідовно: один DbContext на scope
            }

            logger.LogInformation(
                "Cache warm-up completed in {ElapsedMs} ms: {SkillsCount} skills, {VacanciesCount} open vacancy cards",
                stopwatch.ElapsedMilliseconds, allSkills.Count, open.Items.Count);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Cache warm-up failed after {ElapsedMs} ms; the cache will be filled by requests",
                stopwatch.ElapsedMilliseconds);
        }
    }
}
