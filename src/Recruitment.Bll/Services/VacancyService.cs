using AutoMapper;
using Recruitment.Bll.Dtos;
using Recruitment.Dal;
using Recruitment.Domain.Exceptions;
using Recruitment.Domain.Models;

namespace Recruitment.Bll.Services;

public interface IVacancyService
{
    Task<IReadOnlyList<VacancyDto>> GetAllAsync(bool onlyOpen, CancellationToken cancellationToken);
    Task<VacancyDto> GetByIdAsync(long id, CancellationToken cancellationToken);
    Task<VacancyDto> CreateAsync(CreateVacancyDto dto, CancellationToken cancellationToken);
    Task<VacancyDto> UpdateAsync(long id, UpdateVacancyDto dto, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}

/// <summary>CRUD над локальною копією довідника вакансій (ADO.NET-репозиторій).</summary>
public sealed class VacancyService : IVacancyService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public VacancyService(IUnitOfWork unitOfWork, IMapper mapper)
    {
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<IReadOnlyList<VacancyDto>> GetAllAsync(bool onlyOpen, CancellationToken cancellationToken) =>
        _mapper.Map<IReadOnlyList<VacancyDto>>(await _unitOfWork.Vacancies.GetAllAsync(onlyOpen, cancellationToken));

    public async Task<VacancyDto> GetByIdAsync(long id, CancellationToken cancellationToken)
    {
        var vacancy = await _unitOfWork.Vacancies.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Vacancy", id);
        return _mapper.Map<VacancyDto>(vacancy);
    }

    public async Task<VacancyDto> CreateAsync(CreateVacancyDto dto, CancellationToken cancellationToken)
    {
        // Дубль Id (у т.ч. м'яко видалений) -> PK violation 2627 -> BusinessConflictException -> 409.
        await _unitOfWork.Vacancies.AddAsync(_mapper.Map<Vacancy>(dto), cancellationToken);
        return await GetByIdAsync(dto.Id, cancellationToken);
    }

    public async Task<VacancyDto> UpdateAsync(long id, UpdateVacancyDto dto, CancellationToken cancellationToken)
    {
        var vacancy = _mapper.Map<Vacancy>(dto);
        vacancy.Id = id;

        if (!await _unitOfWork.Vacancies.UpdateAsync(vacancy, cancellationToken))
        {
            throw new NotFoundException("Vacancy", id);
        }

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            _ = await _unitOfWork.Vacancies.GetByIdForUpdateAsync(id, ct) ?? throw new NotFoundException("Vacancy", id);

            if (await _unitOfWork.Vacancies.HasActiveApplicationsAsync(id, ct))
            {
                throw new BusinessConflictException(
                    "The vacancy has active applications and cannot be deleted.", "vacancy_has_active_applications");
            }

            await _unitOfWork.Vacancies.DeleteAsync(id, ct);
        }, cancellationToken: cancellationToken);
    }
}
