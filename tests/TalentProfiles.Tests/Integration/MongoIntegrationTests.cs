using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.Resumes;
using TalentProfiles.Domain.Entities;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.Exceptions;
using TalentProfiles.Domain.Interfaces;
using TalentProfiles.Domain.ValueObjects;
using TalentProfiles.Infrastructure.Persistence;
using TalentProfiles.Tests.Support;

namespace TalentProfiles.Tests.Integration;

/// <summary>
/// Infrastructure на справжньому MongoDB: колекції з JSON Schema, індекси, ідемпотентний сідінг, BSON-документи,
/// оптимістична конкурентність, unique-індекси, проєкції й aggregation pipeline на стороні читання.
/// </summary>
[Collection(MongoCollection.Name)]
public sealed class MongoIntegrationTests(MongoFixture mongo) : IAsyncLifetime
{
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        _provider = TestServices.Full(mongo.ConnectionString, MongoFixture.NewDatabaseName());
        await _provider.StartHostedServicesAsync(); // індекси → сідінг документами Лаб. 01
    }

    public Task DisposeAsync() => _provider.DisposeAsync().AsTask();

    private MongoDbContext Context => _provider.GetRequiredService<MongoDbContext>();

    private T Get<T>() where T : notnull => _provider.CreateScope().ServiceProvider.GetRequiredService<T>();

    [Fact]
    public async Task Startup_creates_lab01_indexes_and_json_schema_validators()
    {
        var resumeIndexes = await (await Context.Resumes.Indexes.ListAsync()).ToListAsync();
        var noteIndexes = await (await Context.InterviewNotes.Indexes.ListAsync()).ToListAsync();

        Assert.Equal(["_id_", "ix_resumes_skill_years", "ix_resumes_updatedAt", "tx_resumes_fulltext", "ux_resumes_candidateId"],
            resumeIndexes.Select(i => i["name"].AsString).Order());
        Assert.Equal(["_id_", "ix_notes_interviewer", "ix_notes_resume_createdAt", "ux_notes_application_round"],
            noteIndexes.Select(i => i["name"].AsString).Order());
        Assert.True(resumeIndexes.Single(i => i["name"] == "ux_resumes_candidateId")["unique"].AsBoolean);
        Assert.Equal(new BsonDocument { { "headline", 5 }, { "summary", 1 } },
            resumeIndexes.Single(i => i["name"] == "tx_resumes_fulltext")["weights"]);

        var collections = await (await Context.Database.ListCollectionsAsync()).ToListAsync();
        Assert.All(collections, c => Assert.True(c["options"]["validator"].AsBsonDocument.Contains("$jsonSchema")));
    }

    [Fact]
    public async Task Seeding_is_idempotent_and_restarting_does_not_duplicate_data()
    {
        Assert.Equal(TestData.SeedResumes, await Context.Resumes.CountDocumentsAsync(FilterDefinition<Resume>.Empty));
        Assert.Equal(TestData.SeedNotes, await Context.InterviewNotes.CountDocumentsAsync(FilterDefinition<InterviewNote>.Empty));

        await _provider.StartHostedServicesAsync(); // «повторний запуск застосунку»

        Assert.Equal(TestData.SeedResumes, await Context.Resumes.CountDocumentsAsync(FilterDefinition<Resume>.Empty));
        Assert.Equal(TestData.SeedNotes, await Context.InterviewNotes.CountDocumentsAsync(FilterDefinition<InterviewNote>.Empty));
    }

    [Fact]
    public async Task Stored_document_has_lab01_structure_without_dotnet_internals()
    {
        var note = TestData.Note(applicationId: 9001, resumeId: TestData.OlenaResumeId);
        note.AddComment("Ірина", "Ок");
        await Get<IInterviewNoteRepository>().AddAsync(note);

        var raw = await Context.Raw(MongoDbContext.InterviewNotesCollection)
            .Find(new BsonDocument("_id", note.Id)).SingleAsync();

        Assert.Equal(["_id", "applicationId", "comments", "createdAt", "interviewer", "recommendation", "resumeId", "round",
                "scores", "stage", "updatedAt", "vacancyId", "vacancyTitle", "version"], // updatedAt — від AddComment
            raw.Names.Order(StringComparer.Ordinal));
        Assert.Equal(BsonType.ObjectId, raw["resumeId"].BsonType);
        Assert.Equal(["author", "createdAt", "text"], raw["comments"][0].AsBsonDocument.Names.Order(StringComparer.Ordinal));
        Assert.Equal("Technical", raw["stage"].AsString);
    }

    [Fact]
    public async Task Optimistic_concurrency_rejects_the_second_of_two_concurrent_updates()
    {
        var repository = Get<IInterviewNoteRepository>();
        var first = (await repository.GetByIdAsync(TestData.OlenaRound2NoteId))!;
        var second = (await repository.GetByIdAsync(TestData.OlenaRound2NoteId))!; // той самий документ, інший «запит»

        first.AddComment("A", "перша зміна");
        await repository.UpdateAsync(first);

        second.AddComment("B", "друга зміна, зроблена над застарілою версією");
        var ex = await Assert.ThrowsAsync<ConflictException>(() => repository.UpdateAsync(second));

        Assert.Equal(ConflictException.VersionConflict, ex.ErrorCode);
        var stored = (await repository.GetByIdAsync(TestData.OlenaRound2NoteId))!;
        Assert.Equal(1, stored.Version);
        Assert.Equal("перша зміна", Assert.Single(stored.Comments).Text); // друга зміна не перезаписала першу
    }

    [Fact]
    public async Task Lab01_document_without_version_field_can_be_updated_and_keeps_unknown_sections()
    {
        var repository = Get<IResumeRepository>();
        var raw = Context.Raw(MongoDbContext.ResumesCollection);
        var filter = new BsonDocument("_id", TestData.PetroResumeId);
        await raw.UpdateOneAsync(filter, new BsonDocument("$unset", new BsonDocument("version", ""))); // як після скрипта Лаб. 01

        var resume = (await repository.GetByIdAsync(TestData.PetroResumeId))!;
        resume.AddSkill(new Skill("Docker", 1, SkillLevel.Basic));
        await repository.UpdateAsync(resume);

        var stored = await raw.Find(filter).SingleAsync();
        Assert.Equal(1, stored["version"].AsInt32);
        Assert.Equal(2, stored["skills"].AsBsonArray.Count);
        Assert.StartsWith("Резюме заповнене частково", stored["note"].AsString); // поле поза моделлю не загубилось
    }

    [Fact]
    public async Task Delete_with_a_stale_version_is_a_conflict_and_missing_document_is_false()
    {
        var repository = Get<IInterviewNoteRepository>();
        var note = TestData.Note(applicationId: 9002);
        await repository.AddAsync(note);

        await Assert.ThrowsAsync<ConflictException>(() => repository.DeleteAsync(note.Id, expectedVersion: 5));
        Assert.True(await repository.DeleteAsync(note.Id, expectedVersion: 0));
        Assert.False(await repository.DeleteAsync(note.Id, expectedVersion: null));
    }

    [Fact]
    public async Task Unique_indexes_protect_integrity_even_without_the_validator()
    {
        var duplicateResume = TestData.Resume(candidateId: 1); // у кандидата 1 вже є резюме з Лаб. 01
        var ex = await Assert.ThrowsAsync<MongoWriteException>(() => Get<IResumeRepository>().AddAsync(duplicateResume));
        Assert.Equal(ServerErrorCategory.DuplicateKey, ex.WriteError.Category);
        Assert.Contains("ux_resumes_candidateId", ex.WriteError.Message);

        var duplicateRound = TestData.Note(applicationId: 1, round: 1);
        var noteEx = await Assert.ThrowsAsync<MongoWriteException>(() => Get<IInterviewNoteRepository>().AddAsync(duplicateRound));
        Assert.Contains("ux_notes_application_round", noteEx.WriteError.Message);
    }

    [Fact]
    public async Task Json_schema_validator_from_lab01_rejects_invalid_documents_written_past_the_domain()
    {
        var raw = Context.Raw(MongoDbContext.InterviewNotesCollection);
        var invalid = new BsonDocument { { "applicationId", 77 }, { "resumeId", ObjectId.GenerateNewId() }, { "round", 42 },
            { "interviewer", new BsonDocument("userId", "u-1") } };

        var ex = await Assert.ThrowsAsync<MongoWriteException>(() => raw.InsertOneAsync(invalid));
        Assert.Equal(121, ex.WriteError.Code); // DocumentValidationFailure
    }

    [Fact]
    public async Task Repository_existence_checks_use_the_lab01_data()
    {
        var resumes = Get<IResumeRepository>();
        var notes = Get<IInterviewNoteRepository>();

        Assert.True(await resumes.ExistsForCandidateAsync(1));
        Assert.False(await resumes.ExistsForCandidateAsync(404));
        Assert.True(await notes.ExistsAsync(applicationId: 1, round: 2));
        Assert.Equal(3, await notes.CountByResumeAsync(TestData.OlenaResumeId));
    }

    [Fact]
    public async Task Cursor_pagination_walks_all_resumes_newest_first_without_gaps_or_duplicates()
    {
        var queries = Get<IResumeQueries>();
        var seen = new List<string>();
        ObjectId? after = null;

        do
        {
            var page = await queries.GetListAsync(new ResumeListFilter(null, null, null, null, null), after, 4, CancellationToken.None);
            seen.AddRange(page.Items.Select(i => i.Id));
            after = page.NextCursor is null ? null : ObjectId.Parse(page.NextCursor);
        } while (after is not null);

        Assert.Equal(TestData.SeedResumes, seen.Count);
        Assert.Equal(seen.OrderDescending(StringComparer.Ordinal), seen); // ObjectId зростає з часом → нові спочатку
    }

    [Fact]
    public async Task Skill_filter_uses_elemMatch_semantics_and_text_search_uses_the_text_index()
    {
        var queries = Get<IResumeQueries>();

        // Андрій: C# 5 років, Docker 5 років. Без $elemMatch умова «C# і ≥ 6 років» спрацювала б
        // на різних елементах масиву; з $elemMatch — лише Олена (C# 7).
        var senior = await queries.GetListAsync(new ResumeListFilter("C#", 6, null, null, null), null, 10, CancellationToken.None);
        Assert.Equal(["Олена Кравець"], senior.Items.Select(i => i.CandidateFullName));

        var text = await queries.GetListAsync(new ResumeListFilter(null, null, "мікросервіси", null, null), null, 10, CancellationToken.None);
        Assert.Equal(["Олена Кравець"], text.Items.Select(i => i.CandidateFullName));

        var combined = await queries.GetListAsync(new ResumeListFilter("Docker", null, null, CandidateSource.Referral, "azure"), null, 10, CancellationToken.None);
        Assert.Equal(["Андрій Бондар"], combined.Items.Select(i => i.CandidateFullName));
    }

    [Fact]
    public async Task List_projection_returns_only_summary_fields_as_dto()
    {
        var page = await Get<IResumeQueries>().GetListAsync(new ResumeListFilter(null, null, null, null, null),
            null, 10, CancellationToken.None);

        var petro = page.Items.Single(i => i.CandidateId == 8);
        Assert.Equal(TestData.PetroResumeId.ToString(), petro.Id);
        Assert.Empty(petro.Tags);           // у документі Лаб. 01 tags немає → []
        Assert.Null(petro.Headline);
        Assert.Equal(0, petro.Version);     // і version немає → 0
    }

    [Fact]
    public async Task Facet_page_and_total_count_come_from_one_pipeline()
    {
        var queries = Get<IInterviewNoteQueries>();

        var page = await queries.GetListAsync(new InterviewNoteListFilter(TestData.OlenaResumeId.ToString(), null, null, null, null),
            page: 2, pageSize: 2, CancellationToken.None);

        Assert.Equal(3, page.TotalCount);        // кількість у БД за фільтром, а не на сторінці
        Assert.Equal(2, page.TotalPages);
        var last = Assert.Single(page.Items);    // нові спочатку → на 2-й сторінці найстаріша
        Assert.Equal(TestData.OlenaRound1NoteId.ToString(), last.Id);
        Assert.Equal((2, 8.7), (last.CommentsCount, last.TotalScore));
    }

    [Fact]
    public async Task Aggregations_match_the_lab01_queries()
    {
        var topSkills = await Get<IResumeQueries>().GetTopSkillsAsync(3, CancellationToken.None);
        Assert.Equal(new SkillStatDto("Docker", 3, 4.3), topSkills[0]);

        var stats = await Get<IInterviewNoteQueries>().GetVacancyStatsAsync(CancellationToken.None);
        var senior = stats.Single(s => s.VacancyId == 1);
        Assert.Equal((2, 8.85), (senior.Rounds, senior.AverageTotal));
        Assert.Equal(new Dictionary<string, int> { ["Hire"] = 1, ["StrongHire"] = 1 }, senior.Recommendations);
    }

    [Fact]
    public async Task Read_side_returns_unknown_sections_as_plain_json_values()
    {
        var dto = (await Get<IResumeQueries>().GetByIdAsync(TestData.OlenaResumeId, CancellationToken.None))!;

        Assert.Equal(["certifications", "education", "experience", "languages", "latestAssessment", "publications"],
            dto.AdditionalSections.Keys.Order());
        var experience = Assert.IsAssignableFrom<IList<object?>>(dto.AdditionalSections["experience"]);
        Assert.Equal(2, experience.Count);
    }
}
