using System.Data;
using AutoMapper;
using Microsoft.Extensions.Logging;
using Recruitment.Bll.Dtos;
using Recruitment.Dal;
using Recruitment.Domain.Exceptions;
using Recruitment.Domain.Models;

namespace Recruitment.Bll.Services;

public interface IApplicationService
{
    Task<PagedResultDto<ApplicationBoardItemDto>> SearchAsync(ApplicationSearchQuery query, CancellationToken cancellationToken);
    Task<ApplicationDetailsDto> GetByIdAsync(long id, CancellationToken cancellationToken);
    Task<ApplicationDetailsDto> CreateAsync(CreateApplicationDto dto, CancellationToken cancellationToken);
    Task<ApplicationDetailsDto> UpdateAsync(long id, UpdateApplicationDto dto, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
    Task ChangeStatusAsync(long id, ChangeStatusDto dto, CancellationToken cancellationToken);
    Task<OfferDto> CreateOfferAsync(long id, CreateOfferDto dto, CancellationToken cancellationToken);
    Task<HireResultDto> HireAsync(long id, HireDto dto, CancellationToken cancellationToken);
}

public sealed class ApplicationService : IApplicationService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly ILogger<ApplicationService> _logger;
    private readonly TimeProvider _timeProvider;

    public ApplicationService(IUnitOfWork unitOfWork, IMapper mapper, ILogger<ApplicationService> logger,
        TimeProvider timeProvider)
    {
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResultDto<ApplicationBoardItemDto>> SearchAsync(ApplicationSearchQuery query,
        CancellationToken cancellationToken)
    {
        var filter = new ApplicationSearchFilter(query.VacancyId, query.Status,
            string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(), query.Page, query.PageSize);

        var page = await _unitOfWork.Applications.SearchAsync(filter, cancellationToken);

        return new PagedResultDto<ApplicationBoardItemDto>
        {
            Items = _mapper.Map<IReadOnlyList<ApplicationBoardItemDto>>(page.Items),
            Page = page.Page,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount
        };
    }

    public async Task<ApplicationDetailsDto> GetByIdAsync(long id, CancellationToken cancellationToken)
    {
        var application = await _unitOfWork.Applications.GetWithDetailsAsync(id, cancellationToken)
            ?? throw new NotFoundException("Application", id);
        return _mapper.Map<ApplicationDetailsDto>(application);
    }

    /// <summary>
    /// Подання заявки: Applications + ApplicationStageHistory в одній транзакції.
    /// Назва вакансії й компанії копіюються з довідника як ЗНІМОК (політика Лаб. 01).
    /// </summary>
    public async Task<ApplicationDetailsDto> CreateAsync(CreateApplicationDto dto, CancellationToken cancellationToken)
    {
        var actor = dto.Actor ?? AuditDefaults.Actor;

        var id = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Правила з даними з БД. Неіснуючі сутності з ТІЛА запиту — помилка валідації (400),
            // а не 404: сам ресурс /api/applications існує.
            if (await _unitOfWork.Candidates.GetByIdAsync(dto.CandidateId, ct) is null)
            {
                throw new ValidationException(nameof(dto.CandidateId), $"Candidate {dto.CandidateId} does not exist.");
            }

            // UPDLOCK на вакансії: конкурентний найм (який закриває вакансію) не проскочить між перевіркою і вставкою.
            var vacancy = await _unitOfWork.Vacancies.GetByIdForUpdateAsync(dto.VacancyId, ct)
                ?? throw new ValidationException(nameof(dto.VacancyId), $"Vacancy {dto.VacancyId} does not exist.");

            if (!vacancy.IsOpen)
            {
                throw new BusinessConflictException("The vacancy is closed for new applications.", "vacancy_closed");
            }

            if (await _unitOfWork.Applications.ExistsAsync(dto.CandidateId, dto.VacancyId, ct))
            {
                throw new BusinessConflictException("The candidate has already applied for this vacancy.",
                    "duplicate_application");
            }

            var application = new JobApplication
            {
                CandidateId = dto.CandidateId,
                VacancyId = vacancy.Id,
                VacancyTitle = vacancy.Title,       // знімок
                CompanyName = vacancy.CompanyName,  // знімок
                Status = ApplicationStatuses.Applied,
                CreatedBy = actor
            };

            var newId = await _unitOfWork.Applications.AddAsync(application, ct);

            await _unitOfWork.Applications.AddHistoryAsync(new StageHistoryEntry
            {
                ApplicationId = newId,
                FromStatus = null,
                ToStatus = ApplicationStatuses.Applied,
                ChangedBy = actor,
                Note = "Заявку подано"
            }, ct);

            return newId;
        }, IsolationLevel.ReadCommitted, cancellationToken);

