using FluentValidation;
using MediatR;
using MongoDB.Bson;
using Recruitment.ServiceDefaults.Caching;
using TalentProfiles.Application.Common.Exceptions;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.InterviewNotes.Commands.AddInterviewComment;
using TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Commands.DeleteInterviewNote;
using TalentProfiles.Application.InterviewNotes.Commands.UpdateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Queries.GetVacancyInterviewStats;
using TalentProfiles.Domain.Exceptions;

namespace TalentProfiles.WebApi.Caching;

/// <summary>
/// Кеш у pipeline MediatR (найближчий до обробника behavior, після валідації). Шар Application про кеш не знає —
/// behavior реєструє WebApi, тож правило залежностей Clean Architecture не порушується.
/// <list type="bullet">
/// <item><see cref="GetVacancyInterviewStatsQuery"/> — cache-aside: L1 → Redis → aggregation pipeline MongoDB.
/// Ним користуються і REST (/api/interview-notes/stats/by-vacancy), і gRPC.</item>
/// <item>Команди над нотатками — після успішного запису інвалідують статистику, кешовані нотатки заявки (gRPC) і
/// повідомляють Aggregator про зміну співбесід вакансії (Redis pub/sub).</item>
/// </list>
/// </summary>
public sealed class InterviewNotesCacheBehavior<TRequest, TResponse>(ITwoLevelCache cache, IInterviewNoteQueries notes)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        switch (request)
        {
            case GetVacancyInterviewStatsQuery:
                var stats = await cache.GetOrCreateAsync(TalentCache.InterviewStats,
                    async token => (IReadOnlyList<VacancyInterviewStatsDto>)(object)(await next(token))!,
                    TalentCache.InterviewStatsPolicy, cancellationToken);
                return (TResponse)stats!;

            case CreateInterviewNoteCommand create:
                return await WriteAsync(next, cancellationToken, _ => (create.ApplicationId, create.VacancyId, true),
                    "InterviewNoteCreated");

            case UpdateInterviewNoteCommand:
                return await WriteAsync(next, cancellationToken,
                    response => response is InterviewNoteDto note ? (note.ApplicationId, note.VacancyId, true) : null,
                    "InterviewNoteUpdated");

            case AddInterviewCommentCommand:
                // Коментар не змінює оцінок — статистика актуальна; змінилась лише кількість коментарів нотатки.
                return await WriteAsync(next, cancellationToken,
                    response => response is InterviewNoteDto note ? (note.ApplicationId, note.VacancyId, false) : null,
                    "InterviewCommentAdded");

            case DeleteInterviewNoteCommand delete:
                // Після видалення заявку нотатки вже не дізнатись — читаємо до запису (Id валідний: ValidationBehavior).
                var existing = ObjectId.TryParse(delete.Id, out var id) ? await notes.GetByIdAsync(id, cancellationToken) : null;
                return await WriteAsync(next, cancellationToken,
                    _ => existing is null ? null : (existing.ApplicationId, existing.VacancyId, true),
                    "InterviewNoteDeleted");

            default:
                return await next(cancellationToken);
        }
    }

    private async Task<TResponse> WriteAsync(RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken,
        Func<TResponse?, (long ApplicationId, long VacancyId, bool ScoresChanged)?> affected, string reason)
    {
        TResponse response;
        try
        {
            response = await next(cancellationToken);
        }
        catch (Exception exception) when (exception is not (ValidationException or NotFoundException
                                              or ConflictException or DomainException))
        {
            // Не відмова за правилом, а збій (зв'язок з MongoDB, скасування) — запис міг уже відбутися.
            await InvalidateAsync(affected(default), reason);
            throw;
        }

        await InvalidateAsync(affected(response), reason);
        return response;
    }

    private Task InvalidateAsync((long ApplicationId, long VacancyId, bool ScoresChanged)? affected, string reason)
    {
        if (affected is not { } change)
        {
            return cache.InvalidateAsync(TalentCache.InterviewStats, reason, CancellationToken.None);
        }

        List<string> keys = [TalentCache.ApplicationInterviews(change.ApplicationId), TalentCache.VacancyInterviews(change.VacancyId)];
        if (change.ScoresChanged)
        {
            keys.Insert(0, TalentCache.InterviewStats);
        }

        // Дані вже змінено — інвалідацію не скасовуємо навіть тоді, коли клієнт розірвав з'єднання.
        return cache.InvalidateAsync(keys, reason, CancellationToken.None);
    }
}
