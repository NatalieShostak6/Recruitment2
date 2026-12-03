using Grpc.Core;
using MediatR;
using Recruitment.Grpc.Common;
using Recruitment.ServiceDefaults.Caching;
using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.InterviewNotes.Queries.GetInterviewNotesList;
using TalentProfiles.Application.InterviewNotes.Queries.GetVacancyInterviewStats;
using TalentProfiles.Application.Resumes;
using TalentProfiles.Application.Resumes.Queries.GetResumeById;
using TalentProfiles.Grpc;
using TalentProfiles.WebApi.Caching;

namespace TalentProfiles.WebApi.GrpcServices;

/// <summary>
/// gRPC-API Talent Profiles (контракт — Protos/talent.proto). Як і контролери, працює лише через MediatR (ISender):
/// валідація, логування й обробка винятків — ті самі behaviors. Помилки → статуси gRPC через
/// <see cref="TalentGrpcExceptionMapper"/>.
/// <para>
/// Кешування на рівні gRPC-сервісу: нотатки заявки (те, що потрібно картці заявки в Aggregator) кешуються тут, під
/// ключем <c>talent:application:{id}:interviews</c>; інвалідацію виконує <see cref="InterviewNotesCacheBehavior{TRequest,TResponse}"/>
/// після кожної команди над нотатками. Статистика кешується глибше — у pipeline MediatR (спільна з REST).
/// </para>
/// </summary>
public sealed class TalentGrpcService(ISender sender, ITwoLevelCache cache) : TalentProfilesService.TalentProfilesServiceBase
{
    public override async Task<ListApplicationInterviewsResponse> ListApplicationInterviews(
        ListApplicationInterviewsRequest request, ServerCallContext context)
    {
        if (request.ApplicationId <= 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument,
                $"application_id must be a positive number, got {request.ApplicationId}."));
        }

        var notes = await cache.GetOrCreateAsync(TalentCache.ApplicationInterviews(request.ApplicationId),
            async token => (IReadOnlyList<InterviewNoteSummaryDto>?)(await sender.Send(
                new GetInterviewNotesListQuery(ApplicationId: request.ApplicationId, PageSize: ValidationRules.MaxPageSize),
                token)).Items,
            TalentCache.ApplicationInterviewsPolicy, context.CancellationToken);

        return new ListApplicationInterviewsResponse
        {
            Notes = { notes!.OrderBy(n => n.Round).Select(TalentGrpcMapping.ToProto) },
        };
    }

    public override async Task<Resume> GetResume(GetResumeRequest request, ServerCallContext context) =>
        // Некоректний ObjectId відхиляє валідатор запиту (ValidationBehavior) → INVALID_ARGUMENT.
        TalentGrpcMapping.ToProto(await sender.Send(new GetResumeByIdQuery(request.Id), context.CancellationToken));

    public override async Task<GetInterviewStatsResponse> GetInterviewStats(GetInterviewStatsRequest request,
        ServerCallContext context)
    {
        var stats = await sender.Send(new GetVacancyInterviewStatsQuery(), context.CancellationToken);
        return new GetInterviewStatsResponse
        {
            // Кешується ОДИН список (усі вакансії); вибірка однієї вакансії — у пам'яті, з того самого запису кешу.
            Stats =
            {
                stats.Where(s => !request.HasVacancyId || s.VacancyId == request.VacancyId)
                    .Select(TalentGrpcMapping.ToProto),
            },
        };
    }
}

/// <summary>DTO Application → повідомлення protobuf; enum — за іменем, <c>null</c> → поле не задано.</summary>
internal static class TalentGrpcMapping
{
    public static InterviewNote ToProto(InterviewNoteSummaryDto dto) => new()
    {
        Id = dto.Id,
        ApplicationId = dto.ApplicationId,
        ResumeId = dto.ResumeId,
        VacancyTitle = dto.VacancyTitle,
        Round = dto.Round,
        Stage = ProtoEnum.Parse<InterviewStage>(dto.Stage.ToString()),
        InterviewerName = dto.InterviewerName,
        TotalScore = dto.TotalScore,
        Recommendation = ProtoEnum.Parse<Recommendation>(dto.Recommendation.ToString()),
        CommentsCount = dto.CommentsCount,
        CreatedAt = ProtoTime.ToTimestamp(dto.CreatedAt),
    };

    public static Resume ToProto(ResumeDto dto)
    {
        var resume = new Resume
        {
            Id = dto.Id,
            CandidateId = dto.CandidateId,
            CandidateFullName = dto.CandidateFullName,
            Tags = { dto.Tags },
        };

        if (dto.Headline is not null)
        {
            resume.Headline = dto.Headline;
        }

        if (dto.Summary is not null)
        {
            resume.Summary = dto.Summary;
        }

        foreach (var skill in dto.Skills)
        {
            var item = new ResumeSkill { Name = skill.Name, Level = ProtoEnum.Parse<SkillLevel>(skill.Level?.ToString()) };
            if (skill.Years is { } years)
            {
                item.Years = years;
            }

            resume.Skills.Add(item);
        }

        return resume;
    }

    public static VacancyInterviewStats ToProto(VacancyInterviewStatsDto dto) => new()
    {
        VacancyId = dto.VacancyId,
        VacancyTitle = dto.VacancyTitle,
        Rounds = dto.Rounds,
        AverageTotal = dto.AverageTotal,
        Recommendations = { dto.Recommendations.ToDictionary() },
    };
}
