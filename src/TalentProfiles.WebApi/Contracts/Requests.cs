using TalentProfiles.Application.Resumes;
using TalentProfiles.Domain.Enums;

namespace TalentProfiles.WebApi.Contracts;

// Тіла запитів для змін ІСНУЮЧИХ документів. Id береться з маршруту, а очікувана версія — із заголовка If-Match,
// тому в тілі їх немає. Команду з тіла й маршруту збирає AutoMapper (ApiMappingProfile).

/// <summary>Нова «шапка» резюме (PUT — повна заміна цих полів).</summary>
public sealed record UpdateResumeRequest(
    string CandidateFullName,
    string? CandidateEmail,
    string? Headline,
    string? Summary,
    ContactInput? Contact,
    IReadOnlyList<string>? Tags);

/// <summary>Навичка, яку треба додати до резюме.</summary>
public sealed record AddSkillRequest(string Name, int? Years, SkillLevel? Level);

/// <summary>Переоцінка раунду співбесіди.</summary>
/// <param name="Round">Номер раунду 1–10 (унікальний у межах заявки).</param>
/// <param name="Stage">Screening, Technical або Final.</param>
/// <param name="Scores">Оцінки 0–10 за критеріями, наприклад { "technical": 9, "communication": 8 }.</param>
/// <param name="Recommendation">StrongHire (лише з total ≥ 8), Hire, Hold або NoHire.</param>
public sealed record UpdateInterviewNoteRequest(
    int Round,
    InterviewStage Stage,
    IReadOnlyDictionary<string, double> Scores,
    Recommendation Recommendation);

/// <summary>Коментар до нотатки.</summary>
public sealed record AddCommentRequest(string Author, string Text);

/// <summary>Відповідь 201: Id створеного документа — рядковий ObjectId (його ж містить заголовок Location).</summary>
public sealed record CreatedResponse(string Id);
