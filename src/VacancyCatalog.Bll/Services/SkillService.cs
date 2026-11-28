using AutoMapper;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Specifications;
using VacancyCatalog.Dal;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Bll.Services;

public interface ISkillService
{
    Task<IReadOnlyList<SkillDto>> GetAllAsync(SkillCategory? category, CancellationToken cancellationToken);
    Task<SkillDto> GetByIdAsync(long id, CancellationToken cancellationToken);
    Task<SkillDto> CreateAsync(CreateSkillDto input, CancellationToken cancellationToken);
    Task<IReadOnlyList<VacancySkillMatchDto>> GetVacanciesAsync(long skillId, SkillVacanciesQuery query,
        CancellationToken cancellationToken);
}

public sealed class SkillService(IUnitOfWork unitOfWork, IMapper mapper) : ISkillService
{
    public async Task<IReadOnlyList<SkillDto>> GetAllAsync(SkillCategory? category,
        CancellationToken cancellationToken) =>
        mapper.Map<List<SkillDto>>(await unitOfWork.Skills.ListAsync(new SkillsSpec(category), cancellationToken));

    public async Task<SkillDto> GetByIdAsync(long id, CancellationToken cancellationToken) =>
        mapper.Map<SkillDto>(await unitOfWork.Skills.GetByIdAsync(id, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(Skill), id));

    public async Task<SkillDto> CreateAsync(CreateSkillDto input, CancellationToken cancellationToken)
    {
        var name = input.Name.Trim();
        if (await unitOfWork.Skills.FirstOrDefaultAsync(new SkillByNameSpec(name), cancellationToken) is not null)
        {
            throw new ConflictException($"Skill '{name}' already exists.", "skill_exists");
        }

        var skill = new Skill(name, input.Category);
        await unitOfWork.Skills.AddAsync(skill, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return mapper.Map<SkillDto>(skill);
    }

    public async Task<IReadOnlyList<VacancySkillMatchDto>> GetVacanciesAsync(long skillId,
        SkillVacanciesQuery query, CancellationToken cancellationToken)
    {
        _ = await unitOfWork.Skills.GetByIdAsync(skillId, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(Skill), skillId);

        var matches = await unitOfWork.VacancySkills.FindVacanciesBySkillAsync(skillId, query.MinLevel,
            query.MandatoryOnly, query.OpenOnly, query.AddedSince, cancellationToken);
        return mapper.Map<List<VacancySkillMatchDto>>(matches);
    }
}
