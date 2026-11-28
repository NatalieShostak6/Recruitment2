using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TalentProfiles.Infrastructure.Persistence;

namespace TalentProfiles.Infrastructure.Seeding;

/// <summary>
/// Під час старту (до прийому запитів) створює колекції з JSON Schema валідатором і всі індекси.
/// Індекси описані в коді з тими самими іменами й параметрами, що й у скрипті Лаб. 01. Повторне створення
/// наявного індексу безпечне: MongoDB його не дублює. Тому сервіс однаково працює і з порожньою базою
/// (контейнер Aspire), і з базою, яку вже створив скрипт Лаб. 01.
/// </summary>
internal sealed class IndexCreationService(
    MongoDbContext context,
    IOptions<MongoDbOptions> options,
    ILogger<IndexCreationService> logger) : IHostedService
{
    private const int NamespaceExists = 48;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.InitializeDatabase)
        {
            logger.LogInformation("MongoDB initialization is disabled (MongoDb:InitializeDatabase=false)");
            return;
        }

        await EnsureCollectionAsync(MongoDbContext.ResumesCollection, CollectionSchemas.Resumes, cancellationToken);
        await EnsureCollectionAsync(MongoDbContext.InterviewNotesCollection, CollectionSchemas.InterviewNotes,
            cancellationToken);

        var resumeIndexes = await context.Resumes.Indexes.CreateManyAsync(ResumeIndexes(), cancellationToken);
        var noteIndexes = await context.InterviewNotes.Indexes.CreateManyAsync(InterviewNoteIndexes(), cancellationToken);

        logger.LogInformation("MongoDB indexes ensured: {ResumeIndexes}; {NoteIndexes}",
            string.Join(", ", resumeIndexes), string.Join(", ", noteIndexes));
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    internal static IEnumerable<CreateIndexModel<Resume>> ResumeIndexes()
    {
        var keys = Builders<Resume>.IndexKeys;
        return
        [
            // «Резюме кандидата» + правило «одне резюме на кандидата» (unique — цілісність даних).
            new(keys.Ascending(r => r.CandidateId),
                new CreateIndexOptions { Name = "ux_resumes_candidateId", Unique = true }),

            // «Кандидати з навичкою X і досвідом ≥ N років» — multikey-індекс по вкладеному масиву.
            new(keys.Ascending("skills.name").Descending("skills.years"),
                new CreateIndexOptions { Name = "ix_resumes_skill_years" }),

            // Повнотекстовий пошук; заголовок важить уп'ятеро більше за опис.
            new(keys.Text(r => r.Headline).Text(r => r.Summary),
                new CreateIndexOptions
                {
                    Name = "tx_resumes_fulltext",
                    DefaultLanguage = "none",
                    Weights = new BsonDocument { { "headline", 5 }, { "summary", 1 } }
                }),

            // «Нещодавно оновлені резюме» — стрічка рекрутера.
            new(keys.Descending(r => r.UpdatedAt), new CreateIndexOptions { Name = "ix_resumes_updatedAt" })
        ];
    }

    internal static IEnumerable<CreateIndexModel<InterviewNote>> InterviewNoteIndexes()
    {
        var keys = Builders<InterviewNote>.IndexKeys;
        return
        [
            // «Нотатки заявки по раундах» + захист від дубля раунду (unique).
            new(keys.Ascending(n => n.ApplicationId).Ascending(n => n.Round),
                new CreateIndexOptions { Name = "ux_notes_application_round", Unique = true }),

            // «Мої інтерв'ю за останній час» (кабінет інтерв'юера) — складений індекс під фільтр + сортування.
            new(keys.Ascending("interviewer.userId").Descending(n => n.CreatedAt),
                new CreateIndexOptions { Name = "ix_notes_interviewer" }),

            // «Останні нотатки по резюме» (GET /api/interview-notes?resumeId=…) і перевірка перед видаленням резюме.
            new(keys.Ascending(n => n.ResumeId).Descending(n => n.CreatedAt),
                new CreateIndexOptions { Name = "ix_notes_resume_createdAt" })
        ];
    }

    private async Task EnsureCollectionAsync(string name, BsonDocument validator, CancellationToken ct)
    {
        var existing = await context.Database
            .ListCollectionNames(new ListCollectionNamesOptions { Filter = new BsonDocument("name", name) }, ct)
            .AnyAsync(ct);
        if (existing)
        {
            return; // валідатор уже задав скрипт Лаб. 01 або попередній запуск
        }

        try
        {
            await context.Database.CreateCollectionAsync(name, new CreateCollectionOptions<BsonDocument>
            {
                Validator = validator,
                ValidationLevel = DocumentValidationLevel.Moderate,
                ValidationAction = DocumentValidationAction.Error
            }, ct);
            logger.LogInformation("Created collection {Collection} with JSON Schema validator", name);
        }
        catch (MongoCommandException ex) when (ex.Code == NamespaceExists)
        {
            // інший екземпляр сервісу створив колекцію одночасно з нами — це нормально
        }
    }
}
