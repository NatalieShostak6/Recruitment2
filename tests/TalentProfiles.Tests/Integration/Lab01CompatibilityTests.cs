using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Domain.Interfaces;
using TalentProfiles.Domain.ValueObjects;
using TalentProfiles.Infrastructure.Persistence;
using TalentProfiles.Tests.Support;

namespace TalentProfiles.Tests.Integration;

/// <summary>
/// Сервіс працює поверх бази, яку створив САМЕ скрипт Лаб. 01 (mongosh project3-talent-profiles/talent-profiles.mongodb.js):
/// старт не конфліктує з наявними індексами й валідаторами, сідінг нічого не дублює, документи читаються й оновлюються.
/// </summary>
[Collection(MongoCollection.Name)]
public sealed class Lab01CompatibilityTests(MongoFixture mongo)
{
    [Fact]
    public async Task Service_starts_on_the_lab01_database_and_reads_and_updates_its_documents()
    {
        await mongo.RunLab01ScriptAsync(); // база talent_profiles з колекціями, валідаторами, індексами й даними

        await using var provider = TestServices.Full(mongo.ConnectionString, "talent_profiles");
        await provider.StartHostedServicesAsync(); // ті самі імена й параметри індексів → без IndexOptionsConflict

        var context = provider.GetRequiredService<MongoDbContext>();
        Assert.Equal(TestData.SeedResumes, await context.Resumes.CountDocumentsAsync(FilterDefinition<Domain.Entities.Resume>.Empty));

        using var scope = provider.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IResumeQueries>();
        var repository = scope.ServiceProvider.GetRequiredService<IResumeRepository>();

        var designer = (await queries.GetByIdAsync(ObjectId.Parse("650000000000000000001004"), CancellationToken.None))!;
        Assert.Contains("portfolio", designer.AdditionalSections.Keys);

        var resume = (await repository.GetByIdAsync(ObjectId.Parse("650000000000000000001004")))!;
        resume.AddSkill(new Skill("Framer", 2));
        await repository.UpdateAsync(resume); // документ без version + JSON Schema валідатор Лаб. 01

        var stored = await context.Raw(MongoDbContext.ResumesCollection)
            .Find(new BsonDocument("_id", resume.Id)).SingleAsync();
        Assert.Equal(1, stored["version"].AsInt32);
        Assert.Equal(2, stored["portfolio"]["caseStudies"].AsBsonArray.Count); // секція поза моделлю на місці
        Assert.Equal("Framer", stored["skills"].AsBsonArray.Last()["name"].AsString);
    }
}
