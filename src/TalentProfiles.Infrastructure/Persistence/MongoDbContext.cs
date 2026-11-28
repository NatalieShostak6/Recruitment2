using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver.Core.Configuration;

namespace TalentProfiles.Infrastructure.Persistence;

/// <summary>
/// Точка доступу до MongoDB: один <see cref="MongoClient"/> на застосунок (singleton; клієнт потокобезпечний і
/// сам тримає пул з'єднань) і типізовані колекції доменних сутностей.
/// Драйвер пише свої події через <see cref="ILoggerFactory"/>: категорія <c>MongoDB.Command</c> на рівні Debug
/// показує кожну команду до БД. Так у логах видно, чи дійшов запит до бази.
/// </summary>
public sealed class MongoDbContext
{
    public const string ResumesCollection = "resumes";
    public const string InterviewNotesCollection = "interviewNotes";

    public MongoDbContext(IOptions<MongoDbOptions> options, ILoggerFactory loggerFactory)
    {
        var settings = MongoClientSettings.FromConnectionString(options.Value.ConnectionString);
        settings.ApplicationName ??= "TalentProfiles.WebApi";
        settings.LoggingSettings = new LoggingSettings(loggerFactory);

        Client = new MongoClient(settings);
        Database = Client.GetDatabase(options.Value.DatabaseName);
    }

    public IMongoClient Client { get; }
    public IMongoDatabase Database { get; }

    public IMongoCollection<Resume> Resumes => Database.GetCollection<Resume>(ResumesCollection);
    public IMongoCollection<InterviewNote> InterviewNotes => Database.GetCollection<InterviewNote>(InterviewNotesCollection);

    /// <summary>Ті самі колекції без типізації — для проєкцій і aggregation pipeline на стороні читання.</summary>
    public IMongoCollection<BsonDocument> Raw(string collectionName) => Database.GetCollection<BsonDocument>(collectionName);
}
