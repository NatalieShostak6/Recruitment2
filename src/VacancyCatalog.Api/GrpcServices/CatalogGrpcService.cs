using Grpc.Core;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Domain.Exceptions;
using VacancyCatalog.Grpc;

namespace VacancyCatalog.Api.GrpcServices;

/// <summary>
/// gRPC-API каталогу (контракт — Protos/catalog.proto). Працює через ті самі сервіси BLL, що й REST-контролери,
/// разом з їх кешувальними декораторами: картка вакансії читається з L1/Redis, а звідки саме — видно в trailer
/// <c>x-cache</c> (додає GrpcServerInterceptor з ServiceDefaults).
/// Помилки: некоректний запит → INVALID_ARGUMENT тут; EntityNotFoundException з BLL → NOT_FOUND через
/// <see cref="CatalogGrpcExceptionMapper"/>. Логи, метрики й атрибути span-ів — в interceptor, не в кожному методі.
/// </summary>
public sealed class CatalogGrpcService(IVacancyService vacancies, ISkillService skills)
    : CatalogService.CatalogServiceBase
{
    public const int MaxBatchSize = 100;

    public override async Task<Vacancy> GetVacancy(GetVacancyRequest request, ServerCallContext context)
    {
        if (request.Id <= 0)
        {
            throw InvalidArgument($"id must be a positive number, got {request.Id}.");
        }

        var vacancy = await vacancies.GetByIdAsync(request.Id, context.CancellationToken);
        return CatalogGrpcMapping.ToProto(vacancy);
    }

    public override async Task<GetVacanciesByIdsResponse> GetVacanciesByIds(GetVacanciesByIdsRequest request,
        ServerCallContext context)
    {
        var ids = request.Ids.Distinct().ToList();
        if (ids.Count is 0 or > MaxBatchSize)
        {
            throw InvalidArgument($"ids must contain from 1 to {MaxBatchSize} distinct values, got {ids.Count}.");
        }

        if (ids.Where(id => id <= 0).ToList() is { Count: > 0 } invalid)
        {
            throw InvalidArgument($"ids must be positive numbers, got {string.Join(", ", invalid)}.");
        }

        var response = new GetVacanciesByIdsResponse();
        foreach (var id in ids)
        {
            // Послідовно: scoped DbContext не підтримує паралельних запитів; більшість карток і так у кеші.
            try
            {
                response.Vacancies.Add(CatalogGrpcMapping.ToProto(
                    await vacancies.GetByIdAsync(id, context.CancellationToken)));
            }
            catch (EntityNotFoundException)
            {
                response.MissingIds.Add(id);
            }
        }

        return response;
    }

    public override async Task<ListSkillsResponse> ListSkills(ListSkillsRequest request, ServerCallContext context)
    {
        VacancyCatalog.Domain.Entities.SkillCategory? category = null;
        if (request.HasCategory)
        {
            category = CatalogGrpcMapping.ToDomain(request.Category)
                       ?? throw InvalidArgument("category must be a concrete value when set (not UNSPECIFIED).");
        }

        var list = await skills.GetAllAsync(category, context.CancellationToken);
        return new ListSkillsResponse { Skills = { list.Select(CatalogGrpcMapping.ToProto) } };
    }

    private static RpcException InvalidArgument(string detail) => new(new Status(StatusCode.InvalidArgument, detail));
}
