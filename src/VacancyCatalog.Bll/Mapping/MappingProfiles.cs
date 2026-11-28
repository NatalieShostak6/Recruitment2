using AutoMapper;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.ReadModels;

namespace VacancyCatalog.Bll.Mapping;

// AutoMapper лише ПРОЄКТУЄ сутності в DTO відповіді. Зворотний напрям (DTO → сутність) свідомо
// не мапиться: сутності мають приватні setter-и, і зміни проходять через їхні методи з бізнес-правилами.
// Плоскі поля (CompanyName, DepartmentName, SkillName, ProfileLogoUrl) AutoMapper заповнює
// за конвенцією flattening: Company.Name → CompanyName.

public sealed class VacancyMappingProfile : Profile
{
    public VacancyMappingProfile()
    {
        CreateMap<Vacancy, VacancyListItemDto>();
        CreateMap<Vacancy, VacancyDetailsDto>();
        CreateMap<VacancySkill, VacancySkillDto>();
    }
}

public sealed class CompanyMappingProfile : Profile
{
    public CompanyMappingProfile()
    {
        CreateMap<Company, CompanySummaryDto>();
        CreateMap<CompanyProfile, CompanyProfileDto>();
        CreateMap<Department, DepartmentDto>();
        CreateMap<Company, CompanyDetailsDto>()
            // Вакансії заповнює сервіс — лише якщо їх справді завантажили (explicit loading), інакше null.
            .ForMember(d => d.Vacancies, o => o.Ignore());
    }
}

public sealed class SkillMappingProfile : Profile
{
    public SkillMappingProfile()
    {
        CreateMap<Skill, SkillDto>();
        CreateMap<VacancySkillMatch, VacancySkillMatchDto>();
    }
}
