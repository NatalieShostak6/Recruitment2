using Grpc.Core;
using Hiring.Grpc;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;

namespace Recruitment.Api.GrpcServices;

/// <summary>
/// gRPC-API Hiring (контракт — Protos/hiring.proto) поверх тих самих сервісів BLL, що й REST-контролери.
/// Некоректний запит → INVALID_ARGUMENT тут; NotFoundException з BLL → NOT_FOUND через
/// <see cref="HiringGrpcExceptionMapper"/>. Логи, метрики, span-атрибути — у GrpcServerInterceptor (ServiceDefaults).
/// </summary>
public sealed class HiringGrpcService(IApplicationService applications, ICandidateService candidates)
    : HiringService.HiringServiceBase
{
    public const int MaxPageSize = 200;

    public override async Task<Application> GetApplication(GetApplicationRequest request, ServerCallContext context)
    {
        EnsurePositive(request.Id, "id");
        return HiringGrpcMapping.ToProto(await applications.GetByIdAsync(request.Id, context.CancellationToken));
    }

    public override async Task<Candidate> GetCandidate(GetCandidateRequest request, ServerCallContext context)
    {
        EnsurePositive(request.Id, "id");
        return HiringGrpcMapping.ToProto(await candidates.GetByIdAsync(request.Id, context.CancellationToken));
    }

    public override async Task<ListVacancyApplicationsResponse> ListVacancyApplications(
        ListVacancyApplicationsRequest request, ServerCallContext context)
    {
        EnsurePositive(request.VacancyId, "vacancy_id");
        if (request.Page < 0 || request.PageSize is < 0 or > MaxPageSize)
        {
            throw InvalidArgument($"page must be >= 0 and page_size from 0 to {MaxPageSize}.");
        }

        var page = await applications.SearchAsync(new ApplicationSearchQuery
        {
            VacancyId = request.VacancyId,
            Page = Math.Max(request.Page, 1),
            PageSize = request.PageSize == 0 ? MaxPageSize : request.PageSize,
        }, context.CancellationToken);

        return new ListVacancyApplicationsResponse
        {
            Items = { page.Items.Select(HiringGrpcMapping.ToProto) },
            Page = page.Page,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount,
        };
    }

    private static void EnsurePositive(long value, string field)
    {
        if (value <= 0)
        {
            throw InvalidArgument($"{field} must be a positive number, got {value}.");
        }
    }

    private static RpcException InvalidArgument(string detail) => new(new Status(StatusCode.InvalidArgument, detail));
}
