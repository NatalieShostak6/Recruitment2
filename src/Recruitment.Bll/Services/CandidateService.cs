using System.Data;
using AutoMapper;
using Microsoft.Extensions.Logging;
using Recruitment.Bll.Dtos;
using Recruitment.Dal;
using Recruitment.Domain.Exceptions;
using Recruitment.Domain.Models;

namespace Recruitment.Bll.Services;

public interface ICandidateService
{
    Task<IReadOnlyList<CandidateDto>> GetAllAsync(CancellationToken cancellationToken);
    Task<CandidateDto> GetByIdAsync(long id, CancellationToken cancellationToken);
    Task<CandidateDto> CreateAsync(CreateCandidateDto dto, CancellationToken cancellationToken);
    Task<CandidateDto> UpdateAsync(long id, UpdateCandidateDto dto, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}

public sealed class CandidateService : ICandidateService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly ILogger<CandidateService> _logger;

    public CandidateService(IUnitOfWork unitOfWork, IMapper mapper, ILogger<CandidateService> logger)
    {
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CandidateDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        var candidates = await _unitOfWork.Candidates.GetAllAsync(cancellationToken);
        return _mapper.Map<IReadOnlyList<CandidateDto>>(candidates);
    }

    public async Task<CandidateDto> GetByIdAsync(long id, CancellationToken cancellationToken)
    {
        var candidate = await _unitOfWork.Candidates.GetWithProfileAsync(id, cancellationToken)
            ?? throw new NotFoundException("Candidate", id);
        return _mapper.Map<CandidateDto>(candidate);
    }

    /// <summary>Кандидат і його профіль створюються в ОДНІЙ транзакції (Candidates + CandidateProfiles).</summary>
    public async Task<CandidateDto> CreateAsync(CreateCandidateDto dto, CancellationToken cancellationToken)
    {
        var candidate = _mapper.Map<Candidate>(dto);
        candidate.Email = candidate.Email.Trim();
        candidate.CreatedBy ??= AuditDefaults.Actor;
        var profile = candidate.Profile ?? new CandidateProfile();

        var id = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Правило з даними з БД: один email = один кандидат. Гонку між перевіркою і вставкою
            // додатково закриває унікальний індекс UX_Candidates_Email (2601 -> 409).
            if (await _unitOfWork.Candidates.EmailExistsAsync(candidate.Email, ct))
            {
                throw new BusinessConflictException("A candidate with this email already exists.", "duplicate_email");
            }

            var newId = await _unitOfWork.Candidates.AddAsync(candidate, ct);
            profile.CandidateId = newId;
            await _unitOfWork.Candidates.AddProfileAsync(profile, ct);
            return newId;
        }, IsolationLevel.ReadCommitted, cancellationToken);

        _logger.LogInformation("Candidate {CandidateId} created", id);
        return await GetByIdAsync(id, cancellationToken);
    }

    /// <summary>Оновлення з оптимістичною конкурентністю (ROWVERSION).</summary>
    public async Task<CandidateDto> UpdateAsync(long id, UpdateCandidateDto dto, CancellationToken cancellationToken)
    {
        var rowVersion = DecodeRowVersion(dto.RowVersion);

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var candidate = await _unitOfWork.Candidates.GetWithProfileAsync(id, ct)
                ?? throw new NotFoundException("Candidate", id);

            _mapper.Map(dto, candidate);
            candidate.RowVersion = rowVersion;
            candidate.UpdatedBy ??= AuditDefaults.Actor;

            if (!await _unitOfWork.Candidates.UpdateAsync(candidate, ct))
            {
                throw new BusinessConflictException(
                    "The candidate was modified by another user. Reload it and retry with the new rowVersion.",
                    "concurrency_conflict");
            }

            if (dto.Profile is not null)
            {
                var profile = _mapper.Map<CandidateProfile>(dto.Profile);
                profile.CandidateId = id;

                if (candidate.Profile is null)
                {
                    await _unitOfWork.Candidates.AddProfileAsync(profile, ct);
                }
                else
                {
                    await _unitOfWork.Candidates.UpdateProfileAsync(profile, ct);
                }
            }
        }, IsolationLevel.ReadCommitted, cancellationToken);

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            _ = await _unitOfWork.Candidates.GetByIdAsync(id, ct) ?? throw new NotFoundException("Candidate", id);

            if (await _unitOfWork.Candidates.HasActiveApplicationsAsync(id, ct))
            {
                throw new BusinessConflictException(
                    "The candidate has active applications. Close them before deleting the candidate.",
                    "candidate_has_active_applications");
            }

            await _unitOfWork.Candidates.DeleteAsync(id, ct);
        }, IsolationLevel.ReadCommitted, cancellationToken);
    }

    private static byte[] DecodeRowVersion(string value)
    {
        try
        {
            var bytes = Convert.FromBase64String(value);
            if (bytes.Length == 8)
            {
                return bytes;
            }
        }
        catch (FormatException)
        {
            // обробляється нижче
        }

        throw new ValidationException(nameof(UpdateCandidateDto.RowVersion),
            "rowVersion must be the Base64 value returned by GET /api/candidates/{id}.");
    }
}
