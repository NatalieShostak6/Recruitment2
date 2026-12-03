using Hiring.Grpc;
using Recruitment.Grpc.Common;

namespace Recruitment.Aggregator.Clients.GrpcSources;

/// <summary>recruitment-api через gRPC (hiring.proto): ті самі записи, що й з REST (статуси — рядками).</summary>
public sealed class HiringGrpcSource(HiringService.HiringServiceClient client, GrpcUnary grpc) : IHiringSource
{
    public async Task<HiringApplication?> GetApplicationAsync(long id, CancellationToken cancellationToken) =>
        await grpc.CallAsync(options => client.GetApplicationAsync(new GetApplicationRequest { Id = id }, options),
            cancellationToken) is { } application
            ? ToRecord(application)
            : null;

    public async Task<HiringCandidate?> GetCandidateAsync(long id, CancellationToken cancellationToken) =>
        await grpc.CallAsync(options => client.GetCandidateAsync(new GetCandidateRequest { Id = id }, options),
            cancellationToken) is { } candidate
            ? ToRecord(candidate)
            : null;

    public async Task<IReadOnlyList<HiringBoardItem>?> GetApplicationsForVacancyAsync(long vacancyId,
        CancellationToken cancellationToken)
    {
        var page = await grpc.CallAsync(options => client.ListVacancyApplicationsAsync(
            new ListVacancyApplicationsRequest { VacancyId = vacancyId, PageSize = 200 }, options), cancellationToken);
        return page?.Items.Select(ToRecord).ToList();
    }

    internal static HiringApplication ToRecord(Application application) => new(
        application.Id,
        application.CandidateId,
        application.VacancyId,
        application.VacancyTitle,
        application.CompanyName,
        ProtoEnum.Name(application.Status) ?? "",
        application.HasScore ? (byte)application.Score : null,
        application.AppliedAt.ToDateTime(),
        ProtoTime.ToDateTime(application.ClosedAt),
        application.History
            .Select(h => new HiringStageChange(ProtoEnum.Name(h.FromStatus), ProtoEnum.Name(h.ToStatus) ?? "",
                h.ChangedAt.ToDateTime(), h.HasChangedBy ? h.ChangedBy : null, h.HasNote ? h.Note : null))
            .ToList(),
        application.Offer is { } offer
            ? new HiringOffer(offer.Salary.ToDecimal(), offer.Currency, offer.StartDate.ToDateOnly(),
                ProtoEnum.Name(offer.Status) ?? "", ProtoTime.ToDateTime(offer.SentAt), ProtoTime.ToDateTime(offer.RespondedAt))
            : null);

    internal static HiringCandidate ToRecord(Candidate candidate) => new(
        candidate.Id,
        candidate.Email,
        candidate.FullName,
        candidate.HasPhone ? candidate.Phone : null,
        ProtoEnum.Name(candidate.Source) ?? "",
        candidate.Profile is { } profile
            ? new HiringCandidateProfile(
                profile.HasHeadline ? profile.Headline : null,
                profile.HasLinkedInUrl ? profile.LinkedInUrl : null,
                profile.ExpectedSalary?.ToDecimal(),
                profile.Currency,
                profile.ReadyToRelocate,
                profile.NoticePeriodDays)
            : null);

    private static HiringBoardItem ToRecord(ApplicationSummary item) => new(
        item.ApplicationId,
        item.CandidateId,
        item.CandidateName,
        item.VacancyId,
        ProtoEnum.Name(item.Status) ?? "",
        item.HasScore ? (byte)item.Score : null,
        item.AppliedAt.ToDateTime(),
        item.OfferSalary?.ToDecimal(),
        ProtoEnum.Name(item.OfferStatus));
}
