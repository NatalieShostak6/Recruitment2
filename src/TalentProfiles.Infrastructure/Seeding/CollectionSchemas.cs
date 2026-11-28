namespace TalentProfiles.Infrastructure.Seeding;

/// <summary>
/// JSON Schema валідатори колекцій — ті самі, що створює скрипт Лаб. 01 (<c>project3-talent-profiles</c>).
/// Схема навмисно нежорстка (без <c>additionalProperties: false</c>): перевіряються лише ключові поля, решту
/// структури кожен документ формує вільно. <c>validationLevel: moderate</c> не ламає вже наявні документи.
/// </summary>
internal static class CollectionSchemas
{
    public static readonly BsonDocument Resumes = BsonDocument.Parse("""
        {
          "$jsonSchema": {
            "bsonType": "object",
            "required": ["candidateId", "candidateFullName", "source", "skills"],
            "properties": {
              "candidateId": { "bsonType": "number", "description": "Id кандидата з HiringDb. Логічне посилання на іншу БД, без FK." },
              "candidateFullName": { "bsonType": "string" },
              "source": { "enum": ["Website", "Referral", "LinkedIn", "JobBoard", "Event"] },
              "skills": {
                "bsonType": "array",
                "items": {
                  "bsonType": "object",
                  "required": ["name"],
                  "properties": {
                    "name": { "bsonType": "string" },
                    "years": { "bsonType": "number", "minimum": 0, "maximum": 60 }
                  }
                }
              }
            }
          }
        }
        """);

    public static readonly BsonDocument InterviewNotes = BsonDocument.Parse("""
        {
          "$jsonSchema": {
            "bsonType": "object",
            "required": ["applicationId", "resumeId", "round", "interviewer"],
            "properties": {
              "applicationId": { "bsonType": "number" },
              "round": { "bsonType": "number", "minimum": 1, "maximum": 10 },
              "recommendation": { "enum": ["StrongHire", "Hire", "Hold", "NoHire"] }
            }
          }
        }
        """);
}
