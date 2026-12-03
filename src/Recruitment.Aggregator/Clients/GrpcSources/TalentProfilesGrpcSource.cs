using Recruitment.Grpc.Common;
using TalentProfiles.Grpc;

namespace Recruitment.Aggregator.Clients.GrpcSources;

/// <summary>talent-profiles-api через gRPC (talent.proto).</summary>
public sealed class TalentProfilesGrpcSource(TalentProfilesService.TalentProfilesServiceClient client, GrpcUnary grpc)
    : ITalentProfilesSource
{
    public async Task<IReadOnlyList<TalentInterviewNote>?> GetInterviewNotesAsync(long applicationId,
        CancellationToken cancellationToken)
    {
        var response = await grpc.CallAsync(options => client.ListApplicationInterviewsAsync(
            new ListApplicationInterviewsRequest { ApplicationId = applicationId }, options), cancellationToken);
        return response?.Notes.Select(ToRecord).ToList();
    }

    public async Task<TalentResume?> GetResumeAsync(string id, CancellationToken cancellationToken) =>
        await grpc.CallAsync(options => client.GetResumeAsync(new GetResumeRequest { Id = id }, options),
            cancellationToken) is { } resume
            ? ToRecord(resume)
            : null;

    /// <summary>На відміну від REST, сервер сам вибирає одну вакансію — по мережі йде лише потрібний рядок.</summary>
    public async Task<IReadOnlyList<TalentVacancyStats>?> GetInterviewStatsAsync(long? vacancyId,
        CancellationToken cancellationToken)
    {
        var request = new GetInterviewStatsRequest();
        if (vacancyId is { } id)
        {
            request.VacancyId = id;
        }

        var response = await grpc.CallAsync(options => client.GetInterviewStatsAsync(request, options), cancellationToken);
        return response?.Stats
            .Select(s => new TalentVacancyStats(s.VacancyId, s.VacancyTitle, s.Rounds, s.AverageTotal,
                s.Recommendations.ToDictionary()))
            .ToList();
    }

    internal static TalentInterviewNote ToRecord(InterviewNote note) => new(
        note.Id,
        note.ApplicationId,
        note.ResumeId,
        note.VacancyTitle,
        note.Round,
        ProtoEnum.Name(note.Stage) ?? "",
        note.InterviewerName,
        note.TotalScore,
        ProtoEnum.Name(note.Recommendation) ?? "",
        note.CommentsCount,
        note.CreatedAt.ToDateTime());

    internal static TalentResume ToRecord(Resume resume) => new(
        resume.Id,
        resume.CandidateId,
        resume.CandidateFullName,
        resume.HasHeadline ? resume.Headline : null,
        resume.HasSummary ? resume.Summary : null,
        resume.Skills.Select(s => new TalentSkill(s.Name, s.HasYears ? s.Years : null, ProtoEnum.Name(s.Level))).ToList(),
        resume.Tags.ToList());
}
