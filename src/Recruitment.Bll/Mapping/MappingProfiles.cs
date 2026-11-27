using AutoMapper;
using Recruitment.Bll.Dtos;
using Recruitment.Domain.Models;

namespace Recruitment.Bll.Mapping;

/// <summary>Мапінг агрегату «Кандидат».</summary>
public sealed class CandidateMappingProfile : Profile
{
    public CandidateMappingProfile()
    {
        // Модель -> DTO відповіді
        CreateMap<Candidate, CandidateDto>()
            .ForMember(d => d.RowVersion, o => o.MapFrom(s =>
                s.RowVersion == null ? null : Convert.ToBase64String(s.RowVersion)));
        CreateMap<CandidateProfile, CandidateProfileDto>();

        // DTO запиту -> модель. MemberList.Source: перевіряємо, що КОЖНЕ поле запиту кудись потрапляє;
        // службові поля моделі (Id, CreatedAt, RowVersion ...) заповнює сервіс/БД.
        CreateMap<CandidateProfileInputDto, CandidateProfile>(MemberList.Source);

        CreateMap<CreateCandidateDto, Candidate>(MemberList.Source)
            .ForMember(d => d.CreatedBy, o => o.MapFrom(s => s.Actor));

        CreateMap<UpdateCandidateDto, Candidate>(MemberList.Source)
            .ForMember(d => d.UpdatedBy, o => o.MapFrom(s => s.Actor))
            .ForMember(d => d.Profile, o => o.Ignore())
            .ForMember(d => d.RowVersion, o => o.Ignore())
            .ForSourceMember(s => s.Profile, o => o.DoNotValidate())
            .ForSourceMember(s => s.RowVersion, o => o.DoNotValidate());
    }
}

/// <summary>Мапінг вакансій.</summary>
public sealed class VacancyMappingProfile : Profile
{
    public VacancyMappingProfile()
    {
        CreateMap<Vacancy, VacancyDto>();
        CreateMap<CreateVacancyDto, Vacancy>(MemberList.Source);
        CreateMap<UpdateVacancyDto, Vacancy>(MemberList.Source);
    }
}

/// <summary>Мапінг агрегату «Заявка».</summary>
public sealed class ApplicationMappingProfile : Profile
{
    public ApplicationMappingProfile()
    {
        CreateMap<JobApplication, ApplicationDto>();
        CreateMap<JobApplication, ApplicationDetailsDto>();
        CreateMap<StageHistoryEntry, StageHistoryDto>();
        CreateMap<Offer, OfferDto>()
            .ForMember(d => d.StartDate, o => o.MapFrom(s => DateOnly.FromDateTime(s.StartDate)));
        CreateMap<ApplicationBoardItem, ApplicationBoardItemDto>();
    }
}
