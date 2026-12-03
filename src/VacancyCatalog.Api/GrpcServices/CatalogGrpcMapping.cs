using Recruitment.Grpc.Common;
using Recruitment.ServiceDefaults.Grpc;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Grpc;
// Псевдонім не «Domain»: усередині namespace VacancyCatalog.* це ім'я вже означає namespace VacancyCatalog.Domain.
using Model = VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Api.GrpcServices;

/// <summary>
/// DTO BLL → повідомлення protobuf. Ті самі DTO, що й у REST (і в кеші), — gRPC лише інший формат відповіді.
/// Enum зіставляються за ІМЕНЕМ (у proto значення зсунуті на 1 через UNSPECIFIED = 0, тож приведення числом було б
/// помилкою); <c>null</c> → поле не задано (wrapper-повідомлення, optional).
/// </summary>
internal static class CatalogGrpcMapping
{
    public static Vacancy ToProto(VacancyDetailsDto dto)
    {
        var vacancy = new Vacancy
        {
            Id = dto.Id,
            Title = dto.Title,
            Slug = dto.Slug,
            Company = new Company
            {
                Id = dto.Company.Id,
                Name = dto.Company.Name,
                Slug = dto.Company.Slug,
                Industry = dto.Company.Industry,
            },
            Department = dto.Department is { } department ? new Department { Id = department.Id, Name = department.Name } : null,
            Seniority = ToProto<Model.SeniorityLevel, SeniorityLevel>(dto.SeniorityLevel),
            EmploymentType = ToProto<Model.EmploymentType, EmploymentType>(dto.EmploymentType),
            WorkMode = ToProto<Model.WorkMode, WorkMode>(dto.WorkMode),
            SalaryMin = DecimalValue.FromDecimal(dto.SalaryMin),
            SalaryMax = DecimalValue.FromDecimal(dto.SalaryMax),
            Currency = ToProto<Model.Currency, Currency>(dto.Currency),
            IsOpen = dto.IsOpen,
            PublishedAt = ProtoTime.ToTimestamp(dto.PublishedAt),
            CreatedAt = ProtoTime.ToTimestamp(dto.CreatedAt),
            UpdatedAt = ProtoTime.ToTimestamp(dto.UpdatedAt),
            Skills =
            {
                dto.Skills.Select(s => new VacancySkill
                {
                    SkillId = s.SkillId,
                    SkillName = s.SkillName,
                    Category = ToProto<Model.SkillCategory, SkillCategory>(s.SkillCategory),
                    RequiredLevel = ToProto<Model.SkillLevel, SkillLevel>(s.RequiredLevel),
                    IsMandatory = s.IsMandatory,
                }),
            },
        };

        // optional string: присвоєння null кидає виняток — «не задано» означає просто не присвоювати.
        if (dto.City is not null)
        {
            vacancy.City = dto.City;
        }

        if (dto.Description is not null)
        {
            vacancy.Description = dto.Description;
        }

        return vacancy;
    }

    public static Skill ToProto(SkillDto dto) => new()
    {
        Id = dto.Id,
        Name = dto.Name,
        Category = ToProto<Model.SkillCategory, SkillCategory>(dto.Category),
    };

    /// <summary>Категорія із запиту; UNSPECIFIED (не входить у домен) → <c>null</c>.</summary>
    public static Model.SkillCategory? ToDomain(SkillCategory category) =>
        Enum.TryParse<Model.SkillCategory>(category.ToString(), ignoreCase: true, out var value) ? value : null;

    /// <summary><c>Currency.USD</c> → <c>Currency.Usd</c> (CURRENCY_USD), <c>WorkMode.Remote</c> → <c>WorkMode.Remote</c>.</summary>
    public static TProto ToProto<TDomain, TProto>(TDomain value)
        where TDomain : struct, Enum
        where TProto : struct, Enum =>
        Enum.Parse<TProto>(value.ToString(), ignoreCase: true);
}