        _logger.LogInformation("Application {ApplicationId} created", id);
        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task<ApplicationDetailsDto> UpdateAsync(long id, UpdateApplicationDto dto, CancellationToken cancellationToken)
    {
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var application = await _unitOfWork.Applications.GetByIdAsync(id, ct)
                ?? throw new NotFoundException("Application", id);

            if (ApplicationStatuses.IsTerminal(application.Status))
            {
                throw new BusinessConflictException(
                    $"The application is closed ({application.Status}); its score cannot be changed.",
                    "application_closed");
            }

            await _unitOfWork.Applications.UpdateScoreAsync(id, dto.Score, dto.Actor ?? AuditDefaults.Actor, ct);
        }, IsolationLevel.ReadCommitted, cancellationToken);

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        if (!await _unitOfWork.Applications.DeleteAsync(id, cancellationToken))
        {
            throw new NotFoundException("Application", id);
        }
    }

    /// <summary>
    /// Зміна статусу: статусну машину перевіряє процедура usp_Application_ChangeStatus
    /// (THROW 50001 -> 404, 50002/50003 -> 409).
    /// </summary>
    public async Task ChangeStatusAsync(long id, ChangeStatusDto dto, CancellationToken cancellationToken)
    {
        var result = await _unitOfWork.Applications.ChangeStatusAsync(
            id, dto.Status, dto.Actor ?? AuditDefaults.Actor, dto.Note, cancellationToken);

        _logger.LogInformation("Application {ApplicationId}: {PreviousStatus} -> {CurrentStatus}",
            result.ApplicationId, result.PreviousStatus, result.CurrentStatus);
    }

    /// <summary>Офер: Offers + Applications(Status = Offer) + історія — процедура usp_Offer_Create.</summary>
    public async Task<OfferDto> CreateOfferAsync(long id, CreateOfferDto dto, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        var startDate = dto.StartDate!.Value;

        if (startDate < today)
        {
            throw new ValidationException(nameof(dto.StartDate), "The start date cannot be in the past.");
        }

        var offer = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await _unitOfWork.Offers.CreateViaProcedureAsync(id, dto.Salary, startDate.ToDateTime(TimeOnly.MinValue),
                dto.Currency, dto.Actor ?? AuditDefaults.Actor, ct);

            return await _unitOfWork.Offers.GetByIdAsync(id, ct);
        }, IsolationLevel.ReadCommitted, cancellationToken);

        return _mapper.Map<OfferDto>(offer);
    }

    /// <summary>
    /// ТРАНЗАКЦІЙНА БІЗНЕС-ОПЕРАЦІЯ «Найняти кандидата». В ОДНІЙ транзакції змінює 4 таблиці:
    /// <list type="number">
    /// <item>Offers — офер Sent → Accepted (Dapper);</item>
    /// <item>Applications + ApplicationStageHistory — Offer → Hired через usp_Application_ChangeStatus (Dapper, процедура);</item>
    /// <item>Vacancies — вакансію закрито (ADO.NET);</item>
    /// <item>Applications + ApplicationStageHistory — інші активні заявки на вакансію → Rejected.</item>
    /// </list>
    /// Якщо будь-який крок падає (недопустимий перехід, вакансію вже закрито тощо) — Rollback усього:
    /// або всі зміни, або жодної.
    ///
    /// Рівень ізоляції READ COMMITTED + UPDLOCK на рядку вакансії. REPEATABLE READ/SERIALIZABLE
    /// утримували б S-блокування прочитаних заявок до кінця транзакції; два паралельні наймы на одну
    /// вакансію тоді взаємоблокувались би (кожен тримає «свою» заявку і чекає на чужу). Блокування
    /// вакансії першим кроком серіалізує такі операції без взаємоблокувань.
    /// </summary>
    public async Task<HireResultDto> HireAsync(long id, HireDto dto, CancellationToken cancellationToken)
    {
        var actor = dto.Actor ?? AuditDefaults.Actor;

        var result = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var application = await _unitOfWork.Applications.GetByIdAsync(id, ct)
                ?? throw new NotFoundException("Application", id);

            // Песимістичне блокування: усі операції над цією вакансією чекають на нашу транзакцію.
            var vacancy = await _unitOfWork.Vacancies.GetByIdForUpdateAsync(application.VacancyId, ct)
                ?? throw new NotFoundException("Vacancy", application.VacancyId);

            var offer = await _unitOfWork.Offers.GetByIdAsync(id, ct)
                ?? throw new BusinessConflictException("Cannot hire: the application has no offer.", "offer_missing");

            if (offer.Status is not (OfferStatuses.Sent or OfferStatuses.Accepted))
            {
                throw new BusinessConflictException($"Cannot hire: the offer is '{offer.Status}'.", "offer_not_acceptable");
            }

            // 1) Offers
            if (offer.Status == OfferStatuses.Sent)
            {
                await _unitOfWork.Offers.UpdateStatusAsync(id, OfferStatuses.Accepted, actor, ct);
            }

            // 2) Applications + історія. Процедура бачить незафіксоване оновлення офера, бо працює
            //    в тій самій транзакції. Повторний найм: Hired -> Hired недопустимий -> 50002 -> 409.
            var change = await _unitOfWork.Applications.ChangeStatusAsync(
                id, ApplicationStatuses.Hired, actor, dto.Note ?? "Офер прийнято, кандидата найнято", ct);

            // 3) Vacancies: атомарний «перевір-і-зміни» (UPDATE ... WHERE IsOpen = 1). Якщо вакансію вже
            //    закрито — конфлікт, і кроки 1–2 ВІДКОЧУЮТЬСЯ разом із рештою транзакції.
            if (!await _unitOfWork.Vacancies.CloseAsync(vacancy.Id, ct))
            {
                throw new BusinessConflictException(
                    "Cannot hire: the vacancy is already closed. The transaction has been rolled back.",
                    "vacancy_closed");
            }

            // 4) Інші активні заявки на вакансію -> Rejected
            var others = await _unitOfWork.Applications.GetActiveByVacancyAsync(vacancy.Id, ct);
            var rejected = new List<long>(others.Count);
            foreach (var other in others)
            {
                await _unitOfWork.Applications.ChangeStatusAsync(other.Id, ApplicationStatuses.Rejected, actor,
                    "Вакансію закрито: найнято іншого кандидата", ct);
                rejected.Add(other.Id);
            }

            return new HireResultDto
            {
                ApplicationId = id,
                CandidateId = application.CandidateId,
                VacancyId = vacancy.Id,
                PreviousStatus = change.PreviousStatus,
                Status = change.CurrentStatus,
                OfferStatus = OfferStatuses.Accepted,
                VacancyClosed = true,
                AutoRejectedApplicationIds = rejected
            };
        }, IsolationLevel.ReadCommitted, cancellationToken);

        _logger.LogInformation(
            "Application {ApplicationId} hired; vacancy {VacancyId} closed; {RejectedCount} other applications rejected",
            result.ApplicationId, result.VacancyId, result.AutoRejectedApplicationIds.Count);

        return result;
    }
}
